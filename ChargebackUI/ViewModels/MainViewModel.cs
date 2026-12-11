using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using ChargebackCore.Models;
using ChargebackCore.Services;
using ChargebackCore.Services.AiAgent;

namespace ChargebackUI.ViewModels;

public enum AppPage { Dashboard, Transactions, History, Settings }

public class StatTile : INotifyPropertyChanged
{
    public string Label { get; set; } = "";
    public int Value { get; set; }
    public Brush AccentBrush { get; set; } = Brushes.White;

    public event PropertyChangedEventHandler? PropertyChanged;
}

public class BarItem
{
    public string Label { get; set; } = "";
    public int Count { get; set; }
    public double BarWidth { get; set; }
    public Brush AccentBrush { get; set; } = Brushes.White;
}

public class ToastMessage
{
    public string Text { get; set; } = "";
    public string Type { get; set; } = "success"; // success, error, info
}

public class MainViewModel : INotifyPropertyChanged
{
    private const double MaxBarWidth = 160;

    public ObservableCollection<ChargebackRecord> Records { get; }
    public ObservableCollection<StatTile> StatTiles { get; } = new();
    public ObservableCollection<BarItem> ZoneBars { get; } = new();
    public ObservableCollection<BarItem> OutcomeBars { get; } = new();
    public ObservableCollection<BarItem> DecisionTrendBars { get; } = new();
    public ObservableCollection<DecisionAuditEntry> AuditHistory { get; } = new();
    public ObservableCollection<ToastMessage> Toasts { get; } = new();
    public ThresholdSettings Thresholds { get; } = ThresholdService.Load();
    public ApiKeySettings ApiKeys { get; } = ApiKeyService.Load();

    private string _activeProviderName = AiAgentFactory.ActiveProviderName();
    public string ActiveProviderName
    {
        get => _activeProviderName;
        private set { _activeProviderName = value; OnPropertyChanged(); }
    }

    public void RefreshActiveProviderName() => ActiveProviderName = AiAgentFactory.ActiveProviderName();

