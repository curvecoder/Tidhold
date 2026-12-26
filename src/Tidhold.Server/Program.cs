using Tidhold.Server.Access;
using Tidhold.Server.Accounts;
using Tidhold.Server.Activity;
using Tidhold.Server.Administration;
using Tidhold.Server.Api;
using Tidhold.Server.Blocking;
using Tidhold.Server.Calendars;
using Tidhold.Server.Chat;
using Tidhold.Server.Data;
using Tidhold.Server.Dav;
using Tidhold.Server.Emergency;
using Tidhold.Server.Files;
using Tidhold.Server.Groups;
using Tidhold.Server.Health;
using Tidhold.Server.Hosting;
using Tidhold.Server.Interface;
using Tidhold.Server.Links;
using Tidhold.Server.Localization;
using Tidhold.Server.Network;
using Tidhold.Server.Nextcloud;
using Tidhold.Server.Operations;
using Tidhold.Server.Passwords;
using Tidhold.Server.Previews;
using Tidhold.Server.Push;
using Tidhold.Server.Security;
using Tidhold.Server.Settings;
using Tidhold.Server.Storage;
using Tidhold.Server.Sync;

// The same program decodes each image for a thumbnail in a separate process, so that a crafted image never reaches the
// server's memory (ADR 0018).
if (args is [ThumbnailWorker.Argument, var thumbnailWork])
{
    return ThumbnailWorker.Run(thumbnailWork);
}

var builder = WebApplication.CreateBuilder(args);
AdministratorSettingsFile.Add(builder.Configuration, Environment.GetEnvironmentVariable(AdministratorSettingsFile.VariableName));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddTidholdServerTexts();
builder.Services.AddTidholdStorage(builder.Configuration);
builder.Services.AddTidholdKeyStorage(builder.Configuration);
builder.Services.AddTidholdDatabase(builder.Configuration);
builder.Services.AddTidholdFiles(builder.Configuration);
// Before the accounts: Identity only adds its own password hasher when none is registered yet.
builder.Services.AddTidholdPasswords(builder.Configuration);
builder.Services.AddTidholdPublicLinks(builder.Configuration);
builder.Services.AddTidholdPreviews(builder.Configuration);
builder.Services.AddTidholdMediaTypes(builder.Configuration);
builder.Services.AddTidholdAccounts(builder.Configuration);
builder.Services.AddTidholdAdministration(builder.Configuration);
builder.Services.AddTidholdGroups(builder.Configuration);
builder.Services.AddTidholdBlockList(builder.Configuration);
builder.Services.AddTidholdAllowedNetworks(builder.Configuration);
builder.Services.AddTidholdEmergency(builder.Configuration);
builder.Services.AddTidholdMigration(builder.Configuration);
builder.Services.AddTidholdReverseProxy(builder.Configuration);
builder.Services.AddTidholdSecurityHeaders(builder.Configuration);
builder.Services.AddTidholdSecurityLog(builder.Configuration);
builder.Services.AddTidholdRateLimiting(builder.Configuration);
builder.Services.AddTidholdHealthChecks(builder.Configuration);
builder.Services.AddTidholdOperations(builder.Configuration);
builder.Services.AddTidholdSettings(builder.Configuration);
builder.Services.AddTidholdChat(builder.Configuration);
builder.Services.AddTidholdDav(builder.Configuration);
builder.Services.AddTidholdSync(builder.Configuration);
builder.Services.AddTidholdCalendars(builder.Configuration);
builder.Services.AddTidholdActivity(builder.Configuration);
builder.Services.AddTidholdPush(builder.Configuration);
builder.Services.AddTidholdApi(builder.Configuration);
builder.Services.AddSingleton<EnabledModules>();
builder.Services.AddTidholdInterface(builder.Configuration);

var app = builder.Build();

// First, so that every later step sees the client address and scheme sent by the trusted proxy.
app.UseTidholdForwardedHeaders();

// Before routing, so that /api/v1/files/list is matched as /api/files/list (ADR 0041). Routing is placed here explicitly:
// left implicit, it would run first and match the path as the client wrote it.
app.UseTidholdApiVersionPaths();
app.UseRouting();
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = RequestExceptionPolicy.StatusCodeOf,
    SuppressDiagnosticsCallback = context => !RequestExceptionPolicy.IsServerFault(context.Exception),
});

// Right after the client address is known, and inside the exception handler so that a database failure while reading the
// list is logged and answered like any other error: a blocked network gets no further work from the server.
app.UseTidholdBlockList();

// Around every step that can refuse a request, and after the block list, whose refusals stay without a body.
app.UseTidholdProblemBodies();
app.UseTidholdSignedInArea();
app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseAuthentication();
app.UseTidholdDavSignIn();
app.UseTidholdApiTokens();

// After authentication, so that signed-in requests count against the account (ADR 0024).
app.UseTidholdRequestLimit();

// After the limits, so that plain HTTP requests still count, and before the interface files and the anti-forgery check,
// which would serve a page that cannot sign in, or fail on a cookie sent over HTTPS only.
app.UseTidholdPlainHttpGuard();
app.UseTidholdInterfaceFiles();
app.UseAntiforgeryHeaderCheck();
app.UseAuthorization();
app.UseOutputCache();
app.MapHealthEndpoints();
app.MapTidholdAccounts();
app.MapTidholdAdministration();
app.MapTidholdGroups();
app.MapTidholdFiles();
app.MapTidholdPublicLinks();
app.MapTidholdPreviews();
app.MapTidholdChat();
app.MapTidholdDav();
app.MapTidholdCalendars();
app.MapTidholdActivity();
app.MapTidholdPush();
app.MapTidholdApi();

// An unknown API route answers 404 in problem+json. Without it the interface fallback would answer 200 with index.html.
// Both fallbacks are public: every other endpoint requires a session unless it says otherwise.
app.MapFallback("/api/{**path}", () => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound)).AllowAnonymous().CookieOnly();
app.MapTidholdInterfaceFallback();

// Not RunAsync: it disposes the host when the start fails, and the test host then reads a disposed container instead of
// reporting the setting or folder that stopped the start. The process exits on that exception either way.
await app.StartAsync().ConfigureAwait(false);
await app.WaitForShutdownAsync().ConfigureAwait(false);
await app.DisposeAsync().ConfigureAwait(false);
return 0;
