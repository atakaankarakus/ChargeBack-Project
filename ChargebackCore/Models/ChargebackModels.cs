using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ChargebackCore.Models;

public enum DecisionZone
{
    Green,
    Red,
    Gray
}

public enum PredictedOutcome
{
    InFavor,
    Against,
    Pending
}

public class ToolCallResult
{
    public string ToolName { get; set; } = "";
    public string Summary { get; set; } = "";
}

public class AiDecision
{
    public PredictedOutcome PredictedOutcome { get; set; }
    public double ConfidenceScore { get; set; }
    public string Reasoning { get; set; } = "";
    public List<string> Evidence { get; set; } = new();
    public List<ToolCallResult> ToolCalls { get; set; } = new();
}

public class DecisionAuditEntry
{
    public DateTime Timestamp { get; set; }
    public string TransactionId { get; set; } = "";
    public string ReasonCode { get; set; } = "";
    public string Actor { get; set; } = "";
    public string Outcome { get; set; } = "";
    public string Detail { get; set; } = "";
}

public class ChargebackRecord : INotifyPropertyChanged
{
    public string TransactionId { get; set; } = "";
    public string CustomerId { get; set; } = "";
    public string MerchantId { get; set; } = "";
    public string ReasonCode { get; set; } = "";
    public string ReasonDescription { get; set; } = "";
    public string ProductCategory { get; set; } = "genel";
    public decimal Amount { get; set; }
    public DateTime ChargebackDate { get; set; }
    public int RepresentmentDaysLeft { get; set; }
    public bool DocumentationComplete { get; set; }
    public DecisionZone Zone { get; set; }
    public string ZoneReason { get; set; } = "";

    private PredictedOutcome _finalOutcome = PredictedOutcome.Pending;
    public PredictedOutcome FinalOutcome
    {
        get => _finalOutcome;
        set { _finalOutcome = value; OnPropertyChanged(); OnPropertyChanged(nameof(OutcomeLabel)); }
    }

    private AiDecision? _aiDecision;
    public AiDecision? AiDecision
    {
        get => _aiDecision;
        set { _aiDecision = value; OnPropertyChanged(); }
    }

    private bool _isManualOverride;
    public bool IsManualOverride
    {
        get => _isManualOverride;
        set { _isManualOverride = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public string ZoneLabel => Zone switch
    {
        DecisionZone.Green => "Yeşil (Otomatik Lehe)",
        DecisionZone.Red => "Kırmızı (Otomatik Aleyhe)",
        DecisionZone.Gray => "Gri (AI Agent)",
        _ => "-"
    };

    public string OutcomeLabel => FinalOutcome switch
    {
        PredictedOutcome.InFavor => "Lehe",
        PredictedOutcome.Against => "Aleyhe",
        _ => "Bekliyor"
    };
}
