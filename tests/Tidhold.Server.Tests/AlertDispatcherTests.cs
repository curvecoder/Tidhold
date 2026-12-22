using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Localization;
using Tidhold.Server.Operations;

namespace Tidhold.Server.Tests;

public sealed class AlertDispatcherTests
{
    private static readonly Alert DiskAlert = new("health:free-space", "Disk nearly full", "120 MB left.");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RaiseAsync_WhenTwoChannelsAreSet_SendsTheAlertToBoth()
    {
        var (ntfy, email) = (new RecordingNotificationChannel("ntfy"), new RecordingNotificationChannel("email"));
        var dispatcher = Dispatcher(new FakeTimeProvider(), ntfy, email, new RecordingNotificationChannel("off", configured: false));

        await dispatcher.RaiseAsync(DiskAlert, Token);

        ntfy.Sent.Should().ContainSingle().Which.Should().Be(DiskAlert);
        email.Sent.Should().ContainSingle();
    }

    [Fact]
    public async Task Pending_WhileTheProblemLasts_ListsTheAlertSinceItsFirstRaise()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 22, 8, 0, 0, TimeSpan.Zero));
        var dispatcher = Dispatcher(clock, new RecordingNotificationChannel("ntfy"));

        await dispatcher.RaiseAsync(DiskAlert, Token);
        clock.Advance(TimeSpan.FromMinutes(10));
        await dispatcher.RaiseAsync(DiskAlert, Token);

        dispatcher.Pending().Should().ContainSingle().Which.Should().Be(
            new PendingAlert("health:free-space", "Disk nearly full", "warning", new DateTimeOffset(2026, 12, 22, 8, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public async Task Pending_AfterTheProblemEnded_IsEmpty()
    {
        var dispatcher = Dispatcher(new FakeTimeProvider(), new RecordingNotificationChannel("ntfy"));
        await dispatcher.RaiseAsync(DiskAlert, Token);

        dispatcher.Clear(DiskAlert.Key);

        dispatcher.Pending().Should().BeEmpty();
    }

    [Fact]
    public async Task RaiseAsync_WhenEveryChannelFailed_TriesAgainAtTheNextCheck()
    {
        var ntfy = new RecordingNotificationChannel("ntfy", fails: true);
        var dispatcher = Dispatcher(new FakeTimeProvider(), ntfy);

        await dispatcher.RaiseAsync(DiskAlert, Token);
        await dispatcher.RaiseAsync(DiskAlert, Token);

        ntfy.Attempts.Should().Be(2, "an alert nobody received is not muted for the repeat interval");
    }

    [Fact]
    public async Task RaiseAsync_WhenTheSameAlertComesBackBeforeTheRepeatInterval_SendsItOnce()
    {
        var clock = new FakeTimeProvider();
        var ntfy = new RecordingNotificationChannel("ntfy");
        var dispatcher = Dispatcher(clock, ntfy);

        await dispatcher.RaiseAsync(DiskAlert, Token);
        clock.Advance(TimeSpan.FromHours(5));
        await dispatcher.RaiseAsync(DiskAlert, Token);
        clock.Advance(TimeSpan.FromHours(2));
        await dispatcher.RaiseAsync(DiskAlert, Token);

        ntfy.Sent.Should().HaveCount(2);
    }

    [Fact]
    public async Task RaiseAsync_WhenAChannelFails_StillSendsToTheOthers()
    {
        var email = new RecordingNotificationChannel("email");
        var dispatcher = Dispatcher(new FakeTimeProvider(), new RecordingNotificationChannel("ntfy", fails: true), email);

        await dispatcher.RaiseAsync(DiskAlert, Token);

        email.Sent.Should().ContainSingle();
    }

    [Fact]
    public async Task SendTestAsync_WhenAChannelFails_ReportsEachChannel()
    {
        var dispatcher = Dispatcher(new FakeTimeProvider(), new RecordingNotificationChannel("ntfy", fails: true), new RecordingNotificationChannel("email"));

        var results = await dispatcher.SendTestAsync(Token);

        results.Should().BeEquivalentTo([new ChannelResult("ntfy", "Refused by the test channel."), new ChannelResult("email", null)]);
    }

    [Fact]
    public async Task SendTestAsync_WhenAChannelIsSet_SendsAnInformationAlert()
    {
        var ntfy = new RecordingNotificationChannel("ntfy");
        var dispatcher = Dispatcher(new FakeTimeProvider(), ntfy);

        await dispatcher.SendTestAsync(Token);

        ntfy.Sent.Should().ContainSingle().Which.Severity.Should().Be(AlertSeverity.Info);
    }

    [Fact]
    public async Task RaiseAsync_WhenAnAlertWasRaisedAndTheConditionEnded_SendsItAgainNextTime()
    {
        var clock = new FakeTimeProvider();
        var ntfy = new RecordingNotificationChannel("ntfy");
        var dispatcher = Dispatcher(clock, ntfy);

        await dispatcher.RaiseAsync(DiskAlert, Token);
        dispatcher.Clear(DiskAlert.Key);
        await dispatcher.RaiseAsync(DiskAlert, Token);

        ntfy.Sent.Should().HaveCount(2);
    }

    [Fact]
    public async Task SendTestAsync_WhenTheLanguageIsFrench_WritesTheMessageInFrench()
    {
        var ntfy = new RecordingNotificationChannel("ntfy");
        var dispatcher = new AlertDispatcher(
            [ntfy],
            Options.Create(new NotificationOptions { Language = "fr" }),
            ServerTexts.Load(Path.Combine(AppContext.BaseDirectory, ServerTexts.FolderName)),
            new FakeTimeProvider(),
            NullLogger<AlertDispatcher>.Instance);

        await dispatcher.SendTestAsync(Token);

        ntfy.Sent.Should().ContainSingle().Which.Title.Should().Be("Notification de test de Tidhold");
    }

    private static AlertDispatcher Dispatcher(TimeProvider clock, params INotificationChannel[] channels) =>
        new(channels, Options.Create(new NotificationOptions { RepeatInterval = TimeSpan.FromHours(6) }), ServerTexts.Load(Path.Combine(AppContext.BaseDirectory, ServerTexts.FolderName)), clock, NullLogger<AlertDispatcher>.Instance);
}
