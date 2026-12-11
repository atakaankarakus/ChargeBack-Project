using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using ChargebackCore.Models;

namespace ChargebackCore.Services.AiAgent;

// Gerçek AI agent: Groq'un OpenAI-uyumlu chat/completions API'sine tool calling ile bağlanır.
// Akış Claude/Gemini implementasyonlarıyla aynı (tool çağır -> sonucu geri ver -> nihai karar al),
// ama OpenAI-tarzı şema (tools[].function, message.tool_calls[].function.arguments bir JSON
// string'i, tool sonuçları role:"tool" mesajı olarak geri gönderilir) diğer ikisinden farklı.
public class GroqAiAgentService : IAiDecisionAgent
{
    private const string ApiUrl = "https://api.groq.com/openai/v1/chat/completions";
    private const int MaxToolLoopIterations = 6;

    private readonly HttpClient _httpClient;
    private readonly ITransactionToolProvider _tools;
    private readonly string _apiKey;
    private readonly string _model;

    public GroqAiAgentService(HttpClient httpClient, ITransactionToolProvider tools, string apiKey, string model)
    {
        _httpClient = httpClient;
        _tools = tools;
        _apiKey = apiKey;
        _model = model;
    }

    public async Task<AiDecision> EvaluateAsync(ChargebackRecord record, CancellationToken ct = default)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        Console.WriteLine($"[Groq] {record.TransactionId} değerlendirme başladı (model: {_model})");

        var toolCallLog = new List<ToolCallResult>();
        var messages = new JsonArray
        {
            new JsonObject { ["role"] = "system", ["content"] = SystemPrompt },
            new JsonObject { ["role"] = "user", ["content"] = BuildUserPrompt(record) }
        };

        for (int iteration = 0; iteration < MaxToolLoopIterations; iteration++)
        {
            var turnWatch = System.Diagnostics.Stopwatch.StartNew();
            var response = await SendMessageAsync(messages, ct);
            Console.WriteLine($"[Groq] {record.TransactionId} tur {iteration + 1}: API yanıtı {turnWatch.ElapsedMilliseconds} ms sürdü (toplam {stopwatch.ElapsedMilliseconds} ms)");

            var message = response["choices"]![0]!["message"]!.AsObject();
            var toolCalls = new List<JsonObject>();
            if (message["tool_calls"] is JsonArray tcArray)
            {
                foreach (var tc in tcArray)
                {
                    if (tc is JsonObject obj) toolCalls.Add(obj);
                }
            }

            var finalCall = toolCalls.Find(t => t["function"]!["name"]?.GetValue<string>() == "flag_chargeback_prediction");
            if (finalCall is not null)
            {
                var args = JsonNode.Parse(finalCall["function"]!["arguments"]!.GetValue<string>())!.AsObject();
                Console.WriteLine($"[Groq] {record.TransactionId} nihai karar alındı — toplam süre: {stopwatch.ElapsedMilliseconds} ms, {iteration + 1} tur, {toolCallLog.Count} tool çağrısı");
                return ParseFinalDecision(args, toolCallLog);
            }

            Console.WriteLine($"[Groq] {record.TransactionId} tur {iteration + 1}: {toolCalls.Count} tool çağrısı isteniyor ({string.Join(", ", toolCalls.ConvertAll(t => t["function"]!["name"]!.GetValue<string>()))})");

            if (toolCalls.Count == 0)
            {
                throw new InvalidOperationException(
                    "AI agent flag_chargeback_prediction tool'unu çağırmadan durdu. Yanıt: " +
                    response.ToJsonString());
            }

            // Modelin attığı tool_calls'ı konuşma geçmişine ekle (OpenAI şeması: assistant mesajı tool_calls taşır).
            messages.Add(new JsonObject
            {
                ["role"] = "assistant",
                ["content"] = message["content"]?.DeepClone(),
                ["tool_calls"] = message["tool_calls"]!.DeepClone()
            });

            // Her tool çağrısını gerçekten çalıştır ve sonucu role:"tool" mesajı olarak geri gönder.
            foreach (var call in toolCalls)
            {
                string toolCallId = call["id"]!.GetValue<string>();
                string toolName = call["function"]!["name"]!.GetValue<string>();
                var args = JsonNode.Parse(call["function"]!["arguments"]!.GetValue<string>())!.AsObject();

                string resultText = await ExecuteToolAsync(toolName, args, ct);
                toolCallLog.Add(new ToolCallResult { ToolName = toolName, Summary = resultText });

                messages.Add(new JsonObject
                {
                    ["role"] = "tool",
                    ["tool_call_id"] = toolCallId,
                    ["content"] = resultText
                });
            }
        }

