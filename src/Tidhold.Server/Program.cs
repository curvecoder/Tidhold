using Tidhold.Server.Health;
using Tidhold.Server.Network;
using Tidhold.Server.Security;
using Tidhold.Server.Storage;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddTidholdStorage(builder.Configuration);
builder.Services.AddTidholdReverseProxy(builder.Configuration);
builder.Services.AddTidholdSecurityLog(builder.Configuration);
builder.Services.AddTidholdRateLimiting(builder.Configuration);
builder.Services.AddTidholdHealthChecks();

var app = builder.Build();

// First, so that every later step sees the client address and scheme sent by the trusted proxy.
app.UseForwardedHeaders();
app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseRateLimiter();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapHealthEndpoints();
app.MapFallbackToFile("index.html");

await app.RunAsync().ConfigureAwait(false);
