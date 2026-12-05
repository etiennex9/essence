using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Essence.UI.App;

namespace Essence.Mobile.Services;

/// <summary>The part of GitHub's <c>releases/latest</c> answer the check reads.</summary>
public sealed record GitHubRelease(
    [property: JsonPropertyName("tag_name")] string? TagName,
    [property: JsonPropertyName("html_url")] string? HtmlUrl,
    [property: JsonPropertyName("assets")] IReadOnlyList<GitHubAsset>? Assets);

/// <param name="Digest">GitHub's <c>sha256:&lt;hex&gt;</c> of the file.</param>
public sealed record GitHubAsset(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("browser_download_url")] string? DownloadUrl = null,
    [property: JsonPropertyName("size")] long? Size = null,
    [property: JsonPropertyName("digest")] string? Digest = null);

/// <summary>
/// The newest build found, kept so the offer survives a restart between checks. What an older build kept has no APK:
/// Settings links to the release's page until the next check.
/// </summary>
/// <param name="Url">The release's page.</param>
/// <param name="ApkUrl">Its <c>essence-{versionCode}.apk</c>, which <see cref="Updates.AppUpdater"/> downloads.</param>
/// <param name="ApkSha256">The APK's SHA-256 in lowercase hex, when GitHub gave one.</param>
public sealed record KnownRelease(
    long VersionCode, string Version, string Url, string? ApkUrl = null, long? ApkSize = null, string? ApkSha256 = null);

/// <summary>
/// Looks for a newer build of the app among the GitHub releases of the repository it was built from (docs/versions.md →
/// Android app releases): the latest release's APK is <c>essence-{versionCode}.apk</c>, a higher number than this build's
/// is newer, and its tag gives the version name shown (<see cref="AppRelease.VersionOfTag"/>). Checked at start, when the
/// app comes back, and from the background job every <see cref="Every"/>, open or not (<see cref="Updates.AppUpdates"/>),
/// unless the last answer is newer than <see cref="RecentEnough"/>: those ask the server first (<c>/app-updates/android</c>,
/// which reads GitHub for every phone, and offers a release some minutes after it's out), and GitHub when it can't say.
/// Each time Settings opens, unless it asked in the last <see cref="AskedInterval"/>: that asks GitHub first, so the
/// release shows there as soon as it's out. Found, it shows in Settings and on its button (IAppHost.NewerRelease), and
/// <see cref="Updates.AppUpdater"/> installs it.
/// </summary>
public sealed class AppUpdateCheck(BuildInfo build, ServerSettings servers, TimeProvider time)
{
    /// <summary>How often the background job looks.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromHours(1);

    /// <summary>An answer this recent stands at start, on coming back and for the job: an app opened often doesn't ask each time.</summary>
    public static readonly TimeSpan RecentEnough = TimeSpan.FromMinutes(10);

    /// <summary>Settings asks again as it opens: GitHub answers an address 60 times an hour without a token.</summary>
    public static readonly TimeSpan AskedInterval = TimeSpan.FromMinutes(1);

    private const string KnownKey = "essence.app-update";

    /// <summary>When the last answer came, from either.</summary>
    private const string CheckedKey = "essence.app-update-checked";

    /// <summary>When Settings last got one: an answer from the server just before doesn't stop it asking GitHub.</summary>
    private const string AskedKey = "essence.app-update-asked";

    private readonly long _running = long.TryParse(AppInfo.Current.BuildString, NumberStyles.Integer, CultureInfo.InvariantCulture, out var code) ? code : 0;
    private int _checking;

    public AppRelease? Newer { get; private set; }

    /// <summary>The release behind <see cref="Newer"/>, with its APK when it has one.</summary>
    public KnownRelease? Pending { get; private set; }

    /// <summary>This build's version code.</summary>
    public long Running => _running;

    /// <summary>Raised when <see cref="Newer"/> changes, on any thread.</summary>
    public event Action? Changed;

    /// <summary>Where the last check of this run is, as Settings shows it; null until one asks.</summary>
    public AppUpdateCheckState? State { get; private set; }

    /// <summary>
    /// Raised when <see cref="State"/> changes, on any thread. Apart from <see cref="Changed"/>, which also gives a failed
    /// install another try.
    /// </summary>
    public event Action? StateChanged;

    public bool Enabled => build.UpdateCheck && !string.IsNullOrEmpty(build.Repository) && _running > 1;

