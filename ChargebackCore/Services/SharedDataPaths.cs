using System;
using System.IO;

namespace ChargebackCore.Services;

// WPF, Web ve Windows Service birbirinden bağımsız çalışır (farklı bin klasörlerinden).
// Aralarındaki tek ortak nokta bu dosya sistemi klasörü — gerçek bir DB gelene kadar
// "paylaşılan veri katmanı" burası. CHARGEBACK_DATA_DIR ortam değişkeniyle override edilebilir.
public static class SharedDataPaths
{
    public static string DataDirectory =>
        Environment.GetEnvironmentVariable("CHARGEBACK_DATA_DIR")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChargebackPrototype");

    public static string IncomingTransactionsPath => Path.Combine(DataDirectory, "incoming-transactions.json");
    public static string DecisionsPath => Path.Combine(DataDirectory, "decisions.json");
    public static string AuditLogPath => Path.Combine(DataDirectory, "audit-log.json");
    public static string ThresholdsPath => Path.Combine(DataDirectory, "thresholds.json");
    public static string UsersDbPath => Path.Combine(DataDirectory, "users.db");

    private const int SeedRecordCount = 120;

    // İlk çalıştırmada paylaşılan klasörde veri yoksa örnek bir girdi dosyası oluşturur,
    // böylece üç uygulama da (hangisi önce açılırsa açılsın) boş ekranla karşılaşmaz.
    public static void EnsureSeedData()
    {
        Directory.CreateDirectory(DataDirectory);

        if (!File.Exists(IncomingTransactionsPath))
        {
            var seed = TransactionSimulator.GenerateSeedBatch(SeedRecordCount);
            JsonTransactionReader.WriteToFile(IncomingTransactionsPath, seed);
        }
    }
}
