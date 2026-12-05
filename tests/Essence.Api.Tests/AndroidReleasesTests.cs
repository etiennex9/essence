using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Essence.Api.Tests;

/// <summary>
/// <c>/app-updates/android</c>: the Android app's newest release, read from GitHub in the background and offered only once
/// it has been published for a while, so the apps ask this server rather than GitHub's 60 an hour.
/// </summary>
public sealed class AndroidReleasesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Without_a_repository_the_server_offers_no_update()
    {
        using var factory = Factory(new FakeGitHub(), new FakeTimeProvider(Now), repository: null);

        var response = await factory.CreateClient().GetAsync("/app-updates/android?repository=owner/essence", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task The_newest_release_published_long_enough_ago_is_offered_in_GitHub_s_names_with_its_APK_alone()
    {
        var github = new FakeGitHub(Release("android-2026.12.02", 485000, Now.AddDays(-3)), Release("android-2026.11.28", 480000, Now.AddDays(-7)));
        using var factory = Factory(github, new FakeTimeProvider(Now));
        await Watcher(factory).RefreshAsync(TestContext.Current.CancellationToken);

        var response = await factory.CreateClient().GetAsync("/app-updates/android?repository=Owner/Essence", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            """{"tag_name":"android-2026.12.02","html_url":"https://github.com/owner/essence/releases/tag/android-2026.12.02","published_at":"2026-12-02T18:00:00+00:00","assets":[{"name":"essence-485000.apk","browser_download_url":"https://github.com/owner/essence/releases/download/android-2026.12.02/essence-485000.apk","size":30000000,"digest":"sha256:485000"}]}""",
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("/repos/owner/essence/releases?per_page=10", github.Asked);
    }

    [Fact]
    public async Task A_release_just_published_is_held_back_until_its_time_whether_or_not_the_server_restarted()
    {
        var clock = new FakeTimeProvider(Now);
        var github = new FakeGitHub(Release("android-2026.12.05", 490000, Now.AddMinutes(-3)), Release("android-2026.12.02", 485000, Now.AddDays(-3)));
        using var factory = Factory(github, clock);
        var watcher = Watcher(factory);

        var due = await watcher.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Equal("android-2026.12.02", watcher.Offered?.TagName);
        Assert.Equal(Now.AddMinutes(7), due);

        clock.Advance(TimeSpan.FromMinutes(7));
        Assert.Null(await watcher.RefreshAsync(TestContext.Current.CancellationToken));
        Assert.Equal("android-2026.12.05", watcher.Offered?.TagName);
    }

    [Fact]
    public async Task Drafts_pre_releases_and_releases_without_an_APK_are_never_offered()
    {
        var github = new FakeGitHub(
            Release("android-2026.12.05.3", 490300, Now.AddDays(-1), draft: true),
            Release("android-2026.12.05.2", 490200, Now.AddDays(-1), prerelease: true),
            Release("v2026-12-05", null, Now.AddDays(-1)),
            Release("android-2026.12.05", 490000, Now.AddDays(-1)));
        using var factory = Factory(github, new FakeTimeProvider(Now));
        var watcher = Watcher(factory);

        await watcher.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Equal("android-2026.12.05", watcher.Offered?.TagName);
    }

    [Fact]
    public async Task What_was_offered_stays_when_GitHub_stops_answering()
    {
        var github = new FakeGitHub(Release("android-2026.12.02", 485000, Now.AddDays(-3)));
        using var factory = Factory(github, new FakeTimeProvider(Now));
        var watcher = Watcher(factory);
        await watcher.RefreshAsync(TestContext.Current.CancellationToken);

        github.Status = HttpStatusCode.Forbidden;
        await Assert.ThrowsAsync<HttpRequestException>(() => watcher.RefreshAsync(TestContext.Current.CancellationToken));

        Assert.Equal("android-2026.12.02", watcher.Offered?.TagName);
    }

    [Fact]
    public async Task Another_repository_s_app_and_a_server_GitHub_hasn_t_answered_yet_send_the_app_to_GitHub()
    {
        var github = new FakeGitHub { Status = HttpStatusCode.ServiceUnavailable };
        using var factory = Factory(github, new FakeTimeProvider(Now));
        var client = factory.CreateClient();

        var fork = await client.GetAsync("/app-updates/android?repository=someone/essence", TestContext.Current.CancellationToken);
        var notYet = await client.GetAsync("/app-updates/android?repository=owner/essence", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, fork.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, notYet.StatusCode);
    }

    [Theory]
    [InlineData("essence")]
    [InlineData("https://github.com/owner/essence")]
    [InlineData("owner/essence/releases")]
    public void A_repository_that_isn_t_owner_and_name_stops_the_API_at_its_start(string repository)
    {
        using var factory = Factory(new FakeGitHub(), new FakeTimeProvider(Now), repository);

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains("AndroidUpdates:Repository", error.Message);
    }

    private static AndroidReleaseWatcher Watcher(WebApplicationFactory<Program> factory) =>
        factory.Services.GetRequiredService<AndroidReleaseWatcher>();

    private static string Release(string tag, long? versionCode, DateTimeOffset publishedAt, bool draft = false, bool prerelease = false)
    {
        var download = $"https://github.com/owner/essence/releases/download/{tag}";
        var assets = versionCode is { } code
            ? $$"""
                [{"name":"essence-{{code}}.aab.txt","browser_download_url":"{{download}}/notes.txt","size":10,"digest":null},
                 {"name":"essence-{{code}}.apk","browser_download_url":"{{download}}/essence-{{code}}.apk","size":30000000,"digest":"sha256:{{code}}"}]
                """
            : "[]";
        return $$"""
            {"tag_name":"{{tag}}","html_url":"https://github.com/owner/essence/releases/tag/{{tag}}","draft":{{(draft ? "true" : "false")}},
             "prerelease":{{(prerelease ? "true" : "false")}},"published_at":"{{publishedAt:yyyy-MM-ddTHH:mm:ssZ}}","assets":{{assets}}}
            """;
    }

    private static WebApplicationFactory<Program> Factory(FakeGitHub github, TimeProvider clock, string? repository = "owner/essence") =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Essence", "Host=localhost;Database=unused");
            builder.UseSetting("AndroidUpdates:Repository", repository ?? "");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(clock);
                services.AddHttpClient(AndroidReleaseWatcher.ClientName).ConfigurePrimaryHttpMessageHandler(() => github);
                foreach (var service in (DataService[])[DataService.Routing, DataService.Geocoding])
                {
                    services.AddHttpClient(DataServiceMonitor.ClientName(service))
                        .ConfigurePrimaryHttpMessageHandler(() => new FakeGitHub { Status = HttpStatusCode.NotFound });
                }
            });
        });

    /// <summary>GitHub's releases list, newest first, as given.</summary>
    private sealed class FakeGitHub(params string[] releases) : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public string? Asked { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked = request.RequestUri?.PathAndQuery;
            return Task.FromResult(Status == HttpStatusCode.OK
                ? new HttpResponseMessage(Status) { Content = new StringContent($"[{string.Join(',', releases)}]", Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(Status));
        }
    }
}
