using System;
using System.IO;
using ChargebackCore.Models;
using ChargebackCore.Services;
using Xunit;

namespace ChargebackCore.Tests;

// ThresholdService.Load() gerçek kullanıcı verisine dokunmasın diye testler izole bir
// klasör kullanıyor — böylece hep varsayılan eşiklerle (kritik 3 gün, güvenli 7 gün,
// yüksek 3000₺, düşük 250₺) çalışıyoruz.
public class DecisionEngineTests
{
    static DecisionEngineTests()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ChargebackCoreTests_" + Guid.NewGuid());
        Environment.SetEnvironmentVariable("CHARGEBACK_DATA_DIR", tempDir);
    }

    private static ChargebackRecord Record(string reasonCode, bool docComplete, int daysLeft, decimal amount) => new()
    {
        TransactionId = "txn_test",
        CustomerId = "cust_1",
        MerchantId = "merch_1",
        ReasonCode = reasonCode,
        Amount = amount,
        RepresentmentDaysLeft = daysLeft,
        DocumentationComplete = docComplete
    };

    [Fact]
    public void InvestigationRequiredCode_AlwaysGray()
    {
        var result = ChargebackDecisionEngine.Classify(Record("77", docComplete: true, daysLeft: 20, amount: 100));
        Assert.Equal(DecisionZone.Gray, result.Zone);
    }

    [Fact]
    public void MissingDocs_AndCriticalTime_IsRed()
    {
        var result = ChargebackDecisionEngine.Classify(Record("74", docComplete: false, daysLeft: 2, amount: 500));
        Assert.Equal(DecisionZone.Red, result.Zone);
    }

    [Fact]
    public void FraudCode_WithoutDocs_IsRed()
    {
        var result = ChargebackDecisionEngine.Classify(Record("71", docComplete: false, daysLeft: 20, amount: 500));
        Assert.Equal(DecisionZone.Red, result.Zone);
    }

    [Fact]
    public void EvidenceDrivenCode_WithDocsAndSafeTime_IsGreen()
    {
        var result = ChargebackDecisionEngine.Classify(Record("74", docComplete: true, daysLeft: 10, amount: 500));
        Assert.Equal(DecisionZone.Green, result.Zone);
    }

    [Fact]
    public void LowAmount_WithDocs_NotFraud_IsGreen()
    {
        var result = ChargebackDecisionEngine.Classify(Record("75", docComplete: true, daysLeft: 5, amount: 100));
        Assert.Equal(DecisionZone.Green, result.Zone);
    }

    [Fact]
    public void NoRuleMatches_FallsBackToGray()
    {
        // Kanıta dayalı kod ama süre ne kritik ne güvenli, tutar da düşük/yüksek eşiklerinin arasında.
        var result = ChargebackDecisionEngine.Classify(Record("74", docComplete: true, daysLeft: 5, amount: 1500));
        Assert.Equal(DecisionZone.Gray, result.Zone);
    }
}
