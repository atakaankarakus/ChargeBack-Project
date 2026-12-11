using System.Threading;
using System.Threading.Tasks;

namespace ChargebackCore.Services.AiAgent;

// AI agent'ın gri alan kararı verirken çağırabileceği veri araçları (function calling tools).
// Şu an mock veriye bağlı (MockToolProvider); database geldiğinde aynı interface
// üzerinden gerçek veri kaynağına bağlı bir implementasyon eklenecek.
public interface ITransactionToolProvider
{
    Task<string> GetCustomerDisputeHistoryAsync(string customerId, CancellationToken ct = default);
    Task<string> GetProductChargebackRateAsync(string category, CancellationToken ct = default);
    Task<string> GetTransactionDeliveryProofAsync(string transactionId, CancellationToken ct = default);
    Task<string> GetMerchantRefundPolicyAsync(string merchantId, CancellationToken ct = default);

    // Diğerlerinin aksine mock değil — audit log'daki gerçek geçmiş kararlara bakar,
    // böylece AI aynı reason code için tutarlı/emsal kararlar verebilir.
    Task<string> GetReasonCodeHistoryAsync(string reasonCode, CancellationToken ct = default);
}
