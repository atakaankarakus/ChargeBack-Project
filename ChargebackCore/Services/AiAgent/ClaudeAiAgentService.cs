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

// Gerçek AI agent: Anthropic Messages API'sine tool use (function calling) ile bağlanır.
// Akış: chargeback verisini modele anlatır -> model gerekli gördüğü tool'ları çağırır
// (GetCustomerDisputeHistory, GetProductChargebackRate, GetTransactionDeliveryProof,
// GetMerchantRefundPolicy) -> topladığı kanıtlarla flag_chargeback_prediction tool'unu
// çağırarak nihai kararını (predictedOutcome, confidenceScore, reasoning, evidence)
// yapılandırılmış biçimde bildirir.
public class ClaudeAiAgentService : IAiDecisionAgent
{
    private const string ApiUrl = "https://api.anthropic.com/v1/messages";
    private const string AnthropicVersion = "2023-06-01";
    private const int MaxToolLoopIterations = 6;

    private readonly HttpClient _httpClient;
    private readonly ITransactionToolProvider _tools;
    private readonly string _apiKey;
    private readonly string _model;

    public ClaudeAiAgentService(HttpClient httpClient, ITransactionToolProvider tools, string apiKey, string model)
    {
        _httpClient = httpClient;
        _tools = tools;
        _apiKey = apiKey;
        _model = model;
    }

    public async Task<AiDecision> EvaluateAsync(ChargebackRecord record, CancellationToken ct = default)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        Console.WriteLine($"[Claude] {record.TransactionId} değerlendirme başladı (model: {_model})");

        var toolCallLog = new List<ToolCallResult>();
        var messages = new JsonArray
        {
            BuildUserMessage(record)
        };

        for (int iteration = 0; iteration < MaxToolLoopIterations; iteration++)
        {
            var turnWatch = System.Diagnostics.Stopwatch.StartNew();
            var response = await SendMessageAsync(messages, ct);
            Console.WriteLine($"[Claude] {record.TransactionId} tur {iteration + 1}: API yanıtı {turnWatch.ElapsedMilliseconds} ms sürdü (toplam {stopwatch.ElapsedMilliseconds} ms)");
            var contentBlocks = response["content"]!.AsArray();

            var toolUseBlocks = new List<JsonObject>();
            foreach (var block in contentBlocks)
            {
                if (block is JsonObject obj && obj["type"]?.GetValue<string>() == "tool_use")
                {
                    toolUseBlocks.Add(obj);
                }
            }

            // Model nihai kararını flag_chargeback_prediction tool çağrısıyla bildirdi.
            var finalCall = toolUseBlocks.Find(b => b["name"]?.GetValue<string>() == "flag_chargeback_prediction");
            if (finalCall is not null)
            {
                Console.WriteLine($"[Claude] {record.TransactionId} nihai karar alındı — toplam süre: {stopwatch.ElapsedMilliseconds} ms, {iteration + 1} tur, {toolCallLog.Count} tool çağrısı");
                return ParseFinalDecision(finalCall["input"]!.AsObject(), toolCallLog);
            }

            Console.WriteLine($"[Claude] {record.TransactionId} tur {iteration + 1}: {toolUseBlocks.Count} tool çağrısı isteniyor ({string.Join(", ", toolUseBlocks.ConvertAll(b => b["name"]!.GetValue<string>()))})");

            if (toolUseBlocks.Count == 0)
            {
                // Model tool çağırmadan metinle bitirdi — beklenmedik durum.
                throw new InvalidOperationException(
                    "AI agent flag_chargeback_prediction tool'unu çağırmadan durdu. Yanıt: " +
                    response.ToJsonString());
            }

            // Assistant'ın attığı tool_use bloklarını konuşma geçmişine ekle.
            messages.Add(new JsonObject { ["role"] = "assistant", ["content"] = CloneArray(contentBlocks) });

            // Her tool çağrısını gerçekten çalıştır ve sonucu tool_result olarak geri gönder.
            var toolResults = new JsonArray();
            foreach (var toolUse in toolUseBlocks)
            {
                string toolName = toolUse["name"]!.GetValue<string>();
                string toolUseId = toolUse["id"]!.GetValue<string>();
                var input = toolUse["input"]!.AsObject();

                string resultText = await ExecuteToolAsync(toolName, input, ct);
                toolCallLog.Add(new ToolCallResult { ToolName = toolName, Summary = resultText });

                toolResults.Add(new JsonObject
                {
                    ["type"] = "tool_result",
                    ["tool_use_id"] = toolUseId,
                    ["content"] = resultText
                });
            }

            messages.Add(new JsonObject { ["role"] = "user", ["content"] = toolResults });
        }

