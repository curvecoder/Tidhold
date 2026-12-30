using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MimeKit;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;
using Tidhold.Server.Operations;

namespace Tidhold.Server.Tests;

/// <summary>What happened in the user's files and shares, and the digests sent by e-mail or ntfy (ADR 0034).</summary>
public sealed partial class ActivityTests
{
    private const string NtfyServer = "https://ntfy.example.org";

    private const string BobTopic = "bob-3f9a1c7d2e8b4a60";

    private const string CidTopic = "cid-8e2b4a603f9a1c7d";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Grant_WhenAUserIsGivenANewRight_RecordsASharedEntryForThatUserOnly()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Projects");
        await ana.CreateFolderAsync("Projects/Plans");
        var share = await ana.ShareAsync("Projects/Plans");

        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();

        var feed = await bob.GetJsonAsync("/api/activity");
        var entry = feed.GetProperty("entries").EnumerateArray().Should().ContainSingle().Which;
        entry.GetProperty("kind").GetString().Should().Be("shared");
        entry.GetProperty("actor").GetString().Should().Be("ana");
        entry.GetProperty("target").GetString().Should().Be("Plans");
        entry.GetProperty("read").GetBoolean().Should().BeFalse();
        feed.GetProperty("unread").GetInt32().Should().Be(1);
        (await ana.GetJsonAsync("/api/activity")).GetProperty("entries").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Grant_WhenTheRightOfAnExistingGrantChanges_RecordsNothingMore()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();

        (await ana.GrantAsync(share, "user", bob.UserId, "write")).Dispose();

        (await bob.GetJsonAsync("/api/activity")).GetProperty("entries").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Grant_WhenAGroupIsGiven_RecordsAnEntryForEachMemberButTheActor()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var cid = await ShareTestSession.SignInAsync(factory, "cid");
        var family = await factory.CreateGroupAsync("Family", ana.UserId, bob.UserId, cid.UserId);
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");

        (await ana.GrantAsync(share, "group", family, "read")).Dispose();