    /// <summary>
    /// Shows what an earlier check found, then asks again unless the last answer is newer than <see cref="RecentEnough"/>,
    /// or <see cref="AskedInterval"/> when <paramref name="asked"/> (Settings opened). False when it asked and neither the
    /// server nor GitHub answered (offline, say), which is worth another try soon. Never throws.
    /// </summary>
    public async Task<bool> CheckAsync(bool asked = false)
    {
        if (!Enabled)
        {
            return true;
        }

        // Even while another check runs: the background job goes by what it finds here (AppUpdater.Pending).
        if (Newer is null && ReadKnown() is { } known)
        {
            Offer(known);
        }

        if (Interlocked.Exchange(ref _checking, 1) == 1)
        {
            return true;
        }

        try
        {
            var now = time.GetUtcNow();
            if (long.TryParse(Preferences.Default.Get<string?>(asked ? AskedKey : CheckedKey, null), NumberStyles.Integer, CultureInfo.InvariantCulture, out var checkedAt)
                && now - DateTimeOffset.FromUnixTimeMilliseconds(checkedAt) < (asked ? AskedInterval : RecentEnough))
            {
                // Checked a moment ago (only answers are kept): what that found stands.
                if (asked)
                {
                    SetState(AppUpdateCheckState.Checked);
                }

                return true;
            }

            SetState(AppUpdateCheckState.Checking);
            GitHubRelease? release = null;
            foreach (var source in Sources(asked))
            {
                if ((release = await AskAsync(source)) is not null)
                {
                    break;
                }
            }

            if (release is null)
            {
                SetState(AppUpdateCheckState.Failed);
                return false;
            }

            var answered = now.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
            Preferences.Default.Set(CheckedKey, answered);
            if (asked)
            {
                Preferences.Default.Set(AskedKey, answered);
            }

            if (release is { HtmlUrl: { } url } && NewestApk(release) is { } apk)
            {
                var found = new KnownRelease(
                    apk.VersionCode, AppRelease.VersionOfTag(release.TagName), url, apk.Asset.DownloadUrl, apk.Asset.Size,
                    AppRelease.Sha256OfDigest(apk.Asset.Digest));
                // The server still holding back a release that Settings already got from GitHub: that one stays.
                if (!(ReadKnown() is { } kept && kept.VersionCode > found.VersionCode && kept.VersionCode > _running))
                {
                    Preferences.Default.Set(KnownKey, JsonSerializer.Serialize(found, MobileJsonContext.Default.KnownRelease));
                    Offer(found);
                }
            }

            SetState(AppUpdateCheckState.Checked);
            return true;
        }
        finally
        {
            Volatile.Write(ref _checking, 0);
        }
    }

    /// <summary>
    /// Where to ask, in turn until one answers: the server, then GitHub; Settings the other way round. The server's only once
    /// one is chosen, and asked for the app's own repository: another's (a fork's app) gets a 404. A test feed (README)
    /// stands in for GitHub.
    /// </summary>
    private IEnumerable<Uri> Sources(bool asked)
    {
        var github = new Uri(build.UpdateFeed ?? $"https://api.github.com/repos/{build.Repository}/releases/latest");
        var server = servers.Current is { } current
            ? new Uri(current.Api, $"app-updates/android?repository={Uri.EscapeDataString(build.Repository!)}")
            : null;
        if (asked)
        {
            yield return github;
        }

        if (server is not null)
        {
            yield return server;
        }

        if (!asked)
        {
            yield return github;
        }
    }

    /// <summary>GitHub's release, or the server's in GitHub's names; null when it didn't answer, or not with one.</summary>
    private async Task<GitHubRelease?> AskAsync(Uri url)
    {
        try
        {
            using var http = servers.CreateProbeClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await http.SendAsync(request);
            return response.IsSuccessStatusCode
                ? await JsonSerializer.DeserializeAsync(await response.Content.ReadAsStreamAsync(), MobileJsonContext.Default.GitHubRelease)
                : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Net.WebException or IOException or JsonException or TaskCanceledException)
        {
            // Offline, a server that's down, or GitHub out of its 60 an hour.
            return null;
        }
    }

    private void SetState(AppUpdateCheckState state)
    {
        if (State != state)
        {
            State = state;
            StateChanged?.Invoke();
        }
    }

    private void Offer(KnownRelease known)
    {
        if (known.VersionCode <= _running || !Uri.TryCreate(known.Url, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
        {
            return;
        }

        // An APK that isn't https isn't downloaded, but the release's page is still offered. A test feed (README) may be
        // http in a debug build, which may talk http anyway (MainApplication).
        var apk = Uri.TryCreate(known.ApkUrl, UriKind.Absolute, out var apkUrl) && (apkUrl.Scheme == Uri.UriSchemeHttps || AllowsHttp) ? known : known with { ApkUrl = null };
        var offer = new AppRelease(known.Version, url);
        if (offer == Newer && apk == Pending)
        {
            return;
        }

        Newer = offer;
        Pending = apk;
        Changed?.Invoke();
    }

#if DEBUG
    private const bool AllowsHttp = true;
#else
    private const bool AllowsHttp = false;
#endif

    private static (long VersionCode, GitHubAsset Asset)? NewestApk(GitHubRelease release) =>
        release.Assets?
            .Select(a => AppRelease.VersionCodeOfApk(a.Name) is { } code ? (code, a) : ((long, GitHubAsset)?)null)
            .Where(a => a is not null)
            .MaxBy(a => a!.Value.Item1);

    private static KnownRelease? ReadKnown()
    {
        try
        {
            return Preferences.Default.Get<string?>(KnownKey, null) is { Length: > 0 } json
                ? JsonSerializer.Deserialize(json, MobileJsonContext.Default.KnownRelease)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
