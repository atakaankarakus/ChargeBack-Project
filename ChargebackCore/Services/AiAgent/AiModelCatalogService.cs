using System.IO;
using System.Text.Json;

namespace ChargebackCore.Services.AiAgent;

// ThresholdService/ApiKeyService ile aynı desen: her okumada diskten taze okur.
// Dosya yoksa varsayılan katalogla oluşturur, böylece kullanıcı ilk açılışta dosyayı
// bulup elle düzenleyebilir.
public static class AiModelCatalogService
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private static string FilePath => Path.Combine(SharedDataPaths.DataDirectory, "ai-models.json");

    public static AiModelCatalog Load()
    {
        if (!File.Exists(FilePath))
        {
            var defaults = new AiModelCatalog();
            Save(defaults);
            return defaults;
        }

        try
        {
            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<AiModelCatalog>(json, Options) ?? new AiModelCatalog();
        }
        catch
        {
            return new AiModelCatalog();
        }
    }

    public static void Save(AiModelCatalog catalog)
    {
        SharedDataPaths.EnsureSeedData();
        var json = JsonSerializer.Serialize(catalog, Options);
        File.WriteAllText(FilePath, json);
    }
}
