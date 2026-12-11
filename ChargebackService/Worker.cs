using ChargebackCore.Models;
using ChargebackCore.Services;
using ChargebackCore.Services.AiAgent;

namespace ChargebackService;

public class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;
    private readonly string _transactionsFilePath;
    private readonly string _decisionsFilePath;
    private readonly SemaphoreSlim _processLock = new(1, 1);
    private FileSystemWatcher? _watcher;

    public Worker(ILogger<Worker> logger, IConfiguration config)
    {
        _logger = logger;
        // Config'te açıkça belirtilmediyse WPF/Web ile paylaşılan ortak klasör kullanılır —
        // böylece üçü de aynı incoming/decisions dosyalarını görür.
        _transactionsFilePath = config["TransactionsFilePath"] ?? SharedDataPaths.IncomingTransactionsPath;
        _decisionsFilePath = config["DecisionsFilePath"] ?? SharedDataPaths.DecisionsPath;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        SharedDataPaths.EnsureSeedData();
        _logger.LogInformation("Chargeback Karar Servisi başladı. İzlenen dosya: {Path}", _transactionsFilePath);

        await ProcessAsync(stoppingToken);
        StartWatching();

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Servis durduruluyor.
        }
    }

    private void StartWatching()
    {
        var directory = Path.GetDirectoryName(_transactionsFilePath)!;
        Directory.CreateDirectory(directory);
        var fileName = Path.GetFileName(_transactionsFilePath);

        _watcher = new FileSystemWatcher(directory, fileName)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
            EnableRaisingEvents = true
        };

        _watcher.Changed += async (_, _) => await OnTransactionsFileChangedAsync();
        _watcher.Created += async (_, _) => await OnTransactionsFileChangedAsync();

        _logger.LogInformation("Dosya izleme aktif: {Directory}/{FileName}", directory, fileName);
    }

    private async Task OnTransactionsFileChangedAsync()
    {
        // Dosya yazımı bitene kadar kısa bir bekleme (debounce) — çakışan tetiklemeleri önler.
        await Task.Delay(400);
        _logger.LogInformation("Veri seti değişikliği algılandı, yeniden hesaplanıyor...");
        await ProcessAsync(CancellationToken.None);
    }

    private async Task ProcessAsync(CancellationToken ct)
    {
        if (!await _processLock.WaitAsync(0, ct))
        {
            return;
        }

        try
        {
            if (!File.Exists(_transactionsFilePath))
            {
                _logger.LogWarning("İşlem dosyası bulunamadı: {Path}", _transactionsFilePath);
                return;
            }

            List<ChargebackRecord> records;
            try
            {
                records = JsonTransactionReader.ReadFromFile(_transactionsFilePath);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "JSON okunamadı, işlem atlandı: {Path}", _transactionsFilePath);
                return;
            }

            _logger.LogInformation("{Count} işlem okundu, karar motoruna gönderiliyor...", records.Count);

            foreach (var record in records)
            {
                ChargebackDataService.ApplyDecisionEngine(record);

                switch (record.Zone)
                {
                    case DecisionZone.Green:
                        _logger.LogInformation("[YEŞİL] {Txn} -> Lehe | {Reason}", record.TransactionId, record.ZoneReason);
                        break;
                    case DecisionZone.Red:
                        _logger.LogInformation("[KIRMIZI] {Txn} -> Aleyhe | {Reason}", record.TransactionId, record.ZoneReason);
                        break;
                    case DecisionZone.Gray:
                        _logger.LogInformation("[GRİ] {Txn} -> AI agent devrede | {Reason}", record.TransactionId, record.ZoneReason);
                        await EvaluateWithAgentAsync(record, ct);
                        break;
                }
            }

            JsonTransactionReader.WriteToFile(_decisionsFilePath, records);
            _logger.LogInformation("Kararlar yazıldı: {Path}", _decisionsFilePath);
        }
        finally
        {
            _processLock.Release();
        }
    }

    private async Task EvaluateWithAgentAsync(ChargebackRecord record, CancellationToken ct)
    {
        try
        {
            var agent = AiAgentFactory.Create();
            var decision = await agent.EvaluateAsync(record, ct);
            record.AiDecision = decision;
            record.FinalOutcome = decision.PredictedOutcome;
            _logger.LogInformation("[GRİ->KARAR] {Txn} -> {Outcome} (güven: {Confidence:P0})",
                record.TransactionId, record.OutcomeLabel, decision.ConfidenceScore);

            AuditLogService.Append(new DecisionAuditEntry
            {
                Timestamp = DateTime.Now,
                TransactionId = record.TransactionId,
                ReasonCode = record.ReasonCode,
                Actor = "AI Agent (Service)",
                Outcome = record.OutcomeLabel,
                Detail = $"Güven: {decision.ConfidenceScore:P0} — {decision.Reasoning}"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AI agent {Txn} için değerlendirme yapamadı", record.TransactionId);
        }
    }

    public override void Dispose()
    {
        _watcher?.Dispose();
        _processLock.Dispose();
        base.Dispose();
        GC.SuppressFinalize(this);
    }
}
