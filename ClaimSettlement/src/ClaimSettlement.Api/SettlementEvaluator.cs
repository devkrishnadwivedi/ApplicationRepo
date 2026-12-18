namespace ClaimSettlement.Api;

// Pure business logic: no HTTP, DI, database or storage dependency.
public sealed class SettlementEvaluator
{
    public SettlementDecision Evaluate(ClaimRequest claim, PolicyDetails policy)
    {
        ArgumentNullException.ThrowIfNull(claim);
        ArgumentNullException.ThrowIfNull(policy);

        string reason;
        if (!policy.IsActive)
            reason = "Policy Inactive";
        else if (claim.ClaimAmount > policy.CoverageLimit)
            reason = "Coverage Limit Exceeded";
        else if (claim.ClaimAmount > (claim.PropertyAgeYears <= 30 ? 3000m : 1000m))
            reason = "Adjuster Review Required";
        else
            reason = "Auto-Settled";

        return new SettlementDecision(claim.PolicyNumber, reason == "Auto-Settled", reason);
    }
}
