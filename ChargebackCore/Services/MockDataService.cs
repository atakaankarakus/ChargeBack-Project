using System;
using System.Collections.Generic;
using ChargebackCore.Models;

namespace ChargebackCore.Services;

public static class MockDataService
{
    public static List<ChargebackRecord> GetSampleRecords()
    {
        var records = new List<ChargebackRecord>
        {
            new ChargebackRecord
            {
                TransactionId = "txn_10021",
                CustomerId = "cust_881",
                MerchantId = "merch_44",
                ReasonCode = "73",
                ReasonDescription = "İşlem tarafımca yapıldı. Ancak işyeri ürün/hizmet vermedi (veya veremedi, ilgili işyerinin faaliyeti durdu).",
                Amount = 1249.90m,
                ChargebackDate = DateTime.Today.AddDays(-2),
                RepresentmentDaysLeft = 18,
                DocumentationComplete = true
            },
            new ChargebackRecord
            {
                TransactionId = "txn_10022",
                CustomerId = "cust_552",
                MerchantId = "merch_12",
                ReasonCode = "71",
                ReasonDescription = "Kartım kayboldu/çalındı. İşlem bilgim/onayım dışındadır.",
                Amount = 3899.00m,
                ChargebackDate = DateTime.Today.AddDays(-5),
                RepresentmentDaysLeft = 3,
                DocumentationComplete = false
            },
            new ChargebackRecord
            {
                TransactionId = "txn_10023",
                CustomerId = "cust_119",
                MerchantId = "merch_44",
                ReasonCode = "72",
                ReasonDescription = "İşlem bilgim/onayım dışındadır. İşlem tarihinde kartım bendeydi; kayıp veya çalınmış DEĞİLDİ.",
                Amount = 749.50m,
                ChargebackDate = DateTime.Today.AddDays(-1),
                RepresentmentDaysLeft = 25,
                DocumentationComplete = true,
                FinalOutcome = PredictedOutcome.InFavor,
                AiDecision = new AiDecision
                {
                    PredictedOutcome = PredictedOutcome.InFavor,
                    ConfidenceScore = 0.87,
                    Reasoning = "Müşteri son 3 ayda 5 kez itiraz kullandı, ancak bu işlemde teslimat kanıtı var ve iade politikası açık.",
                    Evidence = new List<string> { "delivery_proof_found", "refund_policy_available", "high_dispute_frequency_customer" },
                    ToolCalls = new List<ToolCallResult>
                    {
                        new ToolCallResult { ToolName = "GetCustomerDisputeHistory", Summary = "5 itiraz / son 90 gün, 2'si lehe sonuçlandı" },
                        new ToolCallResult { ToolName = "GetProductChargebackRate", Summary = "Kategori ort. chargeback oranı: %2.1" },
                        new ToolCallResult { ToolName = "GetTransactionDeliveryProof", Summary = "Kargo teslim edildi, imzalı teslimat onayı mevcut" },
                        new ToolCallResult { ToolName = "GetMerchantRefundPolicy", Summary = "İade politikası açık ve 14 gün süreli" }
                    }
                }
            },
            new ChargebackRecord
            {
                TransactionId = "txn_10024",
                CustomerId = "cust_301",
                MerchantId = "merch_09",
                ReasonCode = "77",
                ReasonDescription = "POS'taki hata nedeniyle aynı işlem tutarı hesabıma birden fazla kez borç kaydedildi./İşlem tutarını başka yöntemle (nakit, kredi/banka kartı, havale, EFT vb.) ödemiştim.",
                Amount = 219.00m,
                ChargebackDate = DateTime.Today,
                RepresentmentDaysLeft = 29,
                DocumentationComplete = true,
                FinalOutcome = PredictedOutcome.Against,
                AiDecision = new AiDecision
                {
                    PredictedOutcome = PredictedOutcome.Against,
                    ConfidenceScore = 0.63,
                    Reasoning = "Aynı tutar ve tarihte tek bir işlem kaydı bulundu; mükerrer işlem iddiasını destekleyen kanıt yok. Ancak müşteri geçmişte benzer itirazları haklı çıkmıştı, bu nedenle güven skoru orta seviyede.",
                    Evidence = new List<string> { "single_transaction_record", "no_duplicate_found", "customer_previously_favored" },
                    ToolCalls = new List<ToolCallResult>
                    {
                        new ToolCallResult { ToolName = "GetCustomerDisputeHistory", Summary = "2 itiraz / son 6 ay, ikisi de lehe sonuçlandı" },
                        new ToolCallResult { ToolName = "GetProductChargebackRate", Summary = "Kategori ort. chargeback oranı: %0.8" },
                        new ToolCallResult { ToolName = "GetTransactionDeliveryProof", Summary = "N/A - dijital ürün" },
                        new ToolCallResult { ToolName = "GetMerchantRefundPolicy", Summary = "İade politikası belirsiz, sitede bulunamadı" }
                    }
                }
            },
            new ChargebackRecord
            {
                TransactionId = "txn_10025",
                CustomerId = "cust_774",
                MerchantId = "merch_21",
                ReasonCode = "74",
                ReasonDescription = "Ürün/hizmet tarif edildiği gibi değildi, kusurlu, eksik veya hasarlı.",
                Amount = 89.99m,
                ChargebackDate = DateTime.Today.AddDays(-3),
                RepresentmentDaysLeft = 21,
                DocumentationComplete = true
            },
            new ChargebackRecord
            {
                TransactionId = "txn_10026",
                CustomerId = "cust_205",
                MerchantId = "merch_33",
                ReasonCode = "80",
                ReasonDescription = "Otel/Araç kiralama şirketinden yaptığım işlem için çekilen ekstra tutarı kabul etmiyorum.",
                Amount = 5200.00m,
                ChargebackDate = DateTime.Today.AddDays(-7),
                RepresentmentDaysLeft = 1,
                DocumentationComplete = false
            },
            new ChargebackRecord
            {
                TransactionId = "txn_10027",
                CustomerId = "cust_446",
                MerchantId = "merch_12",
                ReasonCode = "76",
                ReasonDescription = "Ürün/hizmet bedeli iade talebim gerçekleşmedi.",
                Amount = 412.30m,
                ChargebackDate = DateTime.Today,
                RepresentmentDaysLeft = 30,
                DocumentationComplete = false
            }
        };

        foreach (var record in records)
        {
            var result = ChargebackDecisionEngine.Classify(record);
            record.Zone = result.Zone;
            record.ZoneReason = result.Reason;

            if (record.Zone == DecisionZone.Green)
                record.FinalOutcome = PredictedOutcome.InFavor;
            else if (record.Zone == DecisionZone.Red)
                record.FinalOutcome = PredictedOutcome.Against;
            // Gray: FinalOutcome zaten yukarıda (varsa AiDecision ile) atanmış, aksi halde Pending kalır.
        }

        return records;
    }
}