    private AppPage _activePage = AppPage.Dashboard;
    public AppPage ActivePage
    {
        get => _activePage;
        set
        {
            _activePage = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsDashboardPage));
            OnPropertyChanged(nameof(IsTransactionsPage));
            OnPropertyChanged(nameof(IsHistoryPage));
            OnPropertyChanged(nameof(IsSettingsPage));
        }
    }

    public bool IsDashboardPage => ActivePage == AppPage.Dashboard;
    public bool IsTransactionsPage => ActivePage == AppPage.Transactions;
    public bool IsHistoryPage => ActivePage == AppPage.History;
    public bool IsSettingsPage => ActivePage == AppPage.Settings;

    public ObservableCollection<DecisionAuditEntry> AllAuditHistory { get; } = new();

    private readonly ICollectionView _recordsView;
    public ICollectionView RecordsView => _recordsView;

    public ObservableCollection<ChargebackRecord> PagedRecords { get; } = new();

    private int _pageSize = 25;
    public int PageSize
    {
        get => _pageSize;
        set { _pageSize = value; OnPropertyChanged(); ResetToFirstPage(); }
    }

    private int _currentPage = 1;
    public int CurrentPage
    {
        get => _currentPage;
        set { _currentPage = value; OnPropertyChanged(); RefreshPagedRecords(); }
    }

    private int _totalPages = 1;
    public int TotalPages
    {
        get => _totalPages;
        private set { _totalPages = value; OnPropertyChanged(); }
    }

    private int _totalFilteredCount;
    public int TotalFilteredCount
    {
        get => _totalFilteredCount;
        private set { _totalFilteredCount = value; OnPropertyChanged(); }
    }

    private ChargebackRecord? _selectedRecord;
    public ChargebackRecord? SelectedRecord
    {
        get => _selectedRecord;
        set { _selectedRecord = value; OnPropertyChanged(); RefreshAuditHistory(); }
    }

    private string _searchText = "";
    public string SearchText
    {
        get => _searchText;
        set { _searchText = value; OnPropertyChanged(); _recordsView.Refresh(); ResetToFirstPage(); }
    }

    private string _zoneFilterText = "";
    public string ZoneFilterText
    {
        get => _zoneFilterText;
        set { _zoneFilterText = value; OnPropertyChanged(); _recordsView.Refresh(); ResetToFirstPage(); }
    }

    private string _outcomeFilterText = "";
    public string OutcomeFilterText
    {
        get => _outcomeFilterText;
        set { _outcomeFilterText = value; OnPropertyChanged(); _recordsView.Refresh(); ResetToFirstPage(); }
    }

    public MainViewModel()
    {
        Records = new ObservableCollection<ChargebackRecord>(ChargebackDataService.LoadRecords());
        _recordsView = CollectionViewSource.GetDefaultView(Records);
        _recordsView.Filter = FilterRecord;
        _recordsView.CollectionChanged += (_, _) => RefreshPagedRecords();
        SelectedRecord = Records.FirstOrDefault();
        RefreshStats();
        RefreshPagedRecords();
    }

    private void ResetToFirstPage()
    {
        _currentPage = 1;
        OnPropertyChanged(nameof(CurrentPage));
        RefreshPagedRecords();
    }

    public void RefreshPagedRecords()
    {
        var all = _recordsView.Cast<ChargebackRecord>().ToList();
        TotalFilteredCount = all.Count;
        TotalPages = _pageSize <= 0 ? 1 : Math.Max(1, (int)Math.Ceiling(all.Count / (double)_pageSize));

        if (_currentPage > TotalPages) _currentPage = TotalPages;
        if (_currentPage < 1) _currentPage = 1;

        PagedRecords.Clear();
        foreach (var r in all.Skip((_currentPage - 1) * _pageSize).Take(_pageSize))
        {
            PagedRecords.Add(r);
        }
    }

    private bool FilterRecord(object obj)
    {
        if (obj is not ChargebackRecord r) return false;

        if (!string.IsNullOrWhiteSpace(_searchText))
        {
            var term = _searchText.Trim();
            var matches = r.TransactionId.Contains(term, StringComparison.OrdinalIgnoreCase)
                || r.CustomerId.Contains(term, StringComparison.OrdinalIgnoreCase)
                || r.MerchantId.Contains(term, StringComparison.OrdinalIgnoreCase);
            if (!matches) return false;
        }

        if (!string.IsNullOrEmpty(_zoneFilterText) && Enum.TryParse<DecisionZone>(_zoneFilterText, out var zone) && r.Zone != zone)
            return false;

        if (!string.IsNullOrEmpty(_outcomeFilterText) && Enum.TryParse<PredictedOutcome>(_outcomeFilterText, out var outcome) && r.FinalOutcome != outcome)
            return false;

        return true;
    }

    public void RefreshAuditHistory()
    {
        AuditHistory.Clear();
        if (SelectedRecord is null) return;
        foreach (var entry in AuditLogService.GetForTransaction(SelectedRecord.TransactionId))
        {
            AuditHistory.Add(entry);
        }
    }

    public void ReloadFromDisk()
    {
        Records.Clear();
        foreach (var record in ChargebackDataService.LoadRecords())
        {
            Records.Add(record);
        }
        SelectedRecord = Records.FirstOrDefault();
        RefreshStats();
    }

    public void RefreshStats()
    {
        StatTiles.Clear();
        StatTiles.Add(new StatTile { Label = "Toplam İşlem", Value = Records.Count, AccentBrush = Brushes.White });
        StatTiles.Add(new StatTile { Label = "Yeşil Alan", Value = Records.Count(r => r.Zone == DecisionZone.Green), AccentBrush = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A)) });
        StatTiles.Add(new StatTile { Label = "Kırmızı Alan", Value = Records.Count(r => r.Zone == DecisionZone.Red), AccentBrush = new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26)) });
        StatTiles.Add(new StatTile { Label = "Gri Alan (AI)", Value = Records.Count(r => r.Zone == DecisionZone.Gray), AccentBrush = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80)) });
        StatTiles.Add(new StatTile { Label = "Lehe Sonuçlanan", Value = Records.Count(r => r.FinalOutcome == PredictedOutcome.InFavor), AccentBrush = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A)) });
        StatTiles.Add(new StatTile { Label = "Aleyhe Sonuçlanan", Value = Records.Count(r => r.FinalOutcome == PredictedOutcome.Against), AccentBrush = new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26)) });

        RefreshCharts();
    }

    private void RefreshCharts()
    {
        var green = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A));
        var red = new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26));
        var gray = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
        var mutedGray = new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF));

        var zoneCounts = new (string Label, int Count, Brush Brush)[]
        {
            ("Yeşil", Records.Count(r => r.Zone == DecisionZone.Green), green),
            ("Kırmızı", Records.Count(r => r.Zone == DecisionZone.Red), red),
            ("Gri", Records.Count(r => r.Zone == DecisionZone.Gray), gray),
        };
        FillBars(ZoneBars, zoneCounts);

        var outcomeCounts = new (string Label, int Count, Brush Brush)[]
        {
            ("Lehe", Records.Count(r => r.FinalOutcome == PredictedOutcome.InFavor), green),
            ("Aleyhe", Records.Count(r => r.FinalOutcome == PredictedOutcome.Against), red),
            ("Bekliyor", Records.Count(r => r.FinalOutcome == PredictedOutcome.Pending), mutedGray),
        };
        FillBars(OutcomeBars, outcomeCounts);

        RefreshDecisionTrend();
    }

    private void RefreshDecisionTrend()
    {
        var accent = new SolidColorBrush(Color.FromRgb(0xF0, 0x35, 0x7F));
        var entries = AuditLogService.LoadAll();
        var today = DateTime.Today;

        var dayCounts = Enumerable.Range(0, 14)
            .Select(i => today.AddDays(-13 + i))
            .Select(d => (Label: d.ToString("dd.MM"), Count: entries.Count(e => e.Timestamp.Date == d), Brush: (Brush)accent))
            .ToArray();

        FillBars(DecisionTrendBars, dayCounts);

        AllAuditHistory.Clear();
        foreach (var entry in entries.OrderByDescending(e => e.Timestamp))
        {
            AllAuditHistory.Add(entry);
        }
    }

    private static void FillBars(ObservableCollection<BarItem> target, (string Label, int Count, Brush Brush)[] items)
    {
        target.Clear();
        var max = items.Length == 0 ? 0 : items.Max(i => i.Count);
        foreach (var item in items)
        {
            target.Add(new BarItem
            {
                Label = item.Label,
                Count = item.Count,
                AccentBrush = item.Brush,
                BarWidth = max == 0 ? 0 : item.Count * MaxBarWidth / max
            });
        }
    }

    public void ShowToast(string text, string type = "success")
    {
        var toast = new ToastMessage { Text = text, Type = type };
        Toasts.Add(toast);
        _ = RemoveToastAfterDelay(toast);
    }

    private async Task RemoveToastAfterDelay(ToastMessage toast)
    {
        await Task.Delay(3000);
        Application.Current.Dispatcher.Invoke(() => Toasts.Remove(toast));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
