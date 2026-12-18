using Tidhold.Server.Health;
using Tidhold.Server.Security;
using Tidhold.Server.Storage;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddTidholdStorage(builder.Configuration);
builder.Services.AddTidholdHealthChecks();

var app = builder.Build();

app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapHealthEndpoints();
app.MapFallbackToFile("index.html");

await app.RunAsync().ConfigureAwait(false);
