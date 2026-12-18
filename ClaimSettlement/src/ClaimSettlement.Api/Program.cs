using ClaimSettlement.Api;

var builder = WebApplication.CreateBuilder(args);


var baseAddress = builder.Configuration["PolicyAdmin:BaseUrl"];
if (!Uri.TryCreate(baseAddress, UriKind.Absolute, out var policyUri) ||
    (policyUri.Scheme != Uri.UriSchemeHttp && policyUri.Scheme != Uri.UriSchemeHttps))
    throw new InvalidOperationException("PolicyAdmin:BaseUrl must be a valid absolute HTTP(S) URL.");

builder.Services.AddHttpClient<IPolicyGateway, HttpPolicyGateway>(client =>
{
    client.BaseAddress = new Uri(policyUri.AbsoluteUri.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddSingleton<SettlementEvaluator>();
builder.Services.AddSingleton<InMemoryDecisionRecorder>();
builder.Services.AddSingleton<IDecisionRecorder>(sp => sp.GetRequiredService<InMemoryDecisionRecorder>());
builder.Services.AddScoped<ClaimSettlementService>();

var app = builder.Build();
app.MapGet("/", () =>
    Results.Ok("Claim Settlement API is running successfully!"));
app.MapPost("/claim-settlement", async (
    ClaimRequest? request,
    ClaimSettlementService service,
    CancellationToken cancellationToken) =>
{
    if (request is null)
        return Results.BadRequest(new { error = "Request body is required." });
    if (string.IsNullOrWhiteSpace(request.PolicyNumber) ||
        request.ClaimAmount <= 0 || request.PropertyAgeYears < 0)
        return Results.BadRequest(new { error = "PolicyNumber must not be blank, ClaimAmount must be greater than zero, and PropertyAgeYears must not be negative." });

    try
    {
        var decision = await service.SettleAsync(request, cancellationToken);
        return decision is null
            ? Results.NotFound(new { error = "Policy not found." })
            : Results.Ok(decision);
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        // The client has disconnected/cancelled. No decision is recorded if cancellation
        // occurs before the recorder's atomic in-memory enqueue.
        return Results.StatusCode(499);
    }
    catch (PolicyDependencyException)
    {
        return Results.Problem(statusCode: StatusCodes.Status502BadGateway,
            title: "Policy service unavailable", detail: "Unable to retrieve policy data.");
    }
});
app.MapGet("/claim-settlement/test",
    (string policyNumber, decimal claimAmount, int propertyAgeYears) =>
    {
        return Results.Ok(new
        {
            PolicyNumber = policyNumber,
            ClaimAmount = claimAmount,
            PropertyAgeYears = propertyAgeYears,
            Message = "API GET endpoint working successfully"
        });
    });
app.Run();

public partial class Program { } // Enables WebApplicationFactory integration tests.
