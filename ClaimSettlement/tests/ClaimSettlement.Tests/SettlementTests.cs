using System.Net;
using System.Net.Http.Json;
using ClaimSettlement.Api;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ClaimSettlement.Tests;

public class SettlementTests
{
    private readonly SettlementEvaluator _evaluator = new();

    [Theory]
    [InlineData(false, 10000, 500, 10, false, "Policy Inactive")]
    [InlineData(true, 1000, 1500, 10, false, "Coverage Limit Exceeded")]
    [InlineData(true, 10000, 3500, 10, false, "Adjuster Review Required")]
    [InlineData(true, 10000, 1500, 35, false, "Adjuster Review Required")]
    [InlineData(true, 10000, 2500, 10, true, "Auto-Settled")]
    [InlineData(true, 10000, 3000, 30, true, "Auto-Settled")]
    [InlineData(true, 10000, 1000, 31, true, "Auto-Settled")]
    [InlineData(true, 10000, 1001, 31, false, "Adjuster Review Required")]
    [InlineData(false, 100, 5000, 40, false, "Policy Inactive")]
    [InlineData(true, 100, 5000, 40, false, "Coverage Limit Exceeded")]
    public void Rules_and_precedence(bool active, int coverage, int amount, int age,
        bool approved, string reason)
    {
        var result = _evaluator.Evaluate(new ClaimRequest("P1", amount, age),
            new PolicyDetails(coverage, active));
        Assert.Equal("P1", result.PolicyNumber);
        Assert.Equal(approved, result.IsApproved);
        Assert.Equal(reason, result.StatusReason);
    }

    [Fact]
    public async Task Records_decision_after_successful_lookup()
    {
        var recorder = new FakeRecorder();
        var service = new ClaimSettlementService(new FakeGateway(new(10000, true)), _evaluator, recorder);
        var result = await service.SettleAsync(new("P1", 2500, 10), CancellationToken.None);
        Assert.Equal(result, Assert.Single(recorder.Decisions));
    }

    [Fact]
    public async Task Missing_policy_is_not_recorded()
    {
        var recorder = new FakeRecorder();
        var service = new ClaimSettlementService(new FakeGateway(null), _evaluator, recorder);
        Assert.Null(await service.SettleAsync(new("P1", 500, 10), CancellationToken.None));
        Assert.Empty(recorder.Decisions);
    }

    [Fact]
    public async Task Cancellation_is_forwarded_and_not_recorded()
    {
        using var cts = new CancellationTokenSource();
        var recorder = new FakeRecorder();
        var gateway = new CancelGateway();
        var service = new ClaimSettlementService(gateway, _evaluator, recorder);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.SettleAsync(new("P1", 500, 10), cts.Token));
        Assert.Empty(recorder.Decisions);
    }

    [Fact]
    public async Task Http_gateway_maps_404_to_missing_policy()
    {
        using var client = new HttpClient(new StubHttpHandler(_ => new(HttpStatusCode.NotFound)))
            { BaseAddress = new Uri("http://localhost/") };
        var gateway = new HttpPolicyGateway(client);
        Assert.Null(await gateway.GetPolicyAsync("P1", CancellationToken.None));
    }

    [Fact]
    public async Task Http_gateway_parses_policy_json()
    {
        using var client = new HttpClient(new StubHttpHandler(_ => new(HttpStatusCode.OK)
        { Content = JsonContent.Create(new { coverageLimit = 10000, isActive = true }) }))
            { BaseAddress = new Uri("http://localhost/") };
        Assert.Equal(new PolicyDetails(10000, true),
            await new HttpPolicyGateway(client).GetPolicyAsync("P1", CancellationToken.None));
    }

    [Fact]
    public async Task Http_gateway_converts_server_failure()
    {
        using var client = new HttpClient(new StubHttpHandler(_ => new(HttpStatusCode.ServiceUnavailable)))
            { BaseAddress = new Uri("http://localhost/") };
        await Assert.ThrowsAsync<PolicyDependencyException>(() =>
            new HttpPolicyGateway(client).GetPolicyAsync("P1", CancellationToken.None));
    }

    [Theory]
    [InlineData("", 100, 10)]
    [InlineData("P1", 0, 10)]
    [InlineData("P1", 100, -1)]
    public async Task Api_rejects_invalid_input(string number, int amount, int age)
    {
        await using var factory = new TestFactory(new FakeGateway(new(10000, true)));
        var response = await factory.CreateClient().PostAsJsonAsync("/claim-settlement",
            new ClaimRequest(number, amount, age));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Api_returns_decision_and_records_it()
    {
        await using var factory = new TestFactory(new FakeGateway(new(10000, true)));
        var response = await factory.CreateClient().PostAsJsonAsync("/claim-settlement",
            new ClaimRequest("P1", 2500, 10));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var decision = await response.Content.ReadFromJsonAsync<SettlementDecision>();
        Assert.Equal("Auto-Settled", decision!.StatusReason);
        Assert.Single(factory.Services.GetRequiredService<InMemoryDecisionRecorder>().Snapshot());
    }

    [Fact]
    public async Task Api_returns_404_without_recording()
    {
        await using var factory = new TestFactory(new FakeGateway(null));
        var response = await factory.CreateClient().PostAsJsonAsync("/claim-settlement",
            new ClaimRequest("missing", 100, 1));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(factory.Services.GetRequiredService<InMemoryDecisionRecorder>().Snapshot());
    }

    [Fact]
    public async Task Api_returns_502_without_recording()
    {
        await using var factory = new TestFactory(new ErrorGateway());
        var response = await factory.CreateClient().PostAsJsonAsync("/claim-settlement",
            new ClaimRequest("P1", 100, 1));
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Empty(factory.Services.GetRequiredService<InMemoryDecisionRecorder>().Snapshot());
    }

    private sealed class FakeGateway(PolicyDetails? policy) : IPolicyGateway
    {
        public Task<PolicyDetails?> GetPolicyAsync(string _, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult(policy); }
    }
    private sealed class ErrorGateway : IPolicyGateway
    {
        public Task<PolicyDetails?> GetPolicyAsync(string _, CancellationToken token)
            => throw new PolicyDependencyException("simulated");
    }
    private sealed class CancelGateway : IPolicyGateway
    {
        public Task<PolicyDetails?> GetPolicyAsync(string _, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult<PolicyDetails?>(null); }
    }
    private sealed class FakeRecorder : IDecisionRecorder
    {
        public List<SettlementDecision> Decisions { get; } = new();
        public Task RecordAsync(SettlementDecision decision, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Decisions.Add(decision); return Task.CompletedTask; }
    }
    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult(respond(request)); }
    }
    private sealed class TestFactory(IPolicyGateway gateway) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IPolicyGateway>();
                services.AddSingleton(gateway);
            });
        }
    }
}
