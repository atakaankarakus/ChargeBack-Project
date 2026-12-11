using System.Threading;
using System.Threading.Tasks;
using ChargebackCore.Models;

namespace ChargebackCore.Services.AiAgent;

// API key yokken kullanılan varsayılan agent. Deterministik, ağ çağrısı yapmaz.
// Gerçek FakeAiAgentService'i IAiDecisionAgent sözleşmesine sarar.
public class FakeAiDecisionAgent : IAiDecisionAgent
{
    public Task<AiDecision> EvaluateAsync(ChargebackRecord record, CancellationToken ct = default)
        => Task.FromResult(FakeAiAgentService.Evaluate(record));
}
