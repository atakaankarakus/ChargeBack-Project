using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using ChargebackCore.Models;

namespace ChargebackCore.Services.AiAgent;

// Gerçek AI agent: Google Gemini API'sine function calling ile bağlanır.
// Akış ClaudeAiAgentService ile aynı (tool çağır -> sonucu geri ver -> nihai karar al),
// ama Gemini'nin istek/yanıt şeması (functionDeclarations/functionCall/functionResponse,
// büyük harfli tip adları) Anthropic'ten farklı olduğu için ayrı bir implementasyon.
public class GeminiAiAgentService : IAiDecisionAgent
{
    private const int MaxToolLoopIterations = 6;

    private readonly HttpClient _httpClient;
    private readonly ITransactionToolProvider _tools;
    private readonly string _apiKey;
    private readonly string _model;

    public GeminiAiAgentService(HttpClient httpClient, ITransactionToolProvider tools, string apiKey, string model)
    {
        _httpClient = httpClient;
        _tools = tools;
        _apiKey = apiKey;
        _model = model;
    }

    public async Task<AiDecision> EvaluateAsync(ChargebackRecord record, CancellationToken ct = default)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        Console.WriteLine($"[Gemini] {record.TransactionId} değerlendirme başladı (model: {_model})");

        var toolCallLog = new List<ToolCallResult>();
        var contents = new JsonArray
        {
            new JsonObject
            {
                ["role"] = "user",
                ["parts"] = new JsonArray { new JsonObject { ["text"] = BuildUserPrompt(record) } }
            }
        };

        for (int iteration = 0; iteration < MaxToolLoopIterations; iteration++)
        {
            var turnWatch = System.Diagnostics.Stopwatch.StartNew();
            var response = await SendMessageAsync(contents, ct);
            Console.WriteLine($"[Gemini] {record.TransactionId} tur {iteration + 1}: API yanıtı {turnWatch.ElapsedMilliseconds} ms sürdü (toplam {stopwatch.ElapsedMilliseconds} ms)");
            var parts = response["candidates"]![0]!["content"]!["parts"]!.AsArray();

            var functionCalls = new List<JsonObject>();
            foreach (var part in parts)
            {
                if (part is JsonObject obj && obj["functionCall"] is JsonObject)
                {
                    functionCalls.Add(obj);
                }
            }

            var finalCall = functionCalls.Find(b => b["functionCall"]!["name"]?.GetValue<string>() == "flag_chargeback_prediction");
            if (finalCall is not null)
            {
                Console.WriteLine($"[Gemini] {record.TransactionId} nihai karar alındı — toplam süre: {stopwatch.ElapsedMilliseconds} ms, {iteration + 1} tur, {toolCallLog.Count} tool çağrısı");
                return ParseFinalDecision(finalCall["functionCall"]!["args"]!.AsObject(), toolCallLog);
            }

            Console.WriteLine($"[Gemini] {record.TransactionId} tur {iteration + 1}: {functionCalls.Count} tool çağrısı isteniyor ({string.Join(", ", functionCalls.ConvertAll(f => f["functionCall"]!["name"]!.GetValue<string>()))})");

            if (functionCalls.Count == 0)
            {
                throw new InvalidOperationException(
                    "AI agent flag_chargeback_prediction tool'unu çağırmadan durdu. Yanıt: " +
                    response.ToJsonString());
            }

            // Modelin attığı functionCall parçalarını konuşma geçmişine ekle.
            contents.Add(new JsonObject { ["role"] = "model", ["parts"] = CloneArray(parts) });

            // Her tool çağrısını gerçekten çalıştır ve sonucu functionResponse olarak geri gönder.
            var responseParts = new JsonArray();
            foreach (var call in functionCalls)
            {
                var functionCall = call["functionCall"]!;
                string toolName = functionCall["name"]!.GetValue<string>();
                var args = functionCall["args"]!.AsObject();

                string resultText = await ExecuteToolAsync(toolName, args, ct);
                toolCallLog.Add(new ToolCallResult { ToolName = toolName, Summary = resultText });

                responseParts.Add(new JsonObject
                {
                    ["functionResponse"] = new JsonObject
                    {
                        ["name"] = toolName,
                        ["response"] = new JsonObject { ["result"] = resultText }
                    }
                });
            }

            contents.Add(new JsonObject { ["role"] = "user", ["parts"] = responseParts });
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
        {SystemPrompt}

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

    private async Task<JsonObject> SendMessageAsync(JsonArray contents, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["contents"] = CloneArray(contents),
            ["tools"] = new JsonArray { new JsonObject { ["functionDeclarations"] = BuildFunctionDeclarations() } }
        };

        string url = $"https://generativelanguage.googleapis.com/v1beta/models/{_model}:generateContent";

        for (int attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
            };
            request.Headers.Add("x-goog-api-key", _apiKey);

            using var response = await _httpClient.SendAsync(request, ct);
            string responseBody = await response.Content.ReadAsStringAsync(ct);

            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests && attempt < MaxRateLimitRetries)
            {
                // Free tier dakikalık istek limitine takıldık; Retry-After varsa onu, yoksa
                // kademeli artan bir süreyi bekleyip tekrar deniyoruz.
                var retryAfter = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Pow(2, attempt + 1));
                Console.WriteLine($"[Gemini] 429 rate limit — {retryAfter.TotalSeconds:0.#} sn bekleyip tekrar denenecek (deneme {attempt + 1}/{MaxRateLimitRetries})");
                await Task.Delay(retryAfter, ct);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Gemini API hatası ({(int)response.StatusCode}): {responseBody}");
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

