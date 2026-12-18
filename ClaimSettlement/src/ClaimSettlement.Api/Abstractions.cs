namespace ClaimSettlement.Api;

public interface IPolicyGateway
{
    Task<PolicyDetails?> GetPolicyAsync(string policyNumber, CancellationToken cancellationToken);
}

public interface IDecisionRecorder
{
    Task RecordAsync(SettlementDecision decision, CancellationToken cancellationToken);
}

public sealed class PolicyDependencyException : Exception
{
    public PolicyDependencyException(string message, Exception? inner = null) : base(message, inner) { }
}
