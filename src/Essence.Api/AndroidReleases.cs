using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Essence.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace Essence.Api;

/// <summary>The <c>AndroidUpdates</c> settings (<see cref="AndroidReleaseWatcher"/>).</summary>
public sealed class AndroidUpdatesOptions
{
    public const string SectionName = "AndroidUpdates";

    /// <summary>
    /// The GitHub repository (<c>owner/name</c>) whose releases carry the Android app: the one the image was built from
    /// (its Dockerfile's <c>ESSENCE_REPOSITORY</c>, which publish.yml passes). Empty: this server offers no updates, and the
    /// apps ask GitHub themselves.
    /// </summary>
    public string? Repository { get; set; }

    /// <summary>How long a release is on GitHub before this server offers it.</summary>
    public double HoldMinutes { get; set; } = 10;

    /// <summary>How often GitHub's releases are read.</summary>
    public double PollMinutes { get; set; } = 5;

    /// <summary>GitHub's API: another only for tests.</summary>
    public Uri GitHubApiUrl { get; set; } = new("https://api.github.com/");

    public TimeSpan Hold => TimeSpan.FromMinutes(HoldMinutes);

    public TimeSpan PollEvery => TimeSpan.FromMinutes(PollMinutes);
}

/// <summary>
/// The Android app's newest release, for the apps to ask this server rather than GitHub, which answers an address 60 times
/// an hour without a token, and many phones can share one. Reads the repository's releases every
/// <see cref="AndroidUpdatesOptions.PollEvery"/>, and offers the newest only once it has been published for
/// <see cref="AndroidUpdatesOptions.Hold"/>, whether or not this server restarted since: time for whoever published it to
/// install it first from Settings (which asks GitHub), so that Google Play Protect knows the APK before every phone is
/// offered it. Until then, the release before it. Kept in memory: a restart reads them again at once.
/// </summary>
public sealed partial class AndroidReleaseWatcher(
    IHttpClientFactory clients, TimeProvider time, IOptions<AndroidUpdatesOptions> options, ILogger<AndroidReleaseWatcher> logger)
    : BackgroundService
{
    public const string ClientName = "github-releases";

    /// <summary>Releases are listed newest first: the app's are the repository's only ones, a page is weeks of them.</summary>
    private const int PageSize = 10;

    /// <summary>The least wait before reading them again, when a release held comes due sooner.</summary>
    private static readonly TimeSpan MinWait = TimeSpan.FromSeconds(5);

    private AndroidRelease? _offered;
    private string? _toldHeld;

    /// <summary>The release offered; null until GitHub first answered with one published long enough ago.</summary>
    public AndroidRelease? Offered => Volatile.Read(ref _offered);

    /// <summary>
    /// Reads the releases and offers the newest published at least <see cref="AndroidUpdatesOptions.Hold"/> ago. Returns
    /// when a newer one held back comes due, if one is. Throws when GitHub doesn't answer, or not as expected: what was
    /// offered stays.
    /// </summary>
    public async Task<DateTimeOffset?> RefreshAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var http = clients.CreateClient(ClientName);
        var releases = await http.GetFromJsonAsync(
            $"repos/{settings.Repository}/releases?per_page={PageSize}", GitHubJsonContext.Default.ListGitHubRelease, cancellationToken) ?? [];
        var apps = releases
            .Where(r => r is { Draft: false, Prerelease: false, PublishedAt: not null, TagName: not null, HtmlUrl: not null })
            .Select(r => (Release: r, Apk: NewestApk(r)))
            .Where(r => r.Apk is not null)
            .OrderByDescending(r => r.Apk!.Value.Code)
            .ToList();
        if (apps.Count == 0)
        {
            return null;
        }

        var now = time.GetUtcNow();
        var newest = apps[0];
        var offered = apps.FirstOrDefault(r => r.Release.PublishedAt!.Value + settings.Hold <= now);
        if (offered.Release is { } release && offered.Apk is { } apk)
        {
            var next = new AndroidRelease(
                release.TagName!, release.HtmlUrl!, release.PublishedAt!.Value,
                [new AndroidReleaseAsset(apk.Asset.Name!, apk.Asset.BrowserDownloadUrl!, apk.Asset.Size ?? 0, apk.Asset.Digest)]);
            if (Interlocked.Exchange(ref _offered, next) is not { } before || before.TagName != next.TagName)
            {
                logger.LogInformation("Offering the Android app's {Tag} (build {Code}).", next.TagName, apk.Code);
            }
        }

        if (offered.Release == newest.Release)
        {
            return null;
        }

        var due = newest.Release.PublishedAt!.Value + settings.Hold;
        if (_toldHeld != newest.Release.TagName)
        {
            _toldHeld = newest.Release.TagName;
            logger.LogInformation("Holding the Android app's {Tag} until {Due:u}.", newest.Release.TagName, due);
        }

        return due;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var poll = options.Value.PollEvery;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var wait = poll;
                try
                {
                    if (await RefreshAsync(stoppingToken) is { } due && due - time.GetUtcNow() < poll)
                    {
                        wait = due - time.GetUtcNow() is var left && left > MinWait ? left : MinWait;
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException
                                               || (ex is TaskCanceledException && !stoppingToken.IsCancellationRequested))
                {
                    // GitHub down, or out of its 60 an hour on a shared address: what was offered stays.
                    logger.LogWarning("Couldn't read the Android app's releases on GitHub: {Error}", ex.Message);
                }

                await Task.Delay(wait, time, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>The release's APK with the highest version code, <c>essence-{version code}.apk</c>.</summary>
    private static (long Code, GitHubAsset Asset)? NewestApk(GitHubRelease release) =>
        release.Assets?
            .Where(a => a is { Name: not null, BrowserDownloadUrl: not null })
            .Select(a => Apk().Match(a.Name!) is { Success: true } match && long.TryParse(match.Groups[1].ValueSpan, out var code)
                ? (code, a)
                : ((long, GitHubAsset)?)null)
            .Where(a => a is not null)
            .MaxBy(a => a!.Value.Item1);

    [GeneratedRegex(@"^essence-([0-9]{1,18})\.apk$")]
    private static partial Regex Apk();
}

/// <summary>The part of GitHub's release the watcher reads.</summary>
internal sealed record GitHubRelease(
    [property: JsonPropertyName("tag_name")] string? TagName,
    [property: JsonPropertyName("html_url")] string? HtmlUrl,
    [property: JsonPropertyName("draft")] bool Draft,
    [property: JsonPropertyName("prerelease")] bool Prerelease,
    [property: JsonPropertyName("published_at")] DateTimeOffset? PublishedAt,
    [property: JsonPropertyName("assets")] IReadOnlyList<GitHubAsset>? Assets);

internal sealed record GitHubAsset(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("browser_download_url")] string? BrowserDownloadUrl,
    [property: JsonPropertyName("size")] long? Size,
    [property: JsonPropertyName("digest")] string? Digest);

[JsonSerializable(typeof(List<GitHubRelease>))]
internal sealed partial class GitHubJsonContext : JsonSerializerContext;

public static partial class AndroidReleaseEndpoints
{
    /// <summary>
    /// Reads <c>AndroidUpdates</c>, and with a repository, asks GitHub for its releases in the background. A repository that
    /// isn't <c>owner/name</c> stops the API at its start.
    /// </summary>
    public static IServiceCollection AddAndroidReleases(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetSection(AndroidUpdatesOptions.SectionName).Get<AndroidUpdatesOptions>() ?? new AndroidUpdatesOptions();
        settings.Repository = string.IsNullOrWhiteSpace(settings.Repository) ? null : settings.Repository.Trim();
        if (settings.Repository is { } repository && !RepositoryName().IsMatch(repository))
        {
            throw new InvalidOperationException(
                $"{AndroidUpdatesOptions.SectionName}:Repository must be a GitHub repository, owner/name (got \"{repository}\").");
        }

        if (settings.HoldMinutes < 0 || settings.PollMinutes < 1)
        {
            throw new InvalidOperationException(
                $"{AndroidUpdatesOptions.SectionName}:HoldMinutes can't be negative, nor PollMinutes under 1.");
        }

        services.AddSingleton(Options.Create(settings));
        if (settings.Repository is null)
        {
            return services;
        }

        services.AddHttpClient(AndroidReleaseWatcher.ClientName, client =>
        {
            client.BaseAddress = settings.GitHubApiUrl;
            client.Timeout = TimeSpan.FromSeconds(30);
            // GitHub refuses a request without one.
            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Essence-Api", null));
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        });
        services.AddSingleton<AndroidReleaseWatcher>();
        services.AddHostedService(provider => provider.GetRequiredService<AndroidReleaseWatcher>());
        return services;
    }

    public static IEndpointRouteBuilder MapAndroidReleaseEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/app-updates/android", Android)
            .WithTags("Client")
            .WithSummary("The Android app's release to update to")
            .WithDescription(
                "The newest release of the Android app on GitHub, in GitHub's own names (`tag_name`, `html_url`, `published_at`, "
                + "`assets` with its APK's `name`, `browser_download_url`, `size` and `digest`), once it has been published for "
                + "`AndroidUpdates:HoldMinutes` (10); until then, the one before. The app asks here rather than GitHub, which "
                + "answers an address 60 times an hour without a token. `repository` is the app's own (`owner/name`): 404 when it "
                + "isn't this server's `AndroidUpdates:Repository`, or the server has none, and 503 before GitHub first "
                + "answered. The app then asks GitHub.")
            .RequireRateLimiting(RateLimiting.PolicyName);
        return app;
    }

    private static Results<Ok<AndroidRelease>, ProblemHttpResult> Android(
        string? repository, IOptions<AndroidUpdatesOptions> options, IServiceProvider services)
    {
        var ours = options.Value.Repository;
        if (ours is null || (repository is not null && !string.Equals(repository.Trim(), ours, StringComparison.OrdinalIgnoreCase)))
        {
            return TypedResults.Problem(
                $"This server doesn't follow the releases of {repository ?? "the app"}: ask GitHub.",
                statusCode: StatusCodes.Status404NotFound,
                title: "Not this server's app");
        }

        return services.GetService<AndroidReleaseWatcher>()?.Offered is { } release
            ? TypedResults.Ok(release)
            : TypedResults.Problem(
                "GitHub hasn't answered yet since this server started: ask GitHub.",
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Not known yet");
    }

    [GeneratedRegex(@"^[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})/[A-Za-z0-9._-]{1,100}$")]
    private static partial Regex RepositoryName();
}
