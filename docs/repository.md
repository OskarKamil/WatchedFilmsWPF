# Repository files and verification

Git should store the files needed to build, understand, test and publish the application. It should exclude generated
output, local preferences, credentials and personal collection data.

See the [release workflow](releases.md) for publishing a Windows build, tagging a version and
fixing a stable release while development continues.

## Historical release tags

All seven [GitHub releases](https://github.com/OskarKamil/WatchedFilmsWPF/releases) from `0.8`
through `0.14` were published between March and July 2024. The seven original lightweight tags
all pointed to `9f6bc99`, a README edit from 2 September 2024. GitHub's generated source
archives follow the tags. The separately uploaded 7z files contain distinct builds.

The [release metadata](https://api.github.com/repos/OskarKamil/WatchedFilmsWPF/releases)
shows that all seven releases were edited between 20:52:50 and 20:54:26 UTC on 22 November 2024.
At 21:03
UTC, [commit 2afcaa5](https://github.com/OskarKamil/WatchedFilmsWPF/commit/2afcaa599edfadafac8553c6de8e35c96661c047)
changed the version naming convention from `0.008` to `0.8` and so on. The most likely
explanation is that replacement tags were created against the tip of `main` at the time,
`9f6bc99`. The timestamps record release edits. Lightweight tags have no creation time or
tagger information, so the sequence of tag operations remains unknown.

The correction kept the seven original names and gave each release one annotated tag pointing
to its own source revision. The existing GitHub releases retain their notes and uploaded builds.
The recovery used the Git revision embedded in each executable and, where available, the C# and
XAML document checksums in its portable PDB. The checks omit generated files and account for
LF and CRLF line endings. Matching the source files alone cannot establish a byte-for-byte
reproduction of an executable.

| Tag  | Executable revision | Corrected commit | Evidence                                                                                                             |
|------|---------------------|------------------|----------------------------------------------------------------------------------------------------------------------|
| 0.8  | `1af180f`           | `9212d49`        | Approximate. The last commit before publication matches 15 of 16 files. `Source/Views/MainWindow.xaml.cs` differs.   |
| 0.9  | `226b08a`           | `226b08a`        | All 17 files match.                                                                                                  |
| 0.10 | `088936f`           | `ec88dcd`        | The embedded revision predates two new files and seven edits. All 19 files match the later commit.                   |
| 0.11 | `33fb687`           | `33fb687`        | All 25 files match.                                                                                                  |
| 0.12 | `41184e2`           | `d09e0b5`        | Reconstructed from the embedded revision and one recovered file. All 26 files match.                                 |
| 0.13 | `8bbd01c`           | `8bbd01c`        | All 31 files match.                                                                                                  |
| 0.14 | `fa6dc18`           | `fa6dc18`        | The EXE identifies this revision. The archive has no PDB. Only the README changed between this commit and `9f6bc99`. |

For 0.12 the difference in `MainWindow.xaml.cs` was the window size set by Ctrl+D. A local
stash from 3 June 2024 contained the matching file. The recovery commit applies only that
file to `41184e2`, excluding two unrelated documentation changes. It belongs to the 0.12
tag and leaves the history of both development branches intact.

For 0.8, none of the file objects in this clone, including those outside the current branches,
matched the PDB checksum for `MainWindow.xaml.cs` after accounting for LF and CRLF. A backup
of the original working directory could resolve this. The expected SHA-256 is
`926E195B635ACE0947FC0BD75F1F0BE93941118DFC641FCBFEB3932FA15A2125`.

### Checking an older clone

Git [keeps existing local tags when a published tag changes](https://git-scm.com/docs/git-tag#_on_re_tagging).
Run `git tag --points-at 9f6bc99` to see whether an older clone still has any of the original
targets. New clones already have the corrected tags. To refresh only the affected names from
this repository's `origin`, first confirm that `git remote get-url origin` points to
`OskarKamil/WatchedFilmsWPF`, then run these commands in PowerShell.

```powershell
foreach ($tag in git tag --points-at 9f6bc99 --list '0.*') {
    if ($tag -in '0.8','0.9','0.10','0.11','0.12','0.13','0.14') {
        git fetch --no-tags origin "+refs/tags/$($tag):refs/tags/$tag"
        if ($LASTEXITCODE) { throw "Could not update $tag" }
    }
}
git tag --sort=version:refname --format="%(refname:short) %(*objectname:short)"
```

## Folders added by the refactor

| Folder                                          | Purpose                                                                                                                                                         | Track in Git? |
|-------------------------------------------------|-----------------------------------------------------------------------------------------------------------------------------------------------------------------|---------------|
| `Source/Models`                                 | Collection metadata, types, delimiter choices and immutable datasource snapshots                                                                                | Yes           |
| `Source/Persistence`                            | CSV readers/writers, JSON storage and coordination of the two formats                                                                                           | Yes           |
| `Source/Statistics`                             | SQL templates, query definitions, execution and results                                                                                                         | Yes           |
| `Source/ViewModels` and `Source/Views`          | Statistics state, refresh behavior, controls and record-grid construction                                                                                       | Yes           |
| `Verification`                                  | Developer regression scripts and optional UI preview renderer                                                                                                   | Yes           |
| `Verification/Fixtures/Collections`             | Two fictional CSV examples per collection type, with JSON companions and sample statistics; see [fixture guide](../Verification/Fixtures/Collections/README.md) | Yes           |
| `docs`                                          | Architecture, file-format and repository documentation, plus the project TODO                                                                                   | Yes           |
| [`docs/development-log.md`](development-log.md) | Informal notes on changes across versions                                                                                                                       | Yes           |
| `docs/screenshots`                              | README images, historical screenshots and outtakes                                                                                                              | Yes           |
| `artifacts`                                     | Generated preview images or local validation output                                                                                                             | No            |

`Verification` is not part of the application's normal startup. Its PowerShell scripts exercise datasource queries,
delimiter round-trips, metadata lifecycle, refresh behaviour and actual WPF controls. They fail with an error when an
assertion fails. The preview script renders controls offscreen for layout inspection.
See [architecture.md](architecture.md#verification) for the check commands.

After building, optionally generate local preview images:

```powershell
pwsh -NoProfile -STA -File Verification/RenderStatisticsPreview.ps1
```

Images go to the ignored `artifacts/previews` directory. Override the destination with `-OutputDirectory` if needed.
Commit the script, not its generated images.

## Project and application files

| Files                                                                 | Policy and reason                                                                                                                      |
|-----------------------------------------------------------------------|----------------------------------------------------------------------------------------------------------------------------------------|
| `App.xaml`, `App.xaml.cs`                                             | Keep: application startup and resources. This project uses XAML, not an `App.xml` file.                                                |
| Root `AssemblyInfo.cs`                                                | Keep: handwritten WPF `ThemeInfo` attributes. Generated assembly-info files inside `obj` are excluded.                                 |
| `WatchedFilmsTracker.csproj`                                          | Keep: framework, NuGet dependency versions, resources and build/publish configuration.                                                 |
| `WatchedFilmsTracker.sln`                                             | Keep: the solution opened by Visual Studio and used by build commands.                                                                 |
| `.gitignore`                                                          | Keep: shared rules for excluding local/generated files.                                                                                |
| `Properties/PublishProfiles/FolderProfile.pubxml`                     | Keep: this inspected profile has relative output paths and no credentials; it defines the shared Windows folder-publish configuration. |
| `*.pubxml.user`, `*.csproj.user`, `.vs`, `.idea`                      | Exclude: user/machine-specific settings and IDE caches.                                                                                |
| `bin`, `obj`, `publish`, `artifacts`                                  | Exclude: build, publish and verification outputs. NuGet dependencies are restored from the project configuration.                      |
| `settings.conf`, root `MyFilms.csv`, `MyData`, root `*.metadata.json` | Exclude: local program preferences and working collection data.                                                                        |
| `Assets`, `Verification/Fixtures`, `docs/screenshots`                 | Keep: application resources, intentional test/example data and documentation images.                                                   |

## Application metadata and versioning

`WatchedFilmsTracker.csproj` is the single source of truth for the application's `Version`, `Product` (display name),
`Authors` and `Copyright`. The assembly title derives from `Product`; the publisher (`Company`) and copyright holder
derive from `Authors`. The SDK generates the numeric assembly/file versions and the informational version from
`Version`, so do not maintain separate version numbers in C# or `AssemblyInfo.cs`.

`ProgramInformation` reads this metadata from its own compiled assembly using cached, read-only properties. The
project file is only needed at build time and does not need to ship with the application. `Authors` is explicitly
embedded using an `AssemblyMetadataAttribute`, since the SDK does not generate an author attribute automatically.
The UI uses `DisplayVersion` (for example, `Version 1.2.3-beta.1`); JSON companion files store the raw `Version`
(`1.2.3-beta.1`). Older companions containing a `Version ` prefix still load and receive the current raw version
when next saved. This is application provenance; `schemaVersion` remains a separate file-format version.

Use `Major.Minor.Patch` for stable releases and a prerelease suffix for development builds, such as
`1.2.3-dev.1`, `1.2.3-alpha.1`, `1.2.3-beta.1` or `1.2.3-rc.1`. Remove the suffix for the stable release.
NuGet has no special Maven `SNAPSHOT` resolution behavior: suffixes mark ordinary prerelease versions, and each
published build should have a unique version. Debug/Release configuration does not determine release maturity.
The SDK may append a Git revision as `+build-metadata` to the informational version. It remains embedded for
diagnostics; `ProgramInformation.Version` omits that metadata and preserves the prerelease suffix.

The update checker reads published GitHub releases and offers the newest stable version first. It also offers a
beta if it is newer than both the installed build and the stable release. A stable release supersedes a beta with
the same numeric version. The checker accepts historic two- and four-part tags, optional `v` prefixes and compact
beta tags such as `0.16beta`. Omitted numeric components count as zero. Beta numbers sort numerically, so
`0.16.0-beta.10` follows `0.16.0-beta.2`.

A numeric tag marked as a prerelease on GitHub appears as **Preview**. Other suffixes such as `-alpha.1`, `-rc.1`
and `-snapshot` are recognised on installed builds and excluded from the offers. Each choice links to its own
GitHub release page. Startup checks use the same selection rules as manual checks.

Debug builds include **Stable only**, **Beta only** and **Both** under **Program Settings → Program updates**. These
checks run offline and disable the download links. From 0.15, the individual checks simulate 0.16 Stable or
0.16 Beta 1. **Both** offers 0.16 Stable and 0.17 Beta 1. On an installed beta, **Beta only** advances its
beta number.

After building, run the offline version comparisons and main window checks.

```powershell
pwsh -NoProfile -File Verification/VerifyUpdateVersions.ps1
pwsh -NoProfile -STA -File Verification/VerifyMainWindow.ps1
```

The C# equivalent of a Java package is a namespace; a NuGet package is a distributable dependency. .NET namespaces
use PascalCase, commonly `Company.Product.Feature`, rather than Java's reversed domain convention.
The existing `WatchedFilmsTracker` root is appropriate for this standalone application. A namespace rename or NuGet
package ID is unnecessary for centralizing metadata. If the repository later gains multiple projects, shared
metadata can move into `Directory.Build.props`.

See Microsoft's documentation
on [assembly metadata from project properties](https://learn.microsoft.com/en-us/dotnet/standard/assembly/set-attributes-project-file),
[NuGet versioning](https://learn.microsoft.com/en-us/nuget/concepts/package-versioning), and
[namespace naming](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/names-of-namespaces).

## Ignored local files

Other publish profiles remain ignored until reviewed. Do not add profiles containing passwords, tokens, private server
paths or account identifiers. The `.pubxml.user` companion is not shareable. The shared folder profile is explicitly
allowed through `.gitignore`.

Do not ignore all CSV or JSON files: intentional fixtures and example metadata can belong in the repository. The rules
target runtime data locations instead.

Adding a pattern to `.gitignore` does not stop tracking an existing file. For an already tracked local file, use
`git rm --cached -- path` to remove it from the index while retaining its local copy. This does not erase older commits.
See the [Git ignore documentation](https://git-scm.com/docs/gitignore) and
Microsoft's [publish-profile documentation](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/visual-studio-publish-profiles)
for the underlying behaviour.
