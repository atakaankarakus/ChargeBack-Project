using System;
using System.Collections.Generic;
using System.IO;
using ChargebackCore.Models;

namespace ChargebackCore.Services;

// WPF, Web ve Service'in ortak kullandığı veri giriş noktası.
// Öncelik sırası: decisions.json (Service zaten karar üretmiş) > incoming-transactions.json
// (henüz işlenmemiş, burada anlık sınıflandırılır) > MockDataService (hiçbiri yoksa son çare).
public static class ChargebackDataService
{
    public static List<ChargebackRecord> LoadRecords()
    {
        SharedDataPaths.EnsureSeedData();

        if (File.Exists(SharedDataPaths.DecisionsPath))
        {
            try
            {
                var decided = JsonTransactionReader.ReadDecisionsFile(SharedDataPaths.DecisionsPath);
                if (decided.Count > 0) return decided;
            }
            catch
            {
                // Bozuk/okunamayan dosya — bir alttaki kaynağa düş.
            }
        }

        if (File.Exists(SharedDataPaths.IncomingTransactionsPath))
        {
            try
            {
                var records = JsonTransactionReader.ReadFromFile(SharedDataPaths.IncomingTransactionsPath);
                foreach (var record in records)
                {
                    ApplyDecisionEngine(record);
                }
                return records;
            }
            catch
            {
                // Bozuk/okunamayan dosya — mock'a düş.
            }
        }

        return MockDataService.GetSampleRecords();
    }

    public static void ApplyDecisionEngine(ChargebackRecord record)
    {
        var result = ChargebackDecisionEngine.Classify(record);
        record.Zone = result.Zone;
        record.ZoneReason = result.Reason;

        if (record.Zone == DecisionZone.Green)
            record.FinalOutcome = PredictedOutcome.InFavor;
        else if (record.Zone == DecisionZone.Red)
            record.FinalOutcome = PredictedOutcome.Against;
    }

    // UI'den manuel tetiklenen AI kararı gibi güncellemeleri paylaşılan dosyaya geri yazar,
    // böylece Service ve diğer UI'lar da bir sonraki okumada aynı kararı görür.
    public static void SaveDecisions(List<ChargebackRecord> records)
    {
        SharedDataPaths.EnsureSeedData();
        JsonTransactionReader.WriteToFile(SharedDataPaths.DecisionsPath, records);
    }
}
