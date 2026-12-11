using System.Collections.Generic;
using ChargebackCore.Models;

namespace ChargebackCore.Services;

// Prototip amaçlı: gerçek AI agent yerine tool-call akışını ve output şemasını simüle eder.
public static class FakeAiAgentService
{
    public static AiDecision Evaluate(ChargebackRecord record)
    {
        var toolCalls = new List<ToolCallResult>
        {
            new ToolCallResult { ToolName = "GetCustomerDisputeHistory", Summary = $"{record.CustomerId} için 3 itiraz / son 90 gün, 1'i lehe sonuçlandı" },
            new ToolCallResult { ToolName = "GetProductChargebackRate", Summary = "Kategori ort. chargeback oranı: %1.4" },
            new ToolCallResult { ToolName = "GetTransactionDeliveryProof", Summary = record.DocumentationComplete ? "Teslimat kanıtı bulundu" : "Teslimat kanıtı bulunamadı" },
            new ToolCallResult { ToolName = "GetMerchantRefundPolicy", Summary = $"{record.MerchantId} iade politikası: açık ve 14 gün süreli" }
        };

        bool favorSignal = record.DocumentationComplete;
        var outcome = favorSignal ? PredictedOutcome.InFavor : PredictedOutcome.Against;
        double confidence = favorSignal ? 0.81 : 0.68;

        var evidence = new List<string>();
        evidence.Add(record.DocumentationComplete ? "delivery_proof_found" : "delivery_proof_missing");
        evidence.Add("refund_policy_available");
        evidence.Add(favorSignal ? "documentation_complete" : "documentation_incomplete");

        string reasoning = favorSignal
            ? $"{record.TransactionId} işleminde teslimat/belge kanıtı eksiksiz ve üye iş yeri iade politikası net; kanıtlar üye iş yeri lehine karar üretiyor."
            : $"{record.TransactionId} işleminde belge/teslimat kanıtı eksik; mevcut kanıtlar kart hamili lehine (üye iş yeri aleyhine) karar üretiyor.";

        return new AiDecision
        {
            PredictedOutcome = outcome,
            ConfidenceScore = confidence,
            Reasoning = reasoning,
            Evidence = evidence,
            ToolCalls = toolCalls
        };
    }
}
