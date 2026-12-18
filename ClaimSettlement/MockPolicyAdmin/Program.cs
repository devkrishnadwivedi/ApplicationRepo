var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

app.MapGet("/policies/{policyNumber}", (string policyNumber) =>
{
    if (policyNumber == "POL123")
    {
        return Results.Ok(new
        {
            CoverageLimit = 10000,
            IsActive = true
        });
    }

    return Results.NotFound(new
    {
        Message = "Policy not found"
    });
});

app.Run();