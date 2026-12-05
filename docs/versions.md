# Versions

[Essence](../README.md) › [Documentation](README.md)

The app's version is a date: the day the newest change it was built from landed on `main`, counted in Québec time
(America/Toronto), e.g. `2026-10-19`. Everything that lands on one day is one version. The gear in the map's
bottom-left corner opens Settings, whose *About* tab shows the version and, under *What's new*, each version's changes,
newest first; older months load as the list scrolls. The Android app shows its own version name there instead, which numbers a day's second release and
the next ones ([Android app releases](#android-app-releases)).

**Adding an entry.** A change that users would notice adds a file to [changelog/](../changelog/), named freely, with an
English and a French sentence:

```json
{
  "en": "On phones, drag a station’s panel up to see more of it, or down to close it.",
  "fr": "Sur téléphone, faites glisser le panneau d’une station vers le haut pour l’agrandir, ou vers le bas pour le fermer."
}
```

No date: the entry gets the day it lands on `main`, however long its pull request stayed open. Only an entry written
after the fact has `"date": "YYYY-MM-DD"`. Renaming a file dates it again, to the day of the rename, so give a renamed
entry a `date` too. A test checks that every file has both languages and nothing else. Changes users wouldn't notice (CI,
refactors) add no file: their day is still a version, with nothing listed under it.

**How a day is known.** Git doesn't record when a commit reached `main`: a commit's date is when it was written, and a run
can start after midnight for a push made before. GitHub does: its
[activity log](https://docs.github.com/en/rest/repos/repos#list-repository-activities) lists each push, merge and force
push to `main` with its time. On each run on `main`, the publish workflow's `tag` job (`tools/Essence.Release tag`) reads it
and points the tag `vYYYY-MM-DD` at what `main` was at the end of that day. It derives every day of the log's last 100
moves again, so a run that was replaced while it waited is made up for by the next one. The tags are the lasting record
(GitHub doesn't say how long it keeps the log). They belong to the workflow, which moves them: don't create or move them
by hand, and a tag ruleset on `v*` would have to let GitHub Actions bypass it. Only the tag of the commit being built has
to be set for its images to be released; another day's that can't be set is a warning in the job's log, and until a
later run sets it, that day's entries are dated by the next tag.

**The deploy key.** The job pushes the tags with an SSH deploy key, because GitHub refuses the workflow's own token a tag
at some commits that changed a workflow file (`Resource not accessible by integration`). Without the key, or if a push
with it fails, it falls back to that token. The Android workflow pushes its releases' `android-*` tags the same way. To
set the key up, once:

1. Make a key pair without a passphrase, outside the repository:
   ```bash
   ssh-keygen -t ed25519 -N "" -C "essence release tags" -f ~/essence-release-tags
   ```
2. From the repository, add the public half as a deploy key with write access, and the private half as the Actions
   secret `RELEASE_DEPLOY_KEY`. On github.com, that's **Settings → Deploy keys → Add deploy key** (**Allow write access**
   checked), then **Settings → Secrets and variables → Actions → New repository secret**. With the GitHub CLI:
   ```bash
   gh repo deploy-key add ~/essence-release-tags.pub --allow-write --title "Release tags (publish workflow)"
   ```
   ```bash
   gh secret set RELEASE_DEPLOY_KEY < ~/essence-release-tags
   ```
3. Delete both files; GitHub has what it needs:
   ```bash
   rm ~/essence-release-tags ~/essence-release-tags.pub
   ```

The next run on `main` uses it: its `tag` job log says `set … ` for each tag, with no warning about the deploy key. The
key can push anything to the repository, so it lives only in that secret, which pull requests from forks don't get. To
replace it, delete the deploy key and the secret, and set them up again.

The web image's leg then runs `tools/Essence.Release notes`: the version is the first day tag that contains the commit,
and each entry is dated by the first day tag whose tree has its file, so rewriting `main`'s history doesn't move old
entries. It writes `release.json` (version, commit, months) and one `changelog-<month>.json` per month, which nginx serves
under `/release/`. On `main`, the build fails rather than ship a web image without a version. A pull request's build has
none: Settings → About says *Development version* and lists the pull request's new entries as not released yet. A local Docker
build has no release notes at all (the same *Development version*, with nothing listed), and a local `notes` run takes the
version of the first day tag containing HEAD, if there's one.

**Open tabs.** A tab reads `release.json` again every 10 minutes, and when it's brought back into view (at most once a
minute, unless it was away with the offer showing), to compare its commit with the one it started with (`Essence.UI`'s `Services/UpdateCheck.cs`). The commit tells
releases apart, since one day's version can be deployed more than once, and any other commit counts, so a rollback reaches
open tabs too. While the tab is in use, a chip offers to reload. The tab reloads by itself only once it has been out of
sight for a minute, or as it's brought back from that (within 2 seconds), and only right after a read that saw the other
release, so a tab that lost its network isn't reloaded into an error page. The reload reopens on the same map view, fuel
and panels. A build without release notes, or without a commit, never checks.

To try Settings → About with real notes while working on the web app (the folder is ignored by git and Docker):

```bash
git fetch --tags --force
```

```bash
dotnet run --project tools/Essence.Release -- notes src/Essence.Web/wwwroot/release
```

With those notes, `dotnet watch` checks for new releases too: after a commit, running `notes` again makes an open tab offer
to reload. Keep DevTools' *Disable cache* on, as the development server doesn't ask browsers to revalidate the file.

## Android app releases

[The Android workflow](../.github/workflows/android.yml) builds the Android app ([src/Essence.Mobile](../src/Essence.Mobile/README.md))
and releases it on the repository's GitHub Releases page, where people download it and where installed apps look for
updates.

**When.** After each Publish run on `main` that succeeded, for a push or started by hand, whose `tag` job has dated the
commit by then; and when run by hand on `main` (**Actions → Android → Run workflow**), which builds `main`'s tip and so
needs Publish to have run for it. It builds only when the app's inputs changed since the commit the latest release was
built from, which that release's notes record in a hidden `<!-- essence-android-commit: … -->` line: `src/Essence.Mobile`,
`Essence.UI`, `Essence.Contracts`, the shared build files, or the workflow and its script, Markdown aside
([select-android.sh](../.github/scripts/select-android.sh)). A change to the API alone doesn't rebuild the app. With no
release yet, or run by hand, it builds, even with nothing changed: that's a new release. Only `main`'s tip is released: if
`main` has moved on, before or during the build, the run after Publish's for the newer commit releases instead. A push of
only Markdown or `docs/` starts no Publish run, though, so its commit has no day tag: run Publish by hand then
(**Actions → Publish → Run workflow**), and Android follows. To recover from a release that failed, run Android by hand
too, rather than **Re-run failed jobs** on a run that isn't the latest: a re-run waits in line and can push out the run
for a newer commit.

**Web-only changes.** `Essence.UI` is the web app's too, so a change that only matters on the web, such as a fix for one
browser, still changes the app's inputs. Label its pull request **`web only`** before merging, and its changes don't count:
when every change to the app's inputs since the latest release came through such pull requests, nothing is built, and
the run's summary says which. The workflow walks `main`'s commits since the release's (first parents only, so a merge
commit stands for its pull request) and reads each one's pull request's labels when the run starts, so add the label
before Publish finishes; removing it later makes the next run count those changes again. The changes still go into the
app at its next release. These still count, labelled or not: a change to the Android workflow or its script, a change to
`src/Essence.Mobile` (with a warning), a commit GitHub can't say anything about, and in a rebase merge of several commits,
all but the last. Pushes straight to `main`,
which the ruleset blocks anyway, have no pull request to be labelled. Pull requests still get their APK to try: it checks
that the shared code still builds for the app.

**What.** It runs `tools/Essence.Release notes` as the web image does, so Settings → About shows the same changelog. Each build is a
release of its own, marked latest, with the APK `essence-<version code>.apk`, tagged `android-<version name>` at the
commit it was built from, and titled *Essence for Android* with the version name. The workflow pushes that tag with the
deploy key ([Versions](#versions)) and never moves it, nor replaces a release's APK; the `v*` tags stay the `tag` job's.
The notes list, in English and French, the changelog entries added since the previous release's commit, so a release
after skipped web-only changes lists theirs too, and a day's second release doesn't repeat the first's. To take a
release down, delete it but keep its tag, so that its number isn't given again. The first release, 2026-11-10's, has
its tag moved to `android-2026.11.10`. The Android App Bundle (the `.aab` Google Play takes) is only kept as the run's
artifact, for 30 days.

**Version name and code.** The name is the release's day with dots, and from that day's second release on, its number:
`2026.11.07`, then `2026.11.07.2`, `2026.11.07.3`… The workflow counts the day's `android-` tags, so a number whose
release failed halfway is skipped. The code is the minutes from 2026-01-01 00:00 UTC to the build, e.g. `449482`: it grows
with every build, which Android requires to update an app, and the release notes call it the build. Settings → About in the app
shows the version name. The app's update check reads the latest release and compares its APK's number with its own; the
app then downloads that APK and installs it itself, on Wi-Fi while it isn't on screen, or right away from Settings → Install
([src/Essence.Mobile](../src/Essence.Mobile/README.md#updates)). Its own checks ask its server, which reads the releases
for every phone and offers one only once it has been out for 10 minutes; opening Settings asks GitHub, and sees it at once
([Updates through the server](../src/Essence.Mobile/README.md#updates-through-the-server)). Where it can't, Settings links to the release's page. Pull requests that touch the app
get an APK in the run's artifacts, kept 7 days: version `0.0.0` (1), signed with a debug key, no server filled in,
*Development version* in Settings → About, no update check. Android won't install it over a release, or a release over it, since
their keys differ: uninstall first.

**Setting it up**, once:

1. Make the upload key, outside the repository. `keytool` comes with any JDK, Android Studio's included. It asks for a
   password, which the store and the key share, and for a name to put in the certificate:
   ```bash
   keytool -genkeypair -keystore essence-upload.jks -alias essence -keyalg RSA -keysize 4096 -validity 10000
   ```
2. Give it to the workflow as two Actions secrets: the keystore in base64 (on macOS, `base64 -i essence-upload.jks`), and
   its password, which `gh secret set` asks for. On github.com, that's **Settings → Secrets and variables → Actions → New
   repository secret**.
   ```bash
   base64 -w0 essence-upload.jks | gh secret set ANDROID_KEYSTORE_BASE64
   ```
   ```bash
   gh secret set ANDROID_KEYSTORE_PASSWORD
   ```
3. Set the server that the first launch suggests, as a third secret. It isn't hidden, since anyone can read it in a
   release's APK, but out of the source a fork doesn't inherit it, and as a secret it's masked in the runs' logs, which are
   public, where a variable's value would be printed.
   ```bash
   gh secret set ESSENCE_DEFAULT_SERVER --body "https://<your domain>/"
   ```
4. Keep `essence-upload.jks` and its password safe offline, say in a password manager and on a USB key, and never in the
   repository (`.gitignore` leaves out `*.jks` and `*.keystore`). **Losing it** means no update can be signed: every user
   would have to uninstall the app, losing what it saved, to install the next one. If the app ever goes on Google Play,
   this key becomes its upload key.
5. Make the label that keeps a pull request out of the app's releases ([Web-only changes](#android-app-releases)). On
   github.com, that's **Issues → Labels → New label**. Without it, every change to the app's inputs is released.
   ```bash
   gh label create "web only" --description "Changes only the web app: no Android release" --color 1D76DB
   ```

**Forks.** Without the `ANDROID_KEYSTORE_BASE64` secret, the workflow builds the APK with a debug key, keeps it as the run's
artifact and releases nothing, with a notice in the run saying so. Without the `ESSENCE_DEFAULT_SERVER` secret, the first
launch's server field is empty. An app checks for updates in the repository that built it, so a fork's follows the fork's
releases.

**Immutable releases are off** (**Settings → General**, under **Releases**). An immutable release locks its tag and its
files, which the Android releases no longer need to change: their tags never move, and no APK is replaced. Turned on,
they'd only apply to releases made after; a draft that a failed attempt left stays editable, and a deleted release's
tag can't be used again, which the workflow never does anyway.
