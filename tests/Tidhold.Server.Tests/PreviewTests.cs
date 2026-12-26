using System.Net;
using System.Text;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Tests;

/// <summary>PDF previews of documents (ADR 0011).</summary>
public sealed class PreviewTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Preview_WhenTheFileIsAPdf_AnswersItInlineAsPdf()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", Encoding.ASCII.GetBytes("%PDF-1.4 report"));

        using var response = await PreviewAsync(ana, "report.pdf");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("application/pdf");
        (response.Content.Headers.ContentDisposition?.DispositionType).Should().Be("inline");
        response.Headers.GetValues("X-Content-Type-Options").Should().ContainSingle("nosniff");
    }

    [Fact]
    public async Task Preview_WhenTheFileIsAPdf_LeavesOutTheEmbedderPolicy()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", Encoding.ASCII.GetBytes("%PDF-1.4 report"));

        using var response = await PreviewAsync(ana, "report.pdf");

        response.Headers.Contains("Cross-Origin-Embedder-Policy").Should().BeFalse("the browser's own PDF viewer is not guaranteed to load under require-corp");
    }

    [Fact]
    public async Task Preview_WhenAPdfNameHidesAnotherContent_Answers415()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("page.pdf", Encoding.ASCII.GetBytes("<html><script>alert(1)</script></html>"));

        using var response = await PreviewAsync(ana, "page.pdf");

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task Preview_WhenLibreOfficeIsNotSet_Answers415ForAnOfficeDocument()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("letter.docx", [1, 2, 3]);

        using var response = await PreviewAsync(ana, "letter.docx");

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task Preview_WhenLibreOfficeConvertsTheDocument_AnswersThePdf()
    {
        using var factory = WithOffice(FakeOffice.Behaviour.Converts);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("letter.docx", [1, 2, 3]);

        using var response = await PreviewAsync(ana, "letter.docx");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Token)).Should().StartWith("%PDF-1.4 converted");
    }

    [Fact]
    public async Task Preview_WhenLibreOfficeRuns_ReadsACopyInItsOwnFolderWithoutTheServerEnvironment()
    {
        Environment.SetEnvironmentVariable(FakeOffice.Marker, "inherited");
        using var factory = WithOffice(FakeOffice.Behaviour.Reports);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("letter.docx", [1, 2, 3]);

        using var response = await PreviewAsync(ana, "letter.docx");

        var report = await response.Content.ReadAsStringAsync(Token);
        report.Should().Contain($"{Path.DirectorySeparatorChar}work{Path.DirectorySeparatorChar}").And.NotContain("letter.docx").And.NotContain("inherited");
    }

    [Fact]
    public async Task Preview_WhenTheConvertedPdfIsLargerThanTheLimit_Answers422()
    {
        using var factory = WithOffice(FakeOffice.Behaviour.Converts, ("Tidhold:Previews:OutputMaximumBytes", "10"));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("letter.docx", [1, 2, 3]);

        using var response = await PreviewAsync(ana, "letter.docx");

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableContent);
    }

    [Fact]
    public async Task Preview_WhenTheDiskIsNearlyFull_Answers422WithoutConverting()
    {
        var disk = new SettableFreeSpaceReader();
        using var factory = WithOffice(FakeOffice.Behaviour.Converts, services => services.Replace(ServiceDescriptor.Singleton<IFreeSpaceReader>(disk)));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("letter.docx", [1, 2, 3]);
        disk.AvailableBytes = 0;

        using var response = await PreviewAsync(ana, "letter.docx");

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableContent);
    }

    [Fact]
    public void Start_WhenTheLibreOfficePathIsRelative_StopsAndNamesTheSetting()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Previews:LibreOfficePath"] = "soffice" });

        var start = () => factory.CreateClient();

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().Which.Message.Should().Contain("Tidhold:Previews:LibreOfficePath");
    }

    [Theory]
    [InlineData(FakeOffice.Behaviour.WritesNothing)]
    [InlineData(FakeOffice.Behaviour.Hangs)]
    public async Task Preview_WhenTheConversionFails_Answers422(FakeOffice.Behaviour behaviour)
    {
        using var factory = WithOffice(behaviour);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("letter.docx", [1, 2, 3]);

        using var response = await PreviewAsync(ana, "letter.docx");

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableContent);
    }

    [Fact]
    public async Task Preview_WhenABrowserOpensAPreviewThatFailed_AnswersAPageThatSaysSo()
    {
        using var factory = WithOffice(FakeOffice.Behaviour.WritesNothing);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("letter.docx", [1, 2, 3]);

        using var response = await BrowserPreviewAsync(ana, "letter.docx");
        var page = await response.Content.ReadAsStringAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableContent);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("text/html");
        page.Should().Contain("The preview could not be made");
    }

    [Fact]
    public async Task Preview_WhenABrowserOpensAFileWithoutPreview_AnswersAPageThatSaysSo()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("letter.docx", [1, 2, 3]);

        using var response = await BrowserPreviewAsync(ana, "letter.docx");
        var page = await response.Content.ReadAsStringAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("text/html");
        page.Should().Contain("This file has no preview");
    }

    [Fact]
    public async Task Diagnostics_WhenAConversionFailed_ShowsTheReasonLibreOfficeGave()
    {
        using var factory = WithOffice(FakeOffice.Behaviour.WritesNothing);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("letter.docx", [1, 2, 3]);
        (await PreviewAsync(ana, "letter.docx")).Dispose();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/diagnostics", UriKind.Relative), Token);
        var failure = (await response.ReadJsonAsync(Token)).GetProperty("previews").GetProperty("lastFailure");

        failure.GetProperty("kind").GetString().Should().Be("document");
        failure.GetProperty("reason").GetString().Should().Contain(FakeOffice.Complaint);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Capabilities_WhenLibreOfficeIsSetOrNot_ListOfficeDocumentsOnlyWithIt(bool withOffice)
    {
        using var factory = withOffice ? WithOffice(FakeOffice.Behaviour.Converts) : new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var capabilities = await ana.GetJsonAsync("/api/previews/capabilities");

        var extensions = capabilities.GetProperty("previewExtensions").EnumerateArray().Select(item => item.GetString()).ToList();
        extensions.Should().Contain(".pdf");
        extensions.Contains(".docx").Should().Be(withOffice);
    }

    private static TidholdServerFactory WithOffice(FakeOffice.Behaviour behaviour, params (string Key, string Value)[] settings) =>
        WithOffice(behaviour, _ => { }, settings);

    private static TidholdServerFactory WithOffice(FakeOffice.Behaviour behaviour, Action<IServiceCollection> configureServices, params (string Key, string Value)[] settings)
    {
        // One folder per behaviour, rewritten by each test: the tests of this class run one after the other.
        var tools = Path.Combine(Path.GetTempPath(), "tidhold-office-tests", behaviour.ToString());
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Previews:LibreOfficePath"] = FakeOffice.Create(tools, behaviour),
            // Short only for the program that never ends: under the load of the whole suite, starting the others takes longer.
            ["Tidhold:Previews:ConversionTimeout"] = behaviour == FakeOffice.Behaviour.Hangs ? "00:00:03" : "00:01:00",
        };
        foreach (var (key, value) in settings)
        {
            values[key] = value;
        }

        return new TidholdServerFactory(values, configureServices);
    }

    private static Task<HttpResponseMessage> PreviewAsync(ShareTestSession session, string path) =>
        session.Api.Client.GetAsync(new Uri($"/api/files/preview?path={Uri.EscapeDataString(path)}", UriKind.Relative), Token);

    private static async Task<HttpResponseMessage> BrowserPreviewAsync(ShareTestSession session, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"/api/files/preview?path={Uri.EscapeDataString(path)}", UriKind.Relative));
        request.Headers.Accept.ParseAdd("text/html,application/xhtml+xml,*/*;q=0.8");
        return await session.Api.Client.SendAsync(request, Token);
    }

    private sealed class SettableFreeSpaceReader : IFreeSpaceReader
    {
        public long AvailableBytes { get; set; } = long.MaxValue / 2;

        public long? GetAvailableBytes(string directory) => AvailableBytes;
    }
}
