using System.IO;
using System.Text.Json;

namespace ChargebackCore.Services.AiAgent;

// ThresholdService ile aynı desen: her okumada diskten taze okur (cache yok),
// böylece dashboard'dan girilen key bir sonraki AI çağrısında hemen etkili olur.
public static class ApiKeyService
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private static string FilePath => Path.Combine(SharedDataPaths.DataDirectory, "api-keys.json");

    public static ApiKeySettings Load()
    {
        if (!File.Exists(FilePath))
        {
            return new ApiKeySettings();
        }

        try
        {
            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<ApiKeySettings>(json, Options) ?? new ApiKeySettings();
        }
        catch
        {
            return new ApiKeySettings();
        }
    }

    public static void Save(ApiKeySettings settings)
    {
        SharedDataPaths.EnsureSeedData();
        var json = JsonSerializer.Serialize(settings, Options);
        File.WriteAllText(FilePath, json);
    }
}
