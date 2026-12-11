using System.Linq;
using ChargebackCore.Models;

namespace ChargebackCore.Services;

public record DecisionResult(DecisionZone Zone, string Reason);

// Net kural tabanlı ilk aşama karar motoru. Kırmızı/Yeşil'e giremeyen her şey
// Gri alana düşer ve AI agent'a devredilir.
public static class ChargebackDecisionEngine
{
    public static DecisionResult Classify(ChargebackRecord record)
    {
        var thresholds = ThresholdService.Load();

        bool isFraud = DecisionThresholds.FraudReasonPrefixes.Any(p => record.ReasonCode.StartsWith(p));
        bool isEvidenceDriven = DecisionThresholds.EvidenceDrivenReasonPrefixes.Any(p => record.ReasonCode.StartsWith(p));
        bool needsInvestigation = DecisionThresholds.InvestigationRequiredReasonPrefixes.Any(p => record.ReasonCode.StartsWith(p));
        bool timeCritical = record.RepresentmentDaysLeft <= thresholds.CriticalRepresentmentDays;
        bool timeSafe = record.RepresentmentDaysLeft >= thresholds.SafeRepresentmentDays;
        bool highAmount = record.Amount >= thresholds.HighAmount;
        bool lowAmount = record.Amount <= thresholds.LowAmount;

        // --- Çapraz kontrol gerektiren tipler: tutar/belge durumu ne olursa olsun Gri ---
        if (needsInvestigation)
        {
            return new DecisionResult(DecisionZone.Gray,
                $"Reason code ({record.ReasonCode}) çapraz kontrol gerektiriyor (örn. mükerrer işlem eşleştirmesi) — belge durumu tek başına yeterli kanıt değil.");
        }

        // --- Kırmızı: doğrudan aleyhe kararı üretecek kadar net olumsuz sinyal ---
        if (!record.DocumentationComplete && timeCritical)
        {
            return new DecisionResult(DecisionZone.Red,
                $"Belge eksik ve temsil süresi kritik seviyede ({record.RepresentmentDaysLeft} gün) — yetişme riski çok yüksek.");
        }

        if (isFraud && !record.DocumentationComplete)
        {
            return new DecisionResult(DecisionZone.Red,
                "Fraud/yetkisiz işlem itirazı ve belge kanıtı yok — kural bazlı olarak temsil şansı düşük.");
        }

        if (isFraud && highAmount && !record.DocumentationComplete)
        {
            return new DecisionResult(DecisionZone.Red,
                "Yüksek tutarlı fraud itirazı, belge kanıtı yok.");
        }

        // --- Yeşil: doğrudan lehe kararı üretecek kadar net olumlu sinyal ---
        if (isEvidenceDriven && record.DocumentationComplete && timeSafe && !highAmount)
        {
            return new DecisionResult(DecisionZone.Green,
                $"Kanıta dayalı reason code ({record.ReasonCode}), belge tam ve temsil süresi yeterli ({record.RepresentmentDaysLeft} gün) — güçlü lehe sinyali.");
        }

        if (lowAmount && record.DocumentationComplete && !isFraud)
        {
            return new DecisionResult(DecisionZone.Green,
                "Düşük tutarlı, belgesi tam, fraud kategorisinde olmayan işlem — otomatik lehe.");
        }

        // --- Gri: net kural yetersiz, AI agent devrede ---
        return new DecisionResult(DecisionZone.Gray,
            "Net bir kural eşleşmedi (karışık sinyaller) — detaylı değerlendirme için AI agent gerekiyor.");
    }
}
