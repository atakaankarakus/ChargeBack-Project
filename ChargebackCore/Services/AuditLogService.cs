using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using ChargebackCore.Models;

namespace ChargebackCore.Services;

// Bir işlemin kararının kim/ne tarafından, ne zaman verildiğinin izini tutar
// (AI agent kararı, manuel override vb.). Ortak audit-log.json'a ekler,
// böylece Service/Web/UI hangisi karar verirse versin aynı geçmiş üçünde de görünür.
public static class AuditLogService
{
    private static readonly object WriteLock = new();

    // "lock" sadece AYNI process içindeki eşzamanlı çağrıları serileştirir. Web, WPF ve
    // Service ayrı process'ler olduğundan, iki tanesi aynı anda Append() çağırırsa ikisi de
    // dosyayı "eski" haliyle okuyup kendi eklediği tek kaydı yazabilir — sonuncusu yazan
    // diğerinin eklediği kaydı fark etmeden ezer (kayıp güncelleme / lost update).
    // İsimlendirilmiş bir Mutex process sınırını aşarak aynı korumayı sağlıyor.
    private static readonly Mutex FileMutex = new(false, "Global\\ChargebackAuditLogMutex");

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static void Append(DecisionAuditEntry entry)
    {
        FileMutex.WaitOne();
        try
        {
            lock (WriteLock)
            {
                SharedDataPaths.EnsureSeedData();
                var entries = LoadAll();
                entries.Add(entry);
                var json = JsonSerializer.Serialize(entries, Options);
                File.WriteAllText(SharedDataPaths.AuditLogPath, json);
            }
        }
        finally
        {
            FileMutex.ReleaseMutex();
        }
    }

    public static List<DecisionAuditEntry> LoadAll()
    {
        if (!File.Exists(SharedDataPaths.AuditLogPath))
        {
            return new List<DecisionAuditEntry>();
        }

        try
        {
            var json = File.ReadAllText(SharedDataPaths.AuditLogPath);
            return JsonSerializer.Deserialize<List<DecisionAuditEntry>>(json, Options) ?? new List<DecisionAuditEntry>();
        }
        catch
        {
            return new List<DecisionAuditEntry>();
        }
    }

    public static List<DecisionAuditEntry> GetForTransaction(string transactionId)
        => LoadAll()
            .Where(e => e.TransactionId == transactionId)
            .OrderByDescending(e => e.Timestamp)
            .ToList();
}
