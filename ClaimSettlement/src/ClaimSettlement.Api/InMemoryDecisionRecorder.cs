using System.Collections.Concurrent;

namespace ClaimSettlement.Api;

public sealed class InMemoryDecisionRecorder : IDecisionRecorder
{
    private readonly ConcurrentQueue<SettlementDecision> _decisions = new();
    public IReadOnlyList<SettlementDecision> Snapshot() => _decisions.ToArray();

    public Task RecordAsync(SettlementDecision decision, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _decisions.Enqueue(decision);
        return Task.CompletedTask;
    }
}
