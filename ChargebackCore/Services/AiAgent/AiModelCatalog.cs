using System.Collections.Generic;

namespace ChargebackCore.Services.AiAgent;

public record AiModelOption(string Value, string Label);

// Dashboard/Ayarlar'daki model dropdown'larının hangi seçenekleri göstereceğini belirler.
// ai-models.json içinde SharedDataPaths.DataDirectory altında tutulur — yeni bir model
// çıktığında kod değiştirip yeniden derlemeye gerek kalmadan bu dosyayı elle güncellemek yeterli.
public class AiModelCatalog
{
    public List<AiModelOption> GeminiModels { get; set; } = new()
    {
        new("gemini-3.6-flash", "Gemini 3.6 Flash"),
        new("gemini-flash-latest", "Gemini Flash (Güncel — otomatik)"),
        new("gemini-flash-lite-latest", "Gemini Flash Lite (Güncel — otomatik)"),
        new("gemini-2.5-flash", "Gemini 2.5 Flash"),
        new("gemini-2.5-flash-lite", "Gemini 2.5 Flash Lite"),
    };

    public List<AiModelOption> AnthropicModels { get; set; } = new()
    {
        new("claude-sonnet-5", "Claude Sonnet 5"),
        new("claude-opus-5", "Claude Opus 5"),
        new("claude-haiku-4-5-20251001", "Claude Haiku 4.5"),
        new("claude-fable-5", "Claude Fable 5"),
    };

    // Not: Groq, 17.06.2026'da llama-3.3-70b-versatile ve llama-3.1-8b-instant modellerini
    // free/developer tier anahtarlar için kısıtladı/kaldırdı (bkz. console.groq.com/docs/deprecations).
    // Bu yüzden varsayılan olarak GPT-OSS modellerini öne alıyoruz; Llama seçenekleri hâlâ listede
    // duruyor çünkü enterprise anahtarlarda veya ileride tekrar açılırsa çalışabilir.
    public List<AiModelOption> GroqModels { get; set; } = new()
    {
        new("openai/gpt-oss-120b", "GPT-OSS 120B (Groq)"),
        new("openai/gpt-oss-20b", "GPT-OSS 20B (Groq)"),
        new("llama-3.3-70b-versatile", "Llama 3.3 70B Versatile (kısıtlı olabilir)"),
        new("llama-3.1-8b-instant", "Llama 3.1 8B Instant (kısıtlı olabilir)"),
        new("gemma2-9b-it", "Gemma 2 9B IT"),
    };
}
