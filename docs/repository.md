# Repository files and verification

Git should store the files needed to build, understand, test and publish the application. It should exclude generated
output, local preferences, credentials and personal collection data.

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
