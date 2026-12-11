using System.IO;
using System.Text.Json;

namespace ChargebackCore.Services;

// Eşik değerlerini ortak thresholds.json'dan okur/yazar — dosyadan her okuma yapıldığı için
// (in-memory cache yok) Service çalışırken bile dashboard'dan yapılan değişiklik bir sonraki
// yeniden hesaplamada canlı olarak etkili olur, süreç yeniden başlatmaya gerek kalmaz.
public static class ThresholdService
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static ThresholdSettings Load()
    {
        if (!File.Exists(SharedDataPaths.ThresholdsPath))
        {
            return new ThresholdSettings();
        }

        try
        {
            var json = File.ReadAllText(SharedDataPaths.ThresholdsPath);
            return JsonSerializer.Deserialize<ThresholdSettings>(json, Options) ?? new ThresholdSettings();
        }
        catch
        {
            return new ThresholdSettings();
        }
    }

    public static void Save(ThresholdSettings settings)
    {
        SharedDataPaths.EnsureSeedData();
        var json = JsonSerializer.Serialize(settings, Options);
        File.WriteAllText(SharedDataPaths.ThresholdsPath, json);
    }
}
