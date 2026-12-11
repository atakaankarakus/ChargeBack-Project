using System;
using System.Net.Http;

namespace ChargebackCore.Services.AiAgent;

// Hangi gerçek AI agent'ın kullanılacağını belirler.
// PreferredProvider "Auto" değilse (kullanıcı panelden bilinçli bir seçim yapmışsa) o seçim
// key varlığından bağımsız olarak uygulanır — böylece kayıtlı bir key olsa bile Mock'a
// manuel geçiş yapılabilir. "Auto" ise öncelik sırası:
// 1) Ortam değişkenleri (ANTHROPIC_API_KEY / GEMINI_API_KEY / GROQ_API_KEY) — geliştirici/CI senaryosu.
// 2) Kalıcı olarak dashboard'dan girilip api-keys.json'a kaydedilen anahtarlar
//    (bkz. ApiKeyService) — Windows ortam değişkeni ayarlamaya gerek kalmadan kalıcı çözüm.
// 3) Hiçbiri yoksa deterministik Fake agent.
// Çağıran taraf (WPF/Blazor/Service) hangi agent'ın çalıştığını bilmek zorunda değil.
public static class AiAgentFactory
{
    private static readonly HttpClient SharedHttpClient = new();

    private readonly record struct ResolvedKeys(string Anthropic, string Gemini, string Groq);

    public static IAiDecisionAgent Create()
    {
        var stored = ApiKeyService.Load();
        var keys = LoadKeys(stored);
        var provider = ResolveProvider(stored.PreferredProvider, keys);

        switch (provider)
        {
            case "Claude":
                string anthropicModel = FirstNonEmpty(
                    Environment.GetEnvironmentVariable("ANTHROPIC_MODEL"), stored.AnthropicModel, "claude-sonnet-5");
                return new ClaudeAiAgentService(SharedHttpClient, new MockToolProvider(), keys.Anthropic, anthropicModel);

            case "Gemini":
                string geminiModel = FirstNonEmpty(
                    Environment.GetEnvironmentVariable("GEMINI_MODEL"), stored.GeminiModel, "gemini-3.6-flash");
                return new GeminiAiAgentService(SharedHttpClient, new MockToolProvider(), keys.Gemini, geminiModel);

            case "Groq":
                string groqModel = FirstNonEmpty(
                    Environment.GetEnvironmentVariable("GROQ_MODEL"), stored.GroqModel, "openai/gpt-oss-120b");
                return new GroqAiAgentService(SharedHttpClient, new MockToolProvider(), keys.Groq, groqModel);

            default:
                return new FakeAiDecisionAgent();
        }
    }

    public static bool IsRealAgentConfigured() => ActiveProviderName() != "Fake (mock)";

    public static string ActiveModelName()
    {
        var stored = ApiKeyService.Load();
        var keys = LoadKeys(stored);
        var provider = ResolveProvider(stored.PreferredProvider, keys);
        return provider switch
        {
            "Claude" => FirstNonEmpty(Environment.GetEnvironmentVariable("ANTHROPIC_MODEL"), stored.AnthropicModel, "claude-sonnet-5"),
            "Gemini" => FirstNonEmpty(Environment.GetEnvironmentVariable("GEMINI_MODEL"), stored.GeminiModel, "gemini-3.6-flash"),
            "Groq" => FirstNonEmpty(Environment.GetEnvironmentVariable("GROQ_MODEL"), stored.GroqModel, "openai/gpt-oss-120b"),
            _ => "—"
        };
    }

    public static string ActiveProviderName()
    {
        var stored = ApiKeyService.Load();
        var keys = LoadKeys(stored);
        var provider = ResolveProvider(stored.PreferredProvider, keys);
        return provider switch
        {
            "Claude" => "Claude",
            "Gemini" => "Gemini",
            "Groq" => "Groq",
            _ => "Fake (mock)"
        };
    }

    private static ResolvedKeys LoadKeys(ApiKeySettings stored) => new(
        FirstNonEmpty(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY"), stored.AnthropicApiKey),
        FirstNonEmpty(Environment.GetEnvironmentVariable("GEMINI_API_KEY"), stored.GeminiApiKey),
        FirstNonEmpty(Environment.GetEnvironmentVariable("GROQ_API_KEY"), stored.GroqApiKey));

    // Döner: "Claude", "Gemini", "Groq" veya "Mock".
    private static string ResolveProvider(string preferred, ResolvedKeys keys)
    {
        if (string.Equals(preferred, "Mock", StringComparison.OrdinalIgnoreCase))
            return "Mock";

        if (string.Equals(preferred, "Claude", StringComparison.OrdinalIgnoreCase))
            return string.IsNullOrWhiteSpace(keys.Anthropic) ? "Mock" : "Claude";

        if (string.Equals(preferred, "Gemini", StringComparison.OrdinalIgnoreCase))
            return string.IsNullOrWhiteSpace(keys.Gemini) ? "Mock" : "Gemini";

        if (string.Equals(preferred, "Groq", StringComparison.OrdinalIgnoreCase))
            return string.IsNullOrWhiteSpace(keys.Groq) ? "Mock" : "Groq";

        // "Auto" (veya tanınmayan bir değer): ilk mevcut key'e göre otomatik seç.
        if (!string.IsNullOrWhiteSpace(keys.Anthropic)) return "Claude";
        if (!string.IsNullOrWhiteSpace(keys.Gemini)) return "Gemini";
        if (!string.IsNullOrWhiteSpace(keys.Groq)) return "Groq";
        return "Mock";
    }

    private static string FirstNonEmpty(params string?[] values)
    {
        foreach (var v in values)
        {
            if (!string.IsNullOrWhiteSpace(v)) return v!;
        }
        return "";
    }
}
