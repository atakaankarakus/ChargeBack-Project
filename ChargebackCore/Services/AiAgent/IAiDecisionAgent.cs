using System.Threading;
using System.Threading.Tasks;
using ChargebackCore.Models;

namespace ChargebackCore.Services.AiAgent;

// Gri alandaki bir chargeback için uçtan uca değerlendirme yapıp
// gerekçeli bir karar (AiDecision) üreten agent'ların ortak sözleşmesi.
// Somut implementasyonlar: FakeAiDecisionAgent (mock, key gerektirmez),
// ClaudeAiAgentService (gerçek LLM + tool use).
public interface IAiDecisionAgent
{
    Task<AiDecision> EvaluateAsync(ChargebackRecord record, CancellationToken ct = default);
}
