# Releasing Watched Films Tracker

Keep two long-lived branches. `main` carries the most recent stable release. `dev` carries the next
version, such as `0.16.0-snapshot`. Start a short-lived fix branch from `main` when users need a patch.
This keeps unfinished features out of the patch.

For the original 0.8–0.14 tags and recovered source revisions, see the
[historical tag audit](repository.md#historical-release-tags).

| Item | What it identifies |
| --- | --- |
| Branch | A line of work. Its tip advances as you commit or merge. |
| Project version | The value in `WatchedFilmsTracker.csproj` compiled into the app and written to companion files. |
| Annotated Git tag | A name such as `0.15.0` for one commit, with a message, author and date. Keep it fixed once published. |
| GitHub Release | A page attached to a tag, with release notes and downloadable files. The updater reads published releases. |

Use the same three numbers for the stable project version, the tag and the GitHub release title.
A Release build of `0.15.0-snapshot` still displays the suffix. A tag alone won't appear in the updater.
The [0.14 updater](https://github.com/OskarKamil/WatchedFilmsWPF/blob/fa6dc1842135fa1e7f1f3aad8f0dabed67cd195e/Source/Services/CheckForUpdateService.cs)
reads digits from the release **title**. The 0.15 updater compares **tag names**. Use the plain title
`0.15.0` and put the description in the notes.

## Preparing 0.15.0

1. Review the [upgrade warning](../CHANGELOG.md#before-upgrading-from-014-or-earlier). The migration
   currently deletes two filenames even when the contents have changed. Prefer preserving edited files
   before releasing. Test on copies of both a used 0.14 installation and a freshly extracted one.
2. Finish fixes on `dev`. Review the screenshots and changelog. Change the project version from
   `0.15.0-snapshot` to `0.15.0`, replace the changelog's unreleased marker with the release date,
   and commit the release changes. Keep local settings, collections, build output and ZIPs out of Git.
3. Start with a clean working tree. Run the following PowerShell commands from the repository root.
   Check each result before continuing. Stop on errors.

### One-time merge for the old screenshot paths

The two commits on `main` after `9f6bc99` only rename 29 files and adjust a README image link.
`dev` already contains all 28 images under `docs/screenshots`, the updated development log and the
replacement README. A plain merge at these revisions produces 29 rename conflicts and one README
conflict. The following reconciliation was tested in a temporary clone.

```powershell
git fetch origin
git switch dev
git status --short --branch
git diff --name-status 9f6bc99 c4c5b8d
git log --oneline dev..origin/main
```

Proceed only if the two unique commits are `e1c3f76` and `c4c5b8d`, and the changes above are still
covered by `dev`. The [ours merge strategy](https://git-scm.com/docs/merge-strategies) keeps the
entire current tree and records the other commit as a parent. Use it **once, from dev, for this exact
historical commit**. Never use it to bring in a bug fix.

```powershell
if ((git branch --show-current) -ne 'dev' -or (git status --porcelain)) { throw 'Expected a clean dev branch' }
if ((git rev-parse origin/main) -ne 'c4c5b8db48e020db961d372a57a57f0126c80bb9') { throw 'Review new main changes first' }
git merge -s ours --no-ff c4c5b8d -m "Reconcile historical screenshot moves with the docs layout"
git diff --exit-code HEAD^1 HEAD
git switch main
git merge --ff-only origin/main
git merge --ff-only dev
```

The diff should be empty. Both branches should now point at the same commit and both histories
should be reachable. For later releases, merge any fixes from `main` into `dev` normally. When
`dev` is ready, switch to `main` and run `git merge --ff-only dev`. If that fails, inspect the
divergence and merge the missing changes on `dev` before trying again.

## Check the exact commit and build the ZIP

1. On the clean release commit, run `dotnet build WatchedFilmsTracker.sln -c Release`. Run all
   `Verification/Verify*.ps1` scripts against the Release DLL. The scripts default to Debug, so
   pass the path explicitly. Use a PowerShell host that can load .NET 11 and WPF. Check
   `[Environment]::Version` inside PowerShell. The .NET SDK version can differ from the
   runtime hosting PowerShell.

   ```powershell
   $dll = (Resolve-Path 'bin/Release/net11.0-windows/win-x64/WatchedFilmsTracker.dll').Path
   $env:PATH = (Split-Path $dll) + [IO.Path]::PathSeparator + $env:PATH
   foreach ($check in Get-ChildItem Verification -Filter 'Verify*.ps1') {
       pwsh -NoProfile -STA -File $check.FullName -AssemblyPath $dll
       if ($LASTEXITCODE) { throw "Failed $($check.Name)" }
   }
   ```

   If `pwsh` runs on .NET 10, it cannot load this app's `System.Runtime`. For a local
   PowerShell installation configured to run under the .NET 11 Windows Desktop runtime,
   substitute `dotnet <path-to-pwsh.dll>` for `pwsh` in the loop. The verification host
   used for the 0.15 checks was `artifacts/verification-dotnet/pwsh.dll` in the original
   working copy. That directory is ignored by Git.

2. Publish a [self-contained Windows x64 build](https://learn.microsoft.com/en-us/dotnet/core/deploying/)
   to a fresh folder. The checked-in Visual Studio folder profile still names .NET 8. Use the CLI
   command below for the .NET 11 project. Ship the **whole folder** in a ZIP. The
   self-contained single-file build crashed before the first window opened with a
   `BadImageFormatException` loading `DirectWriteForwarder.dll` on .NET 11.0.1.
   [WPF issue #11842](https://github.com/dotnet/wpf/issues/11842) describes the same failure.
   The self-contained folder build passed startup and upgrade checks.

   ```powershell
   $version = '0.15.0'
   $stage = Join-Path 'artifacts' "$version-$(git rev-parse --short HEAD)"
   if (Test-Path -LiteralPath $stage) { throw 'Choose a fresh staging directory' }
   dotnet publish WatchedFilmsTracker.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o $stage
   if ($LASTEXITCODE) { throw 'Publish failed' }
   $app = Join-Path $stage 'WatchedFilmsTracker'
   $dll = Get-Item -LiteralPath (Join-Path $app 'WatchedFilmsTracker.dll')
   if ($dll.VersionInfo.ProductVersion.Split('+')[0] -ne $version) { throw 'Wrong app version' }
   # The project's publish target moves only top-level files. Include the language folders too.
   Get-ChildItem -LiteralPath $stage -Directory |
       Where-Object Name -ne 'WatchedFilmsTracker' |
       Copy-Item -Destination $app -Recurse
   Copy-Item -LiteralPath CHANGELOG.md -Destination $app
   $images = New-Item -ItemType Directory -Path (Join-Path $app 'docs/screenshots') -Force
   Copy-Item -LiteralPath docs/architecture.md, docs/development-log.md -Destination $images.Parent.FullName
   Copy-Item -Path 'docs/screenshots/0.15.0-*.png' -Destination $images.FullName
   # Keep links to developer files usable outside the repository.
   $source = "https://github.com/OskarKamil/WatchedFilmsWPF/blob/$version"
   $readme = Join-Path $app 'README.md'
   $guide = Join-Path $app 'docs/architecture.md'
   $text = Get-Content -LiteralPath $readme -Raw
   foreach ($file in 'WatchedFilmsTracker.csproj', 'docs/repository.md', 'docs/releases.md') {
       $text = $text.Replace("]($file)", "]($source/$file)")
   }
   Set-Content -LiteralPath $readme -Value $text -Encoding utf8
   $text = Get-Content -LiteralPath $guide -Raw
   Set-Content -LiteralPath $guide -Value ($text.Replace('](repository.md#', "]($source/docs/repository.md#")) -Encoding utf8
   Get-ChildItem -LiteralPath $app -Recurse -File
   $zip = Join-Path $stage "WatchedFilmsTracker-$version-win-x64.zip"
   Compress-Archive -LiteralPath $app -DestinationPath $zip
   Get-FileHash -LiteralPath $zip -Algorithm SHA256
   ```

   A smaller alternative tested successfully with the x64 .NET 11 Desktop Runtime installed.
   For that variant use `--self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=false`
   in a separate staging folder. Check the EXE's version instead of the DLL's. Clearly label
   the runtime requirement if you distribute it.

3. Inspect the ZIP. The project puts the app in a nested folder. Exclude the outer PDB and any
   settings, personal data or snapshots. Extract a copy into a new writable folder on a clean
   Windows x64 machine. Launch the EXE and check the version. Use a copy of
   [the sample collections](../Verification/Fixtures/Collections/README.md) to test opening a CSV,
   statistics, JSON settings, saving, snapshot recovery and reopening tabs. Check an upgrade with
   and without `settings.conf`. Keep the old installation and a separate data backup for rollback.

## Tag and publish

After the ZIP passes, verify that HEAD is still the tested commit on `main`. Create an
[annotated tag](https://git-scm.com/book/en/v2/Git-Basics-Tagging) and inspect it locally.

```powershell
git status --short --branch
git log -1 --oneline
git tag -a 0.15.0 -m "Watched Films Tracker 0.15.0" HEAD
git show --no-patch 0.15.0
```

When ready to publish, push only the intended branches and release tag. The explicit
[`--no-follow-tags`](https://git-scm.com/docs/git-push) prevents Git from including unrelated
annotated tags when automatic tag following is enabled.

```powershell
git push --atomic --no-follow-tags origin main dev refs/tags/0.15.0
```

On [GitHub Releases](https://github.com/OskarKamil/WatchedFilmsWPF/releases), [draft a release](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository)
using the existing tag. Attach the tested ZIP, include its SHA-256 and put the upgrade warning first.
Mark the stable release as latest. Publish, download it again and compare the checksum. Check that
0.14 offers the update. If a published build needs fixing, release a new patch number.

## Developing 0.16.0 and fixing 0.15.0

After publishing, switch to `dev`, set the project version to `0.16.0-snapshot` and commit that
change there. Start an unreleased changelog section for new features. Leave `main` at `0.15.0`.

For a 0.15.1 bug fix, start from the stable code. If you have unfinished edits on `dev`, use a
[second working directory](https://git-scm.com/docs/git-worktree) so they can stay open.

```powershell
git worktree add -b fix/0.15.1 ../WatchedFilmsTracker-0.15.1 main
```

In that directory, reproduce the bug, add a regression check and commit the fix. Keep the version
and changelog changes in a separate commit. Set the version to `0.15.1` there. When ready, run
`git switch main` and `git merge --ff-only fix/0.15.1` in that directory. Repeat the release checks,
packaging, tag and publication steps with `0.15.1`, pushing only `main` and `refs/tags/0.15.1`.

Back in the original directory, once your edits are committed, bring the fix into `dev`.

```powershell
git switch dev
git merge main
```

If the version conflicts, keep `0.16.0-snapshot` on `dev` and keep both changelog sections. Run the
regression check on both lines. Once the fix is merged and the extra directory is clean, remove it
with `git worktree remove ../WatchedFilmsTracker-0.15.1` and delete the merged branch with
`git branch -d fix/0.15.1`. A [normal merge](https://git-scm.com/book/en/v2/Git-Branching-Basic-Branching-and-Merging)
preserves the published history of `dev`. No routine [rebase](https://git-scm.com/book/en/v2/Git-Branching-Rebasing)
is needed.

Only create a longer-lived `support/0.15` branch if you plan to fix 0.15.x **after** 0.16.0
has shipped. Start it at the last 0.15.x tag, release patches from it, and bring applicable fixes
forward. Keep the newer stable line marked latest.
