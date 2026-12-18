namespace ClaimSettlement.Api;

public sealed class ClaimSettlementService(
    IPolicyGateway policies,
    SettlementEvaluator evaluator,
    IDecisionRecorder recorder)
{
    public async Task<SettlementDecision?> SettleAsync(ClaimRequest claim, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var policy = await policies.GetPolicyAsync(claim.PolicyNumber, cancellationToken);
        if (policy is null) return null;
        cancellationToken.ThrowIfCancellationRequested();
        var decision = evaluator.Evaluate(claim, policy);
        await recorder.RecordAsync(decision, cancellationToken);
        return decision;
    }
}
