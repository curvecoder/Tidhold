using Tidhold.Server.Data;
using Tidhold.Server.Health;
using Tidhold.Server.Network;
using Tidhold.Server.Security;
using Tidhold.Server.Storage;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddProblemDetails();
builder.Services.AddTidholdStorage(builder.Configuration);
builder.Services.AddTidholdDatabase(builder.Configuration);
builder.Services.AddTidholdReverseProxy(builder.Configuration);
builder.Services.AddTidholdSecurityHeaders(builder.Configuration);
builder.Services.AddTidholdSecurityLog(builder.Configuration);
builder.Services.AddTidholdRateLimiting(builder.Configuration);
builder.Services.AddTidholdHealthChecks(builder.Configuration);

var app = builder.Build();

// First, so that every later step sees the client address and scheme sent by the trusted proxy.
app.UseTidholdForwardedHeaders();
app.UseExceptionHandler();
app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseRateLimiter();
app.UseOutputCache();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapHealthEndpoints();

// An unknown API route answers 404 in problem+json; without it the interface fallback would answer 200 with index.html.
app.MapFallback("/api/{**path}", () => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound));
app.MapFallbackToFile("index.html");

await app.RunAsync().ConfigureAwait(false);
