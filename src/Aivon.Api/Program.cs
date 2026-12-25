using Aivon.Capabilities;
using Aivon.Runtime;
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddAivon(_ => { });
builder.Services.AddAivonCapabilities();
var app = builder.Build();
app.MapGet("/health/live", () => Results.Ok(new { status = "live" }));
app.MapGet("/health/ready", (AivonRuntimeState state) => state.IsReady ? Results.Ok(new { status = "ready" }) : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));
app.MapGet("/api", () => Results.Ok(new { name = "Aivon", description = "AI-Native .NET Application Framework", version = "0.1.0" }));
app.Run();
public partial class Program { }