        (await bob.GetJsonAsync("/api/activity")).GetProperty("unread").GetInt32().Should().Be(1);
        (await cid.GetJsonAsync("/api/activity")).GetProperty("unread").GetInt32().Should().Be(1);
        (await ana.GetJsonAsync("/api/activity")).GetProperty("unread").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task Upload_WhenAGranteeAddsFilesTwiceWithinTheWindow_GroupsThemInOneEntryForTheOwner()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "write")).Dispose();

        (await bob.UploadAsync("one.jpg", share)).Dispose();
        (await bob.UploadAsync("two.jpg", share)).Dispose();

        var entry = (await ana.GetJsonAsync("/api/activity")).GetProperty("entries").EnumerateArray().Should().ContainSingle().Which;
        entry.GetProperty("kind").GetString().Should().Be("files-added");
        entry.GetProperty("actor").GetString().Should().Be("bob");
        entry.GetProperty("target").GetString().Should().Be("Holidays");
        entry.GetProperty("count").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task Upload_WhenTheOwnerAddsFilesToTheirShare_RecordsNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");

        (await ana.UploadAsync("one.jpg", share)).Dispose();

        (await ana.GetJsonAsync("/api/activity")).GetProperty("entries").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Drop_WhenAVisitorSendsFiles_RecordsADropReceivedEntryForTheOwner()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        using var created = await ana.CreateLinkAsync(new { path = "Party", expiresAt = DateTimeOffset.UtcNow.AddDays(3), drop = true });
        var token = (await created.ReadJsonAsync(Token)).GetProperty("token").GetString();
        using var visitor = PublicLinkTestClient.Visitor(factory);
        using var form = new MultipartFormDataContent();
        foreach (var name in new[] { "one.jpg", "two.jpg" })
        {
            var part = new ByteArrayContent([1, 2]);
            part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(part, "files", name);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/s/{token}/drop", UriKind.Relative)) { Content = form };
        request.Headers.Add("Sec-Fetch-Site", "same-origin");
        (await visitor.SendAsync(request, Token)).StatusCode.Should().Be(HttpStatusCode.OK);

        var entry = (await ana.GetJsonAsync("/api/activity")).GetProperty("entries").EnumerateArray().Should().ContainSingle().Which;
        entry.GetProperty("kind").GetString().Should().Be("drop-received");
        entry.GetProperty("actor").ValueKind.Should().Be(JsonValueKind.Null);
        entry.GetProperty("target").GetString().Should().Be("Party");
        entry.GetProperty("count").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task MarkRead_WhenCalled_ClearsTheUnreadCountOfTheCallerOnly()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var cid = await ShareTestSession.SignInAsync(factory, "cid");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();
        (await ana.GrantAsync(share, "user", cid.UserId, "read")).Dispose();

        using var response = await bob.Api.PostAsync("/api/activity/read", body: null, Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var feed = await bob.GetJsonAsync("/api/activity");
        feed.GetProperty("unread").GetInt32().Should().Be(0);
        feed.GetProperty("entries")[0].GetProperty("read").GetBoolean().Should().BeTrue();
        (await cid.GetJsonAsync("/api/activity")).GetProperty("unread").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task List_WhenSignedOut_Answers401()
    {
        using var factory = new TidholdServerFactory();
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.Client.GetAsync(new Uri("/api/activity", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("not an address")]
    [InlineData("Bob <bob@example.org>")]
    public async Task SetDelivery_WhenTheEmailIsNotValid_Answers400(string email)
    {
        using var factory = new TidholdServerFactory();
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");

        using var response = await SetDeliveryAsync(bob, email, ntfyTopic: null);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadJsonAsync(Token)).GetProperty("errors").TryGetProperty("email", out _).Should().BeTrue();
    }

    [Theory]
    [InlineData("alerts/other")]
    [InlineData("../admin")]
    [InlineData("tidhold.bob")]
    public async Task SetDelivery_WhenTheTopicHasASlashOrADot_Answers400(string topic)
    {
        using var factory = new TidholdServerFactory();
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");

        using var response = await SetDeliveryAsync(bob, email: null, topic);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadJsonAsync(Token)).GetProperty("errors").TryGetProperty("ntfyTopic", out _).Should().BeTrue();
    }

    [Fact]
    public async Task SetDelivery_WhenValuesAreValid_KeepsThemAndEmptyValuesStopTheDelivery()
    {
        using var factory = DeliveryFactory(new RecordingHandler(HttpStatusCode.OK), new RecordingMail());
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");

        (await SetDeliveryAsync(bob, "bob@example.org", BobTopic)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var chosen = await bob.GetJsonAsync("/api/activity/delivery");
        (await SetDeliveryAsync(bob, string.Empty, string.Empty)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var stopped = await bob.GetJsonAsync("/api/activity/delivery");

        chosen.GetProperty("email").ValueKind.Should().Be(JsonValueKind.Null);
        chosen.GetProperty("pendingEmail").GetString().Should().Be("bob@example.org");
        chosen.GetProperty("ntfyTopic").GetString().Should().Be(BobTopic);
        chosen.GetProperty("ntfyAvailable").GetBoolean().Should().BeTrue();
        chosen.GetProperty("emailAvailable").GetBoolean().Should().BeTrue();
        chosen.GetProperty("ntfyTopicMinimumLength").GetInt32().Should().Be(20);
        stopped.GetProperty("email").ValueKind.Should().Be(JsonValueKind.Null);
        stopped.GetProperty("pendingEmail").ValueKind.Should().Be(JsonValueKind.Null);
        stopped.GetProperty("ntfyTopic").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task SetDelivery_WhenTheTopicIsShorterThanTheMinimum_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");

        using var response = await SetDeliveryAsync(bob, email: null, "abcde");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadJsonAsync(Token)).GetProperty("errors").TryGetProperty("ntfyTopic", out _).Should().BeTrue();
    }

    [Fact]
    public async Task SetDelivery_WhenAnAddressIsSaved_MailsACodeToItAndKeepsItPending()
    {
        var mail = new RecordingMail();
        using var factory = DeliveryFactory(new RecordingHandler(HttpStatusCode.OK), mail);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");

        (await SetDeliveryAsync(bob, "bob@example.org", ntfyTopic: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        mail.To("bob@example.org").Should().ContainSingle().Which.Body.Should().MatchRegex(@"\b[0-9]{6}\b");
        var delivery = await bob.GetJsonAsync("/api/activity/delivery");
        delivery.GetProperty("email").ValueKind.Should().Be(JsonValueKind.Null);
        delivery.GetProperty("pendingEmail").GetString().Should().Be("bob@example.org");
    }

    [Fact]
    public async Task DeliverDigests_WhenTheAddressIsNotConfirmed_SendsNoDigest()
    {
        var mail = new RecordingMail();
        using var factory = DeliveryFactory(new RecordingHandler(HttpStatusCode.OK), mail);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await SetDeliveryAsync(bob, "bob@example.org", ntfyTopic: null)).Dispose();
        await ana.CreateFolderAsync("Holidays");
        (await ana.GrantAsync(await ana.ShareAsync("Holidays"), "user", bob.UserId, "read")).Dispose();

        await RunAsync<ActivityDigestSender>(factory, sender => sender.DeliverAsync(Token));

        mail.To("bob@example.org").Should().ContainSingle("only the confirmation code is sent to an address not confirmed yet");
    }

    [Fact]
    public async Task ConfirmEmail_WhenTheCodeIsWrong_Answers400AndKeepsTheAddressPending()
    {
        var mail = new RecordingMail();
        using var factory = DeliveryFactory(new RecordingHandler(HttpStatusCode.OK), mail);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await SetDeliveryAsync(bob, "bob@example.org", ntfyTopic: null)).Dispose();
        var wrong = WrongCodeFor(CodeOf(mail.To("bob@example.org")[0]));

        using var response = await ConfirmAsync(bob, wrong);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await bob.GetJsonAsync("/api/activity/delivery")).GetProperty("email").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task ConfirmEmail_WhenTheCodeIsRight_ConfirmsTheAddressAndDigestsGoToIt()
    {
        var mail = new RecordingMail();
        using var factory = DeliveryFactory(new RecordingHandler(HttpStatusCode.OK), mail);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await SetDeliveryAsync(bob, "bob@example.org", ntfyTopic: null)).Dispose();

        (await ConfirmAsync(bob, CodeOf(mail.To("bob@example.org")[0]))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ana.CreateFolderAsync("Holidays");
        (await ana.GrantAsync(await ana.ShareAsync("Holidays"), "user", bob.UserId, "read")).Dispose();
        await RunAsync<ActivityDigestSender>(factory, sender => sender.DeliverAsync(Token));

        var delivery = await bob.GetJsonAsync("/api/activity/delivery");
        delivery.GetProperty("email").GetString().Should().Be("bob@example.org");
        delivery.GetProperty("pendingEmail").ValueKind.Should().Be(JsonValueKind.Null);
        mail.To("bob@example.org").Should().HaveCount(2).And.Contain(sent => sent.Body.Contains("ana shared Holidays with you.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ConfirmEmail_WhenManyWrongCodesArriveTogether_CountsEachOfThem()
    {
        var mail = new RecordingMail();
        using var factory = DeliveryFactory(new RecordingHandler(HttpStatusCode.OK), mail, ("Tidhold:Activity:EmailConfirmationMaximumAttempts", "5"));
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await SetDeliveryAsync(bob, "bob@example.org", ntfyTopic: null)).Dispose();
        var code = CodeOf(mail.To("bob@example.org")[0]);
        var wrong = WrongCodeFor(code);

        await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ => (await ConfirmAsync(bob, wrong)).Dispose()));
        using var response = await ConfirmAsync(bob, code);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ConfirmEmail_WhenTooManyWrongCodesWereTried_RefusesEvenTheRightOne()
    {
        var mail = new RecordingMail();
        using var factory = DeliveryFactory(new RecordingHandler(HttpStatusCode.OK), mail, ("Tidhold:Activity:EmailConfirmationMaximumAttempts", "2"));
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await SetDeliveryAsync(bob, "bob@example.org", ntfyTopic: null)).Dispose();
        var code = CodeOf(mail.To("bob@example.org")[0]);
        var wrong = WrongCodeFor(code);
        (await ConfirmAsync(bob, wrong)).Dispose();
        (await ConfirmAsync(bob, wrong)).Dispose();

        using var response = await ConfirmAsync(bob, code);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await bob.GetJsonAsync("/api/activity/delivery")).GetProperty("email").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task SetDelivery_WhenTheDailyConfirmationMailsAreUsedUp_Answers429WithoutMailing()
    {
        var mail = new RecordingMail();
        using var factory = DeliveryFactory(new RecordingHandler(HttpStatusCode.OK), mail, ("Tidhold:Activity:ConfirmationEmailsPerDay", "2"));
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await SetDeliveryAsync(bob, "bob1@example.org", ntfyTopic: null)).Dispose();
        (await SetDeliveryAsync(bob, "bob2@example.org", ntfyTopic: null)).Dispose();

        using var response = await SetDeliveryAsync(bob, "bob3@example.org", ntfyTopic: null);

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        mail.Sent.Where(sent => sent.To.StartsWith("bob", StringComparison.Ordinal)).Should().HaveCount(2);
    }

    [Fact]
    public async Task SetDelivery_WhenManyAreAskedAtOnce_MailsNoMoreThanTheDailyLimit()
    {
        var mail = new RecordingMail();
        using var factory = DeliveryFactory(new RecordingHandler(HttpStatusCode.OK), mail, ("Tidhold:Activity:ConfirmationEmailsPerDay", "2"));
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await SetDeliveryAsync(bob, "bob0@example.org", ntfyTopic: null)).Dispose();

        var answers = await Task.WhenAll(Enumerable.Range(1, 12).Select(index => SetDeliveryAsync(bob, $"bob{index}@example.org", ntfyTopic: null)));
        foreach (var answer in answers)
        {
            answer.Dispose();
        }

        mail.Sent.Where(sent => sent.To.StartsWith("bob", StringComparison.Ordinal)).Should().HaveCountLessThanOrEqualTo(2);
    }

    [Fact]
    public async Task DeliverDigests_WhenAChannelAlwaysFails_TriesItAtMostTheMaximumAttempts()
    {
        var ntfy = new RecordingHandler(HttpStatusCode.InternalServerError);
        using var factory = DeliveryFactory(ntfy, new RecordingMail(), ("Tidhold:Activity:MaximumDeliveryAttempts", "3"));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await SetDeliveryAsync(bob, email: null, BobTopic)).Dispose();
        await ana.CreateFolderAsync("Holidays");
        (await ana.GrantAsync(await ana.ShareAsync("Holidays"), "user", bob.UserId, "read")).Dispose();

        for (var round = 0; round < 5; round++)
        {
            await RunAsync<ActivityDigestSender>(factory, sender => sender.DeliverAsync(Token));
        }

        ntfy.Requests.Should().HaveCount(3);
        (await UndeliveredAsync(factory, bob.UserId)).Should().Be(0);
    }

    [Fact]
    public async Task DeliverDigests_WhenOneUserChannelFails_StillSendsTheOthersInTheSameRound()
    {
        var ntfy = new RecordingHandler(HttpStatusCode.OK, failingTopic: BobTopic);
        using var factory = DeliveryFactory(ntfy, new RecordingMail());
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var cid = await ShareTestSession.SignInAsync(factory, "cid");
        (await SetDeliveryAsync(bob, email: null, BobTopic)).Dispose();
        (await SetDeliveryAsync(cid, email: null, CidTopic)).Dispose();
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();
        (await ana.GrantAsync(share, "user", cid.UserId, "read")).Dispose();

        await RunAsync<ActivityDigestSender>(factory, sender => sender.DeliverAsync(Token));

        (await UndeliveredAsync(factory, bob.UserId)).Should().Be(1);
        (await UndeliveredAsync(factory, cid.UserId)).Should().Be(0);
    }

    [Fact]
    public async Task DeliverDigests_WhenTheDailyDigestsAreUsedUp_KeepsTheEntriesForLater()
    {
        var ntfy = new RecordingHandler(HttpStatusCode.OK);
        using var factory = DeliveryFactory(ntfy, new RecordingMail(), ("Tidhold:Activity:DigestsPerDay", "1"));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await SetDeliveryAsync(bob, email: null, BobTopic)).Dispose();
        await ana.CreateFolderAsync("Holidays");
        await ana.CreateFolderAsync("Work");
        (await ana.GrantAsync(await ana.ShareAsync("Holidays"), "user", bob.UserId, "read")).Dispose();
        await RunAsync<ActivityDigestSender>(factory, sender => sender.DeliverAsync(Token));
        (await ana.GrantAsync(await ana.ShareAsync("Work"), "user", bob.UserId, "read")).Dispose();

        await RunAsync<ActivityDigestSender>(factory, sender => sender.DeliverAsync(Token));

        ntfy.Requests.Should().ContainSingle();
        (await UndeliveredAsync(factory, bob.UserId)).Should().Be(1);
    }

    [Fact]
    public async Task Grant_WhenTheSameFolderIsSharedAgainAfterItEnded_TellsTheEndAndTheNewShare()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        var share = await ana.ShareAsync("Holidays");
        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();
        (await ana.Api.DeleteAsync($"/api/shares/{share}/grants/user/{bob.UserId}", Token)).Dispose();

        (await ana.GrantAsync(share, "user", bob.UserId, "read")).Dispose();

        (await bob.GetJsonAsync("/api/activity")).GetProperty("entries").EnumerateArray().Select(entry => entry.GetProperty("kind").GetString())
            .Should().Equal("shared", "share-ended", "shared");
    }

    [Fact]
    public async Task RecordDropAsync_WhenItsDeadlineHasPassed_ReturnsWithoutThrowing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var deadline = new CancellationTokenSource();
        await deadline.CancelAsync();

        var record = () => RunAsync<ActivityRecorder>(factory, recorder => recorder.RecordDropAsync(ana.UserId, "Inbox", 1, deadline.Token));

        await record.Should().NotThrowAsync();
    }

    [Fact]
    public async Task NtfyClient_WhenAServerAnswersWithARedirect_DoesNotFollowIt()
    {
        using var factory = new TidholdServerFactory();
        var handlers = factory.Services.GetRequiredService<IHttpMessageHandlerFactory>();

        var handler = handlers.CreateHandler(ActivityNtfySender.HttpClientName);

        var primary = handler;
        while (primary is DelegatingHandler { InnerHandler: { } inner })
        {
            primary = inner;
        }

        primary.Should().BeOfType<SocketsHttpHandler>().Which.AllowAutoRedirect.Should().BeFalse();
    }

    [Fact]
    public async Task ScanExpiringLinks_WhenALinkExpiresWithinTheNotice_RecordsItOnce()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Party");
        await ana.LinkAsync("Party", expiresAt: DateTimeOffset.UtcNow.AddHours(12));
        await ana.CreateFolderAsync("Later");
        await ana.LinkAsync("Later", expiresAt: DateTimeOffset.UtcNow.AddDays(5));

        await RunAsync<ActivityScanner>(factory, scanner => scanner.ScanAsync(Token));
        await RunAsync<ActivityScanner>(factory, scanner => scanner.ScanAsync(Token));

        var entry = (await ana.GetJsonAsync("/api/activity")).GetProperty("entries").EnumerateArray().Should().ContainSingle().Which;
        entry.GetProperty("kind").GetString().Should().Be("link-expiring");
        entry.GetProperty("target").GetString().Should().Be("Party");
    }

    [Fact]
    public async Task ScanExpiringLinks_WhenEntriesArePastTheRetention_DeletesThem()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await AddEntryAsync(factory, ana.UserId, DateTimeOffset.UtcNow.AddDays(-91), "Old");
        await AddEntryAsync(factory, ana.UserId, DateTimeOffset.UtcNow.AddDays(-89), "Recent");

        await RunAsync<ActivityScanner>(factory, scanner => scanner.ScanAsync(Token));

        var entry = (await ana.GetJsonAsync("/api/activity")).GetProperty("entries").EnumerateArray().Should().ContainSingle().Which;
        entry.GetProperty("target").GetString().Should().Be("Recent");
    }

    [Fact]
    public async Task DeliverDigests_WhenAUserChoseANtfyTopic_PostsOneDigestToTheServerTopicAndMarksTheEntriesDelivered()
    {
        var ntfy = new RecordingHandler(HttpStatusCode.OK);
        using var factory = NtfyFactory(ntfy);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await SetDeliveryAsync(bob, email: null, BobTopic)).Dispose();
        await ana.CreateFolderAsync("Holidays");
        await ana.CreateFolderAsync("Work");
        (await ana.GrantAsync(await ana.ShareAsync("Holidays"), "user", bob.UserId, "read")).Dispose();
        (await ana.GrantAsync(await ana.ShareAsync("Work"), "user", bob.UserId, "read")).Dispose();

        await RunAsync<ActivityDigestSender>(factory, sender => sender.DeliverAsync(Token));

        var request = ntfy.Requests.Should().ContainSingle().Which;
        request.Uri.Should().Be(new Uri($"{NtfyServer}/{BobTopic}"));
        request.Body.Should().Contain("ana shared Holidays with you.").And.Contain("ana shared Work with you.");
        (await UndeliveredAsync(factory, bob.UserId)).Should().Be(0);
    }

    [Fact]
    public async Task DeliverDigests_WhenTheAccountIsInFrench_WritesTheDigestInFrench()
    {
        var ntfy = new RecordingHandler(HttpStatusCode.OK);
        using var factory = NtfyFactory(ntfy);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await SetDeliveryAsync(bob, email: null, BobTopic)).Dispose();
        (await bob.Api.SendContentAsync(HttpMethod.Put, "/api/account/language", JsonContent.Create(new { language = "fr" }), Token)).Dispose();
        await ana.CreateFolderAsync("Holidays");
        (await ana.GrantAsync(await ana.ShareAsync("Holidays"), "user", bob.UserId, "read")).Dispose();

        await RunAsync<ActivityDigestSender>(factory, sender => sender.DeliverAsync(Token));

        ntfy.Requests.Should().ContainSingle().Which.Body.Should().Contain("ana a partagé Holidays avec vous.");
    }

    [Fact]
    public async Task DeliverDigests_WhenNtfyRefusesTheDigest_LeavesTheEntriesUndelivered()
    {
        var ntfy = new RecordingHandler(HttpStatusCode.InternalServerError);
        using var factory = NtfyFactory(ntfy);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await SetDeliveryAsync(bob, email: null, BobTopic)).Dispose();
        await ana.CreateFolderAsync("Holidays");
        (await ana.GrantAsync(await ana.ShareAsync("Holidays"), "user", bob.UserId, "read")).Dispose();

        await RunAsync<ActivityDigestSender>(factory, sender => sender.DeliverAsync(Token));

        ntfy.Requests.Should().ContainSingle();
        (await UndeliveredAsync(factory, bob.UserId)).Should().Be(1);
    }

    [Fact]
    public async Task DeliverDigests_WhenTheUserChoseNoChannel_MarksTheEntriesDeliveredWithoutSending()
    {
        var ntfy = new RecordingHandler(HttpStatusCode.OK);
        using var factory = NtfyFactory(ntfy);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        await ana.CreateFolderAsync("Holidays");
        (await ana.GrantAsync(await ana.ShareAsync("Holidays"), "user", bob.UserId, "read")).Dispose();

        await RunAsync<ActivityDigestSender>(factory, sender => sender.DeliverAsync(Token));

        ntfy.Requests.Should().BeEmpty();
        (await UndeliveredAsync(factory, bob.UserId)).Should().Be(0);
    }

    private static TidholdServerFactory NtfyFactory(RecordingHandler ntfy) => DeliveryFactory(ntfy, new RecordingMail());

    /// <summary>A server that can send to ntfy and by e-mail, with both channels recorded instead of sent.</summary>
    private static TidholdServerFactory DeliveryFactory(RecordingHandler ntfy, RecordingMail mail, params (string Key, string Value)[] settings)
    {
        var all = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Activity:NtfyServer"] = NtfyServer,
            ["Tidhold:Notifications:Email:Host"] = "smtp.example.org",
            ["Tidhold:Notifications:Email:From"] = "tidhold@example.org",
            ["Tidhold:Notifications:Email:To:0"] = "admin@example.org",
        };
        foreach (var (key, value) in settings)
        {
            all[key] = value;
        }

        return new TidholdServerFactory(all, services =>
        {
            services.AddHttpClient(ActivityNtfySender.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => ntfy);
            services.RemoveAll<IMailSubmitter>();
            services.AddSingleton<IMailSubmitter>(mail);
        });
    }

    private static Task<HttpResponseMessage> ConfirmAsync(ShareTestSession session, string code) =>
        session.Api.SendContentAsync(HttpMethod.Post, "/api/activity/delivery/confirm", JsonContent.Create(new { code }), Token);

    private static string CodeOf(SentMail mail) => CodeRegex().Match(mail.Body).Value;

    private static string WrongCodeFor(string code) => string.Equals(code, "000000", StringComparison.Ordinal) ? "000001" : "000000";

    [GeneratedRegex(@"\b[0-9]{6}\b", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CodeRegex();

    private static Task<HttpResponseMessage> SetDeliveryAsync(ShareTestSession session, string? email, string? ntfyTopic) =>
        session.Api.SendContentAsync(HttpMethod.Put, "/api/activity/delivery", JsonContent.Create(new { email, ntfyTopic }), Token);

    private static async Task RunAsync<TService>(TidholdServerFactory factory, Func<TService, Task> run)
        where TService : notnull
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await run(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private static async Task AddEntryAsync(TidholdServerFactory factory, Guid recipientId, DateTimeOffset createdAt, string target)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        database.ActivityEntries.Add(new ActivityEntry { RecipientId = recipientId, Kind = ActivityKind.LinkExpiring, Target = target, Count = 1, CreatedAt = createdAt });
        await database.SaveChangesAsync(Token);
    }

    private static async Task<int> UndeliveredAsync(TidholdServerFactory factory, Guid recipientId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        return await database.ActivityEntries.CountAsync(entry => entry.RecipientId == recipientId && entry.DeliveredAt == null, Token);
    }

    private sealed record SentRequest(Uri? Uri, string Body);

    /// <summary>Answers every request with <paramref name="answer"/>, or 500 for the topic <paramref name="failingTopic"/>.</summary>
    private sealed class RecordingHandler(HttpStatusCode answer, string? failingTopic = null) : HttpMessageHandler
    {
        private readonly List<SentRequest> _requests = [];
        private readonly Lock _gate = new();

        public IReadOnlyList<SentRequest> Requests
        {
            get
            {
                lock (_gate)
                {
                    return [.. _requests];
                }
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            lock (_gate)
            {
                _requests.Add(new SentRequest(request.RequestUri, body));
            }

            var fails = failingTopic is not null && request.RequestUri?.AbsolutePath.EndsWith(failingTopic, StringComparison.Ordinal) == true;
            return new HttpResponseMessage(fails ? HttpStatusCode.InternalServerError : answer);
        }
    }

    private sealed record SentMail(string To, string Subject, string Body);

    /// <summary>Keeps the messages the server would hand to its mail server.</summary>
    private sealed class RecordingMail : IMailSubmitter
    {
        private readonly List<SentMail> _sent = [];
        private readonly Lock _gate = new();

        public bool IsConfigured => true;

        public MailboxAddress Sender { get; } = MailboxAddress.Parse("tidhold@example.org");

        public IReadOnlyList<SentMail> Sent
        {
            get
            {
                lock (_gate)
                {
                    return [.. _sent];
                }
            }
        }

        public IReadOnlyList<SentMail> To(string address) => [.. Sent.Where(mail => string.Equals(mail.To, address, StringComparison.Ordinal))];

        public Task SendAsync(MimeMessage message, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                _sent.AddRange(message.To.Mailboxes.Select(to => new SentMail(to.Address, message.Subject ?? string.Empty, message.TextBody ?? string.Empty)));
            }

            return Task.CompletedTask;
        }
    }
}
