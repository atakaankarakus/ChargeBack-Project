using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using ChargebackCore.Models;
using ChargebackCore.Services;
using ChargebackCore.Services.AiAgent;
using ChargebackUI.ViewModels;
using Microsoft.Win32;

namespace ChargebackUI;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;

        // PasswordBox içeriği güvenlik nedeniyle data-binding desteklemez, bu yüzden
        // kayıtlı değerleri elle yüklüyoruz.
        GeminiKeyBox.Password = _viewModel.ApiKeys.GeminiApiKey;
        AnthropicKeyBox.Password = _viewModel.ApiKeys.AnthropicApiKey;
        GroqKeyBox.Password = _viewModel.ApiKeys.GroqApiKey;
    }

    private async void RunAiAgent_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedRecord is not ChargebackRecord record) return;

        try
        {
            var agent = AiAgentFactory.Create();
            var decision = await agent.EvaluateAsync(record);
            record.AiDecision = decision;
            record.FinalOutcome = decision.PredictedOutcome;

            ChargebackDataService.SaveDecisions(_viewModel.Records.ToList());
            _viewModel.RefreshStats();

            AuditLogService.Append(new DecisionAuditEntry
            {
                Timestamp = DateTime.Now,
                TransactionId = record.TransactionId,
                ReasonCode = record.ReasonCode,
                Actor = "AI Agent (UI)",
                Outcome = record.OutcomeLabel,
                Detail = $"Güven: {decision.ConfidenceScore:P0} — {decision.Reasoning}"
            });
            _viewModel.RefreshAuditHistory();
            _viewModel.ShowToast($"AI kararı: {record.OutcomeLabel} (güven %{decision.ConfidenceScore * 100:0})");
        }
        catch (Exception ex)
        {
            _viewModel.ShowToast($"AI değerlendirmesi başarısız oldu: {ex.Message}", "error");
        }
    }

    private void NavDashboard_Click(object sender, RoutedEventArgs e) => _viewModel.ActivePage = AppPage.Dashboard;

    private void NavTransactions_Click(object sender, RoutedEventArgs e) => _viewModel.ActivePage = AppPage.Transactions;

    private void NavHistory_Click(object sender, RoutedEventArgs e) => _viewModel.ActivePage = AppPage.History;

    private void NavSettings_Click(object sender, RoutedEventArgs e) => _viewModel.ActivePage = AppPage.Settings;

    private void ReasonCodeList_Click(object sender, RoutedEventArgs e)
    {
        new ReasonCodeWindow { Owner = this }.ShowDialog();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.ReloadFromDisk();
        _viewModel.ShowToast("Veriler yenilendi", "info");
    }

    private void SimulateTransaction_Click(object sender, RoutedEventArgs e)
    {
        SimulateButton.IsEnabled = false;
        try
        {
            var newRecord = TransactionSimulator.AddRandomToIncoming();
            ChargebackDataService.ApplyDecisionEngine(newRecord);
            _viewModel.Records.Add(newRecord);
            ChargebackDataService.SaveDecisions(_viewModel.Records.ToList());
            _viewModel.SelectedRecord = newRecord;
            _viewModel.RefreshStats();
            _viewModel.ShowToast($"Yeni işlem eklendi: {newRecord.TransactionId} ({newRecord.ZoneLabel})");
        }
        finally
        {
            SimulateButton.IsEnabled = true;
        }
    }

    private async void EvaluateAllPending_Click(object sender, RoutedEventArgs e)
    {
        var pending = _viewModel.Records.Where(r => r.Zone == DecisionZone.Gray && r.AiDecision is null).ToList();
        if (pending.Count == 0) return;

        EvaluateAllButton.IsEnabled = false;
        var originalContent = EvaluateAllButton.Content;
        var agent = AiAgentFactory.Create();
        var done = 0;

        try
        {
            foreach (var record in pending)
            {
                if (done > 0)
                {
                    // Free tier dakikalık istek limitine baştan takılmamak için istekler arasına ufak bir boşluk koyuyoruz.
                    await Task.Delay(1500);
                }

                var decision = await agent.EvaluateAsync(record);
                record.AiDecision = decision;
                record.FinalOutcome = decision.PredictedOutcome;

                AuditLogService.Append(new DecisionAuditEntry
                {
                    Timestamp = DateTime.Now,
                    TransactionId = record.TransactionId,
                    ReasonCode = record.ReasonCode,
                    Actor = "AI Agent (UI, toplu)",
                    Outcome = record.OutcomeLabel,
                    Detail = $"Güven: {decision.ConfidenceScore:P0} — {decision.Reasoning}"
                });

                done++;
                EvaluateAllButton.Content = $"Değerlendiriliyor... ({done}/{pending.Count})";
            }

            ChargebackDataService.SaveDecisions(_viewModel.Records.ToList());
            _viewModel.RefreshStats();
            _viewModel.RefreshAuditHistory();
            _viewModel.ShowToast($"{pending.Count} kayıt AI ile değerlendirildi");
        }
        catch (Exception ex)
        {
            ChargebackDataService.SaveDecisions(_viewModel.Records.ToList());
            _viewModel.RefreshStats();
            _viewModel.RefreshAuditHistory();
            _viewModel.ShowToast($"AI değerlendirmesi başarısız oldu: {ex.Message}", "error");
        }
        finally
        {
            EvaluateAllButton.Content = originalContent;
            EvaluateAllButton.IsEnabled = true;
        }
    }

    private void OverrideInFavor_Click(object sender, RoutedEventArgs e) => ConfirmAndOverride(PredictedOutcome.InFavor);

    private void OverrideAgainst_Click(object sender, RoutedEventArgs e) => ConfirmAndOverride(PredictedOutcome.Against);

    private void ConfirmAndOverride(PredictedOutcome outcome)
    {
        if (_viewModel.SelectedRecord is not ChargebackRecord record) return;

        var label = outcome == PredictedOutcome.InFavor ? "Lehe" : "Aleyhe";
        var result = MessageBox.Show(
            $"{record.TransactionId} işleminin sonucunu manuel olarak '{label}' olarak değiştirmek üzeresiniz. " +
            "Bu, mevcut otomatik/AI kararının üzerine yazılacak.\n\nEmin misiniz?",
            "Kararı Değiştir",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);

        if (result == MessageBoxResult.Yes)
        {
            OverrideOutcome(outcome);
        }
    }

    private void OverrideOutcome(PredictedOutcome outcome)
    {
        if (_viewModel.SelectedRecord is not ChargebackRecord record) return;

        record.FinalOutcome = outcome;
        record.IsManualOverride = true;
        ChargebackDataService.SaveDecisions(_viewModel.Records.ToList());

        AuditLogService.Append(new DecisionAuditEntry
        {
            Timestamp = DateTime.Now,
            TransactionId = record.TransactionId,
            ReasonCode = record.ReasonCode,
            Actor = "Kullanıcı (UI, manuel override)",
            Outcome = record.OutcomeLabel,
            Detail = "Operatör, otomatik/AI kararını geçersiz kılıp elle karar verdi."
        });
        _viewModel.RefreshAuditHistory();
        _viewModel.RefreshStats();
        _viewModel.ShowToast($"{record.TransactionId} için karar '{record.OutcomeLabel}' olarak güncellendi");
    }

    private void ClearSelection_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.SelectedRecord = null;
    }

    private void FirstPage_Click(object sender, RoutedEventArgs e) => _viewModel.CurrentPage = 1;

    private void PrevPage_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.CurrentPage > 1) _viewModel.CurrentPage--;
    }

    private void NextPage_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.CurrentPage < _viewModel.TotalPages) _viewModel.CurrentPage++;
    }

    private void LastPage_Click(object sender, RoutedEventArgs e) => _viewModel.CurrentPage = _viewModel.TotalPages;

    private void ExportCsv_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "CSV dosyası (*.csv)|*.csv",
            FileName = $"chargeback-export-{DateTime.Now:yyyyMMdd-HHmmss}.csv"
        };

        if (dialog.ShowDialog() != true) return;

        var records = _viewModel.RecordsView.Cast<ChargebackRecord>();
        var csv = CsvExportService.BuildCsv(records);
        File.WriteAllText(dialog.FileName, csv, new UTF8Encoding(true));
        _viewModel.ShowToast("CSV dosyası kaydedildi");
    }

    private void SaveThresholds_Click(object sender, RoutedEventArgs e)
    {
        ThresholdService.Save(_viewModel.Thresholds);
        _viewModel.ShowToast("Eşik değerleri kaydedildi");
    }

    private void SaveApiKeys_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.ApiKeys.GeminiApiKey = GeminiKeyBox.Password;
        _viewModel.ApiKeys.AnthropicApiKey = AnthropicKeyBox.Password;
        _viewModel.ApiKeys.GroqApiKey = GroqKeyBox.Password;
        ApiKeyService.Save(_viewModel.ApiKeys);
        _viewModel.RefreshActiveProviderName();
        _viewModel.ShowToast($"AI anahtarları kaydedildi (aktif: {_viewModel.ActiveProviderName})");
    }
}
