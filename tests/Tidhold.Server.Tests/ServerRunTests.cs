using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tidhold.Server.Hosting;
using Tidhold.Server.Settings;

namespace Tidhold.Server.Tests;

/// <summary>What the process answers to systemd, which starts it again on a failure only (<c>Restart=on-failure</c>).</summary>
public sealed class ServerRunTests
{
    [Fact]
    public async Task UntilStopped_WhenARestartIsAsked_ReturnsTheRestartCode()
    {
        var app = Build(services => { });

        var run = ServerRun.UntilStoppedAsync(app);
        app.Services.GetRequiredService<IServerRestart>().Request();

        (await run).Should().Be(new SettingsOptions().RestartExitCode).And.NotBe(0);
    }

    [Fact]
    public async Task UntilStopped_WhenAWorkerFails_ReturnsAFailure()
    {
        var app = Build(services => services.AddHostedService<FailingWorker>());

        (await ServerRun.UntilStoppedAsync(app)).Should().Be(1);
    }

    [Fact]
    public async Task UntilStopped_WhenTheServiceIsStopped_ReturnsZero()
    {
        var app = Build(services => { });

        var run = ServerRun.UntilStoppedAsync(app);
        app.Lifetime.StopApplication();

        (await run).Should().Be(0);
    }

    private static WebApplication Build(Action<IServiceCollection> add)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddOptions<SettingsOptions>();
        builder.Services.AddSingleton<IServerRestart, ServerRestart>();
        add(builder.Services);
        return builder.Build();
    }

    private sealed class FailingWorker(IHostApplicationLifetime lifetime) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Delay(Timeout.Infinite, lifetime.ApplicationStarted).ContinueWith(_ => { }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            throw new NotSupportedException("A failure nobody expected.");
        }
    }
}
