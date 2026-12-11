namespace ChargebackWeb.Services;

public class ToastMessage
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Text { get; init; } = "";
    public string Type { get; init; } = "success";
    public bool IsLeaving { get; set; }
}

// Scoped DI servisi: circuit (kullanıcı oturumu) boyunca yaşar, MainLayout'taki tek bir
// ToastHost bunu dinler. Böylece sayfa değiştirsen bile (Dashboard -> İşlemler gibi) bir
// eylemin tetiklediği toast kaybolmadan görünmeye devam eder.
public class ToastService
{
    private const int DisplayMs = 2700;
    private const int ExitAnimationMs = 220;

    public List<ToastMessage> Toasts { get; } = new();

    public event Action? OnChange;

    public void Show(string text, string type = "success")
    {
        var toast = new ToastMessage { Text = text, Type = type };
        Toasts.Add(toast);
        OnChange?.Invoke();
        _ = RemoveAfterDelay(toast);
    }

    private async Task RemoveAfterDelay(ToastMessage toast)
    {
        await Task.Delay(DisplayMs);
        toast.IsLeaving = true;
        OnChange?.Invoke();

        await Task.Delay(ExitAnimationMs);
        Toasts.Remove(toast);
        OnChange?.Invoke();
    }
}
