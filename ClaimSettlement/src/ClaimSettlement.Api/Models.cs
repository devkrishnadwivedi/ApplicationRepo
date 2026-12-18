namespace ClaimSettlement.Api;

// Public HTTP boundary contracts. Do not change property names or meanings.
public record ClaimRequest(string PolicyNumber, decimal ClaimAmount, int PropertyAgeYears);
public record SettlementDecision(string PolicyNumber, bool IsApproved, string StatusReason);

// Internal policy representation; the external JSON is deserialized into this model.
public record PolicyDetails(decimal CoverageLimit, bool IsActive);