        throw new InvalidOperationException(
            $"AI agent {MaxToolLoopIterations} adımda nihai bir karara varamadı ({record.TransactionId}).");
    }

    private async Task<string> ExecuteToolAsync(string toolName, JsonObject args, CancellationToken ct)
    {
        return toolName switch
        {
            "get_customer_dispute_history" => await _tools.GetCustomerDisputeHistoryAsync(GetArg(args, "customerId"), ct),
            "get_product_chargeback_rate" => await _tools.GetProductChargebackRateAsync(GetArg(args, "category"), ct),
            "get_transaction_delivery_proof" => await _tools.GetTransactionDeliveryProofAsync(GetArg(args, "transactionId"), ct),
            "get_merchant_refund_policy" => await _tools.GetMerchantRefundPolicyAsync(GetArg(args, "merchantId"), ct),
            "get_reason_code_history" => await _tools.GetReasonCodeHistoryAsync(GetArg(args, "reasonCode"), ct),
            _ => $"Bilinmeyen tool: {toolName}"
        };
    }

    private static string GetArg(JsonObject args, string key)
        => args[key]?.GetValue<string>() ?? "";

    private static AiDecision ParseFinalDecision(JsonObject args, List<ToolCallResult> toolCallLog)
    {
        string outcomeRaw = args["predictedOutcome"]?.GetValue<string>() ?? "against";
        var outcome = outcomeRaw.Equals("in_favor", StringComparison.OrdinalIgnoreCase)
            ? PredictedOutcome.InFavor
            : PredictedOutcome.Against;

        var evidence = new List<string>();
        if (args["evidence"] is JsonArray evArray)
        {
            foreach (var e in evArray)
            {
                if (e is not null) evidence.Add(e.GetValue<string>());
            }
        }

        return new AiDecision
        {
            PredictedOutcome = outcome,
            ConfidenceScore = args["confidenceScore"]?.GetValue<double>() ?? 0.5,
            Reasoning = args["reasoning"]?.GetValue<string>() ?? "",
            Evidence = evidence,
            ToolCalls = toolCallLog
        };
    }

    private static string BuildUserPrompt(ChargebackRecord record) => $"""
        Aşağıdaki chargeback işlemini değerlendir ve nihai kararını flag_chargeback_prediction fonksiyonunu
        çağırarak bildir. Karardan önce ilgili fonksiyonları kullanarak kanıt topla; tahmin uydurma.

        transactionId: {record.TransactionId}
        customerId: {record.CustomerId}
        merchantId: {record.MerchantId}
        reasonCode: {record.ReasonCode} ({record.ReasonDescription})
        productCategory: {record.ProductCategory}
        amount: {record.Amount}
        representmentDaysLeft: {record.RepresentmentDaysLeft}
        documentationComplete: {record.DocumentationComplete}
        """;

    private const int MaxRateLimitRetries = 4;

    private async Task<JsonObject> SendMessageAsync(JsonArray messages, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["model"] = _model,
            ["messages"] = CloneArray(messages),
            ["tools"] = BuildToolDefinitions()
        };

        for (int attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, ApiUrl)
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

            using var response = await _httpClient.SendAsync(request, ct);
            string responseBody = await response.Content.ReadAsStringAsync(ct);

            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests && attempt < MaxRateLimitRetries)
            {
                var retryAfter = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Pow(2, attempt + 1));
                Console.WriteLine($"[Groq] 429 rate limit — {retryAfter.TotalSeconds:0.#} sn bekleyip tekrar denenecek (deneme {attempt + 1}/{MaxRateLimitRetries})");
                await Task.Delay(retryAfter, ct);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Groq API hatası ({(int)response.StatusCode}): {responseBody}");
            }

            return JsonNode.Parse(responseBody)!.AsObject();
        }
    }

    private static JsonArray CloneArray(JsonArray source) => (JsonArray)JsonNode.Parse(source.ToJsonString())!;

    private const string SystemPrompt =
        "Sen bir ödeme sistemi uzmanısın ve banka ile üye iş yeri arasındaki chargeback süreçlerini " +
        "değerlendiriyorsun. Banka ve ödeme ağları (Visa/Mastercard) kurallarına göre karar veriyorsun. " +
        "Tahmin uydurmak yok. Sadece mevcut kanıtlara ve geçmiş verilere dayanarak objektif karar veriyorsun. " +
        "Karar vermeden önce get_reason_code_history fonksiyonunu çağırarak bu reason code için geçmişte ne " +
        "yönde kararlar verildiğini kontrol et ve tutarlılık için bunu göz önünde bulundur — ama emsal " +
        "kararlar bu işlemin kendi somut kanıtlarının (belge, teslimat, tutar) önüne geçmesin. " +
        "Hız için önemli: ihtiyaç duyduğun fonksiyonları birer birer ayrı turlarda değil, mümkün olduğunca " +
        "TEK bir yanıtta birlikte çağır — örneğin ilk turda customer_dispute_history, " +
        "product_chargeback_rate, transaction_delivery_proof, merchant_refund_policy ve " +
        "reason_code_history'yi aynı anda iste, sonuçları aldıktan sonra tek bir turda nihai kararı ver. " +
        "ÇOK ÖNEMLİ: flag_chargeback_prediction fonksiyonuna verdiğin reasoning ve evidence alanlarının " +
        "metinlerini MUTLAKA Türkçe yaz — İngilizce veya başka bir dilde yazma.";

    private static JsonArray BuildToolDefinitions() => new JsonArray
    {
        Tool("get_customer_dispute_history", "Müşterinin geçmiş itiraz sayısı ve sonuçlarını döner.",
            ("customerId", "Müşteri kimliği")),
        Tool("get_product_chargeback_rate", "Ürün kategorisinin ortalama chargeback oranını döner.",
            ("category", "Ürün kategorisi")),
        Tool("get_transaction_delivery_proof", "İşlem için kargo takip / teslimat onayı olup olmadığını döner.",
            ("transactionId", "İşlem kimliği")),
        Tool("get_merchant_refund_policy", "Üye iş yerinin iade politikasının açık olup olmadığını döner.",
            ("merchantId", "Üye iş yeri kimliği")),
        Tool("get_reason_code_history", "Bu reason code için geçmişte verilen kararların (Lehe/Aleyhe) dağılımını döner.",
            ("reasonCode", "Reason code (örn. 03, 07)")),
        new JsonObject
        {
            ["type"] = "function",
            ["function"] = new JsonObject
            {
                ["name"] = "flag_chargeback_prediction",
                ["description"] = "Toplanan kanıtlara dayanarak chargeback için nihai kararı bildirir.",
                ["parameters"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["transactionId"] = new JsonObject { ["type"] = "string" },
                        ["predictedOutcome"] = new JsonObject
                        {
                            ["type"] = "string",
                            ["enum"] = new JsonArray { "in_favor", "against" },
                            ["description"] = "in_favor = üye iş yeri lehine, against = üye iş yeri aleyhine"
                        },
                        ["confidenceScore"] = new JsonObject { ["type"] = "number", ["description"] = "0-1 arası güven skoru" },
                        ["reasoning"] = new JsonObject { ["type"] = "string", ["description"] = "Kararın doğal dil gerekçesi" },
                        ["evidence"] = new JsonObject
                        {
                            ["type"] = "array",
                            ["items"] = new JsonObject { ["type"] = "string" },
                            ["description"] = "Kısa kanıt etiketleri (örn. delivery_proof_found)"
                        }
                    },
                    ["required"] = new JsonArray { "transactionId", "predictedOutcome", "confidenceScore", "reasoning", "evidence" }
                }
            }
        }
    };

    private static JsonObject Tool(string name, string description, (string name, string description) param) => new()
    {
        ["type"] = "function",
        ["function"] = new JsonObject
        {
            ["name"] = name,
            ["description"] = description,
            ["parameters"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    [param.name] = new JsonObject { ["type"] = "string", ["description"] = param.description }
                },
                ["required"] = new JsonArray { param.name }
            }
        }
    };
}
