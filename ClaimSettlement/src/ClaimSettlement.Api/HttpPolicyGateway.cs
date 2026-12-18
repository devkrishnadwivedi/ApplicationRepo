using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ClaimSettlement.Api;

public sealed class HttpPolicyGateway(HttpClient httpClient) : IPolicyGateway
{
    public async Task<PolicyDetails?> GetPolicyAsync(string policyNumber, CancellationToken cancellationToken)
    {
        try
        {
            // Escape the identifier so it cannot alter the route/query.
            using var response = await httpClient.GetAsync(
                $"policies/{Uri.EscapeDataString(policyNumber)}", cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return null;
            if (!response.IsSuccessStatusCode)
                throw new PolicyDependencyException("Policy Admin System returned an unsuccessful status.");

            var policy = await response.Content.ReadFromJsonAsync<PolicyDetails>(
                cancellationToken: cancellationToken);
            if (policy is null || policy.CoverageLimit < 0)
                throw new PolicyDependencyException("Policy Admin System returned invalid data.");
            return policy;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (PolicyDependencyException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException or TaskCanceledException)
        {
            throw new PolicyDependencyException("Policy Admin System could not be reached or returned invalid data.", ex);
        }
    }
}
