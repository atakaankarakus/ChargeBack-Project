using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ChargebackCore.Models;

namespace ChargebackCore.Services;

public static class JsonTransactionReader
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = true
    };

    // Dış sistemden gelen ham işlem listesini okur. Karar/AI alanları (Zone, FinalOutcome,
    // AiDecision) girdi dosyasında yer almaz; karar motoru çalışana kadar başlangıç durumundadır.
    public static List<ChargebackRecord> ReadFromFile(string path)
    {
        var json = File.ReadAllText(path);
        var records = JsonSerializer.Deserialize<List<ChargebackRecord>>(json, Options) ?? new List<ChargebackRecord>();

        foreach (var record in records)
        {
            record.FinalOutcome = PredictedOutcome.Pending;
            record.AiDecision = null;
            record.ZoneReason = "";
        }

        return records;
    }

    // decisions.json gibi zaten karar motorundan/AI'dan geçmiş dosyaları olduğu gibi okur —
    // ReadFromFile'ın aksine Zone/FinalOutcome/AiDecision alanlarını sıfırlamaz.
    public static List<ChargebackRecord> ReadDecisionsFile(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<List<ChargebackRecord>>(json, Options) ?? new List<ChargebackRecord>();
    }

    public static void WriteToFile(string path, List<ChargebackRecord> records)
    {
        var json = JsonSerializer.Serialize(records, Options);
        File.WriteAllText(path, json);
    }
}