    private static JsonArray BuildFunctionDeclarations() => new JsonArray
    {
        Function("get_customer_dispute_history", "Müşterinin geçmiş itiraz sayısı ve sonuçlarını döner.",
            ("customerId", "Müşteri kimliği")),
        Function("get_product_chargeback_rate", "Ürün kategorisinin ortalama chargeback oranını döner.",
            ("category", "Ürün kategorisi")),
        Function("get_transaction_delivery_proof", "İşlem için kargo takip / teslimat onayı olup olmadığını döner.",
            ("transactionId", "İşlem kimliği")),
        Function("get_merchant_refund_policy", "Üye iş yerinin iade politikasının açık olup olmadığını döner.",
            ("merchantId", "Üye iş yeri kimliği")),
        Function("get_reason_code_history", "Bu reason code için geçmişte verilen kararların (Lehe/Aleyhe) dağılımını döner.",
            ("reasonCode", "Reason code (örn. 03, 07)")),
        new JsonObject
        {
            ["name"] = "flag_chargeback_prediction",
            ["description"] = "Toplanan kanıtlara dayanarak chargeback için nihai kararı bildirir.",
            ["parameters"] = new JsonObject
            {
                ["type"] = "OBJECT",
                ["properties"] = new JsonObject
                {
                    ["transactionId"] = new JsonObject { ["type"] = "STRING" },
                    ["predictedOutcome"] = new JsonObject
                    {
                        ["type"] = "STRING",
                        ["enum"] = new JsonArray { "in_favor", "against" },
                        ["description"] = "in_favor = üye iş yeri lehine, against = üye iş yeri aleyhine"
                    },
                    ["confidenceScore"] = new JsonObject { ["type"] = "NUMBER", ["description"] = "0-1 arası güven skoru" },
                    ["reasoning"] = new JsonObject { ["type"] = "STRING", ["description"] = "Kararın doğal dil gerekçesi" },
                    ["evidence"] = new JsonObject
                    {
                        ["type"] = "ARRAY",
                        ["items"] = new JsonObject { ["type"] = "STRING" },
                        ["description"] = "Kısa kanıt etiketleri (örn. delivery_proof_found)"
                    }
                },
                ["required"] = new JsonArray { "transactionId", "predictedOutcome", "confidenceScore", "reasoning", "evidence" }
            }
        }
    };

    private static JsonObject Function(string name, string description, (string name, string description) param) => new()
    {
        ["name"] = name,
        ["description"] = description,
        ["parameters"] = new JsonObject
        {
            ["type"] = "OBJECT",
            ["properties"] = new JsonObject
            {
                [param.name] = new JsonObject { ["type"] = "STRING", ["description"] = param.description }
            },
            ["required"] = new JsonArray { param.name }
        }
    };
}
