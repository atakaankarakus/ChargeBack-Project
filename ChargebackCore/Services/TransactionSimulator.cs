using System;
using System.Collections.Generic;
using System.IO;
using ChargebackCore.Models;

namespace ChargebackCore.Services;

// Gerçek veri gelmeden Service'in dosya izleme + karar akışını canlı göstermek için
// ortak incoming-transactions.json'a rastgele bir işlem ekler. Service çalışıyorsa
// bunu algılayıp yeniden hesaplar; Web/UI bir sonraki "Yenile" tıklamasında sonucu görür.
public static class TransactionSimulator
{
    private static readonly Random Rng = new();

    // Gerçek kullanılan reason code listesi (banka itiraz kategorileri).
    public static readonly (string Code, string Description)[] ReasonCodes =
    {
        ("71", "Kartım kayboldu/çalındı. İşlem bilgim/onayım dışındadır."),
        ("72", "İşlem bilgim/onayım dışındadır. İşlem tarihinde kartım bendeydi; kayıp veya çalınmış DEĞİLDİ."),
        ("73", "İşlem tarafımca yapıldı. Ancak işyeri ürün/hizmet vermedi (veya veremedi, ilgili işyerinin faaliyeti durdu)."),
        ("74", "Ürün/hizmet tarif edildiği gibi değildi, kusurlu, eksik veya hasarlı."),
        ("75", "İşyeri ürünü/hizmeti sağladı. Ancak ürün/hizmet bana taahhüt edilenden farklıydı."),
        ("76", "Ürün/hizmet bedeli iade talebim gerçekleşmedi."),
        ("77", "POS'taki hata nedeniyle aynı işlem tutarı hesabıma birden fazla kez borç kaydedildi./İşlem tutarını başka yöntemle (nakit, kredi/banka kartı, havale, EFT vb.) ödemiştim."),
        ("80", "Otel/Araç kiralama şirketinden yaptığım işlem için çekilen ekstra tutarı kabul etmiyorum."),
        ("82", "ATM nakit çekim/karttan karta para transferi işlemi ile ilgili itirazım var."),
    };

    public static ChargebackRecord GenerateRandom()
    {
        var (code, description) = ReasonCodes[Rng.Next(ReasonCodes.Length)];
        var id = Rng.Next(30000, 99999);

        return new ChargebackRecord
        {
            TransactionId = $"txn_{id}",
            CustomerId = $"cust_{Rng.Next(100, 999)}",
            MerchantId = $"merch_{Rng.Next(10, 60)}",
            ReasonCode = code,
            ReasonDescription = description,
            Amount = Math.Round((decimal)(Rng.NextDouble() * 4800 + 50), 2),
            ChargebackDate = DateTime.Today,
            RepresentmentDaysLeft = Rng.Next(1, 30),
            DocumentationComplete = Rng.NextDouble() > 0.4
        };
    }

    // Seed veri (uygulama ilk açıldığında/ortak dosya yokken) için deterministik üretim —
    // aynı sayı her seferinde aynı veri setini verir, böylece demo sırasında tutarlı kalır.
    public static List<ChargebackRecord> GenerateSeedBatch(int count)
    {
        var rng = new Random(20260813);
        var list = new List<ChargebackRecord>(count);

        for (var i = 1; i <= count; i++)
        {
            var (code, description) = ReasonCodes[rng.Next(ReasonCodes.Length)];

            list.Add(new ChargebackRecord
            {
                TransactionId = $"txn_{20000 + i}",
                CustomerId = $"cust_{rng.Next(100, 999)}",
                MerchantId = $"merch_{rng.Next(10, 60)}",
                ReasonCode = code,
                ReasonDescription = description,
                Amount = Math.Round((decimal)(rng.NextDouble() * 4800 + 50), 2),
                ChargebackDate = DateTime.Today.AddDays(-rng.Next(0, 25)),
                RepresentmentDaysLeft = rng.Next(1, 31),
                DocumentationComplete = rng.NextDouble() > 0.4
            });
        }

        return list;
    }

    public static ChargebackRecord AddRandomToIncoming()
    {
        SharedDataPaths.EnsureSeedData();

        List<ChargebackRecord> existing = File.Exists(SharedDataPaths.IncomingTransactionsPath)
            ? JsonTransactionReader.ReadFromFile(SharedDataPaths.IncomingTransactionsPath)
            : new List<ChargebackRecord>();

        var record = GenerateRandom();
        existing.Add(record);
        JsonTransactionReader.WriteToFile(SharedDataPaths.IncomingTransactionsPath, existing);

        return record;
    }
}
