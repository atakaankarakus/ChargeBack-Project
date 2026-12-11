using System;
using System.Threading;
using System.Threading.Tasks;

namespace ChargebackCore.Services.AiAgent;

// Tool'ların mock implementasyonu. Gerçek veri kaynağı (DB/API) gelene kadar
// AI agent'a (Fake veya gerçek LLM fark etmeksizin) burası cevap verir.
// Sonuçlar id'ye göre deterministik üretilir ki aynı işlem tekrar sorgulandığında
// tutarlı kalsın.
public class MockToolProvider : ITransactionToolProvider
{
    public Task<string> GetCustomerDisputeHistoryAsync(string customerId, CancellationToken ct = default)
    {
        int seed = Math.Abs(customerId.GetHashCode()) % 6;
        int disputeCount = seed + 1;
        int favorCount = Math.Max(0, disputeCount - seed % 3 - 1);
        return Task.FromResult(
            $"{customerId} için son 90 günde {disputeCount} itiraz kaydı bulundu, {favorCount} tanesi müşteri lehine sonuçlandı.");
    }

    public Task<string> GetProductChargebackRateAsync(string category, CancellationToken ct = default)
    {
        int seed = Math.Abs(category.GetHashCode()) % 40;
        double rate = 0.3 + seed / 10.0;
        return Task.FromResult(
            $"\"{category}\" kategorisinin ortalama chargeback oranı %{rate:0.0}.");
    }

    public Task<string> GetTransactionDeliveryProofAsync(string transactionId, CancellationToken ct = default)
    {
        bool hasProof = Math.Abs(transactionId.GetHashCode()) % 2 == 0;
        return Task.FromResult(hasProof
            ? $"{transactionId} için imzalı teslimat/kargo takip kaydı bulundu."
            : $"{transactionId} için teslimat kanıtı sistemde bulunamadı.");
    }

    public Task<string> GetMerchantRefundPolicyAsync(string merchantId, CancellationToken ct = default)
    {
        bool hasClearPolicy = Math.Abs(merchantId.GetHashCode()) % 3 != 0;
        return Task.FromResult(hasClearPolicy
            ? $"{merchantId} için iade politikası açık ve 14 gün süreli."
            : $"{merchantId} için iade politikası net değil / sitede bulunamadı.");
    }

    // Bu tool mock değil: audit-log.json'daki gerçek geçmiş kararları okuyor.
    public Task<string> GetReasonCodeHistoryAsync(string reasonCode, CancellationToken ct = default)
    {
        var entries = AuditLogService.LoadAll()
            .Where(e => e.ReasonCode == reasonCode)
            .ToList();

        if (entries.Count == 0)
        {
            return Task.FromResult($"Reason code {reasonCode} için geçmişte kayıtlı bir karar bulunamadı.");
        }

        int favorCount = entries.Count(e => e.Outcome == "Lehe");
        int againstCount = entries.Count(e => e.Outcome == "Aleyhe");
        double favorRate = entries.Count == 0 ? 0 : favorCount * 100.0 / entries.Count;

        return Task.FromResult(
            $"Reason code {reasonCode} için geçmişte {entries.Count} karar verilmiş: {favorCount} Lehe, {againstCount} Aleyhe " +
            $"(%{favorRate:0} lehe oranı). Bu emsal kararlarla tutarlı ol, ama işlemin kendi kanıtları (belge, teslimat, tutar) önceliklidir.");
    }
}