        throw new InvalidOperationException(
            $"AI agent {MaxToolLoopIterations} adımda nihai bir karara varamadı ({record.TransactionId}).");
    }

    private async Task<string> ExecuteToolAsync(string toolName, JsonObject input, CancellationToken ct)
    {
        return toolName switch
        {
            "get_customer_dispute_history" => await _tools.GetCustomerDisputeHistoryAsync(GetArg(input, "customerId"), ct),
            "get_product_chargeback_rate" => await _tools.GetProductChargebackRateAsync(GetArg(input, "category"), ct),
            "get_transaction_delivery_proof" => await _tools.GetTransactionDeliveryProofAsync(GetArg(input, "transactionId"), ct),
            "get_merchant_refund_policy" => await _tools.GetMerchantRefundPolicyAsync(GetArg(input, "merchantId"), ct),
            "get_reason_code_history" => await _tools.GetReasonCodeHistoryAsync(GetArg(input, "reasonCode"), ct),
            _ => $"Bilinmeyen tool: {toolName}"
        };
    }

    private static string GetArg(JsonObject input, string key)
        => input[key]?.GetValue<string>() ?? "";

    private static AiDecision ParseFinalDecision(JsonObject input, List<ToolCallResult> toolCallLog)
    {
        string outcomeRaw = input["predictedOutcome"]?.GetValue<string>() ?? "against";
        var outcome = outcomeRaw.Equals("in_favor", StringComparison.OrdinalIgnoreCase)
            ? PredictedOutcome.InFavor
            : PredictedOutcome.Against;

        var evidence = new List<string>();
        if (input["evidence"] is JsonArray evArray)
        {
            foreach (var e in evArray)
            {
                if (e is not null) evidence.Add(e.GetValue<string>());
            }
        }

        return new AiDecision
        {
            PredictedOutcome = outcome,
            ConfidenceScore = input["confidenceScore"]?.GetValue<double>() ?? 0.5,
            Reasoning = input["reasoning"]?.GetValue<string>() ?? "",
            Evidence = evidence,
            ToolCalls = toolCallLog
        };
    }

    private static JsonObject BuildUserMessage(ChargebackRecord record)
    {
        string text = $"""
            Aşağıdaki chargeback işlemini değerlendir ve nihai kararını flag_chargeback_prediction tool'unu
            çağırarak bildir. Karardan önce ilgili tool'ları kullanarak kanıt topla; tahmin uydurma.

            transactionId: {record.TransactionId}
            customerId: {record.CustomerId}
            merchantId: {record.MerchantId}
            reasonCode: {record.ReasonCode} ({record.ReasonDescription})
            productCategory: {record.ProductCategory}
            amount: {record.Amount}
            representmentDaysLeft: {record.RepresentmentDaysLeft}
            documentationComplete: {record.DocumentationComplete}
            """;

        return new JsonObject
        {
            ["role"] = "user",
            ["content"] = text
        };
    }

    private async Task<JsonObject> SendMessageAsync(JsonArray messages, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["model"] = _model,
            ["max_tokens"] = 1024,
            ["system"] = SystemPrompt,
            ["tools"] = BuildToolDefinitions(),
            ["messages"] = CloneArray(messages)
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, ApiUrl)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("x-api-key", _apiKey);
        request.Headers.Add("anthropic-version", AnthropicVersion);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await _httpClient.SendAsync(request, ct);
        string responseBody = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Anthropic API hatası ({(int)response.StatusCode}): {responseBody}");
        }

        return JsonNode.Parse(responseBody)!.AsObject();
    }

    private static JsonArray CloneArray(JsonArray source) => (JsonArray)JsonNode.Parse(source.ToJsonString())!;

    private const string SystemPrompt =
        "Sen bir ödeme sistemi uzmanısın ve banka ile üye iş yeri arasındaki chargeback süreçlerini " +
        "değerlendiriyorsun. Banka ve ödeme ağları (Visa/Mastercard) kurallarına göre karar veriyorsun. " +
        "Tahmin uydurmak yok. Sadece mevcut kanıtlara ve geçmiş verilere dayanarak objektif karar veriyorsun. " +
        "Karar vermeden önce get_reason_code_history tool'unu çağırarak bu reason code için geçmişte ne " +
        "yönde kararlar verildiğini kontrol et ve tutarlılık için bunu göz önünde bulundur — ama emsal " +
        "kararlar bu işlemin kendi somut kanıtlarının (belge, teslimat, tutar) önüne geçmesin. " +
        "Hız için önemli: ihtiyaç duyduğun tool'ları birer birer ayrı turlarda değil, mümkün olduğunca " +
        "TEK bir yanıtta birlikte (paralel) çağır — örneğin ilk turda customer_dispute_history, " +
        "product_chargeback_rate, transaction_delivery_proof, merchant_refund_policy ve " +
        "reason_code_history'yi aynı anda iste, sonuçları aldıktan sonra tek bir turda nihai kararı ver. " +
        "ÇOK ÖNEMLİ: flag_chargeback_prediction tool'una verdiğin reasoning ve evidence alanlarının " +
        "metinlerini MUTLAKA Türkçe yaz — İngilizce veya başka bir dilde yazma.";

    private static JsonArray BuildToolDefinitions() => new JsonArray
    {
        Tool("get_customer_dispute_history", "Müşterinin geçmiş itiraz sayısı ve sonuçlarını döner.",
            ("customerId", "string", "Müşteri kimliği")),
        Tool("get_product_chargeback_rate", "Ürün kategorisinin ortalama chargeback oranını döner.",
            ("category", "string", "Ürün kategorisi")),
        Tool("get_transaction_delivery_proof", "İşlem için kargo takip / teslimat onayı olup olmadığını döner.",
            ("transactionId", "string", "İşlem kimliği")),
        Tool("get_merchant_refund_policy", "Üye iş yerinin iade politikasının açık olup olmadığını döner.",
            ("merchantId", "string", "Üye iş yeri kimliği")),
        Tool("get_reason_code_history", "Bu reason code için geçmişte verilen kararların (Lehe/Aleyhe) dağılımını döner — emsal tutarlılığı için kullanılır.",
            ("reasonCode", "string", "Reason code (örn. 03, 07)")),
        new JsonObject
        {
            ["name"] = "flag_chargeback_prediction",
            ["description"] = "Toplanan kanıtlara dayanarak chargeback için nihai kararı bildirir.",
            ["input_schema"] = new JsonObject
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
    };

    private static JsonObject Tool(string name, string description, (string name, string type, string description) param) => new()
    {
        ["name"] = name,
        ["description"] = description,
        ["input_schema"] = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                [param.name] = new JsonObject { ["type"] = param.type, ["description"] = param.description }
            },
            ["required"] = new JsonArray { param.name }
        }
    };
}
