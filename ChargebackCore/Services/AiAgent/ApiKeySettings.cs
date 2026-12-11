namespace ChargebackCore.Services.AiAgent;

// Kalıcı olarak (Windows ortam değişkeni gerekmeden) saklanan AI sağlayıcı anahtarları.
// api-keys.json içinde SharedDataPaths.DataDirectory altında tutulur, üç uygulama da
// (WPF/Web/Service) aynı dosyayı okur.
public class ApiKeySettings
{
    public string AnthropicApiKey { get; set; } = "";
    public string AnthropicModel { get; set; } = "claude-sonnet-5";
    public string GeminiApiKey { get; set; } = "";
    public string GeminiModel { get; set; } = "gemini-3.6-flash";
    public string GroqApiKey { get; set; } = "";
    public string GroqModel { get; set; } = "openai/gpt-oss-120b";

    // "Auto" (kayıtlı anahtarlara göre otomatik seç), "Claude", "Gemini", "Groq" veya "Mock".
    // Kullanıcının, key'ler kayıtlıyken bile bilinçli olarak sahte agent'a geçebilmesi için.
    public string PreferredProvider { get; set; } = "Auto";
}
