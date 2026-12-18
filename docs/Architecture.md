# Barbarian Architecture

Barbarian 1.0 runs as a C# / .NET 10 Avalonia application on Windows x64. `Barbarian.Desktop` owns the windows, notification-area icon and application lifetime. `Barbarian.Core` owns Suite metadata, commands, run state, imports and persistence. The desktop starts bari through the core runner, using the active Suite worktree as the process working directory. Bari interprets and builds the Suite. Barbarian reads the metadata it needs for selection and validation. [Application specification](Specification.md)

## Components and ownership

| Component | Responsibility |
| --- | --- |
| Desktop shell | `Barbarian.Desktop` provides the main window, profile editor, settings and log views. The Saved profiles and compact log use matching frames. The profile header places the global mode selector on the left, its heading in the center and New profile on the right. Shared UI code applies localization, theme, title-bar styling and font scale. |
| Suite catalog | `SuiteCatalog` reads the root `suite.yaml` for products, goals, startup declarations and applicable packagers. `CheckoutWatcher` watches the selected worktree. `GitWorktreeService` discovers registered worktrees using `git -C <repo> worktree list --porcelain -z`. Records carry the full path, branch or detached HEAD and availability. A locked worktree can remain buildable while accessible. Bare worktrees are excluded. [Git worktree format](https://git-scm.com/docs/git-worktree#_porcelain_format) |
| Profile and command model | `BuildSettings` stores the mode-independent profile options. `BariInvocation` produces ordered arguments and `BariBuildPlan` represents the complete workflow. The editor and command copy actions use the same plan construction as direct execution. |
| Run coordinator | `BuildRunner` records each invocation plan and its context in a `BuildRun`. It owns the child process, drains output, handles Stop and publishes one terminal result. The run snapshot remains tied to its initial worktree and settings. |
| Product launcher | `ExternalTools` resolves Play from the expected product EXE in the active checkout. The desktop refreshes availability on checkout or launch-choice changes, window activation and target changes, including recreation of the target directory. Worktree cleanup temporarily disables Play there. The launcher checks the path again on click and uses the EXE's parent as its working directory. |
| Windows integration | User sign-in registration, single-instance activation, tray state, native notifications and stable application identity across updates. |
| User state and updater | Persist versioned settings and profiles outside the installation. Manage Velopack startup hooks, background checks and the handoff to an update when idle. |

The CsaBari importer reads saved XML presets into a preview of new profiles, duplicates and per-preset issues. It uses a stable source identity so an imported profile remains recognizable after a rename. The desktop saves the selected additions together through `SettingsStore`. The importer carries compatible product, goal and option values and reports omitted post-build actions. Repository paths and profile images remain in the legacy XML. [Profile import behavior](Specification.md#importing-csabari-presets)

## External tools and generated solutions

The per-user preferences store the Git GUI executable and its ordered argument template. SourceGit's default argument is `{worktree}`. Barbarian checks `%LOCALAPPDATA%\SourceGit\SourceGit.exe` and PATH and offers Browse for portable installs and other clients. It expands Windows environment variables in the configured executable path, substitutes the selected worktree's absolute path in the arguments and launches directly with `ProcessStartInfo.ArgumentList`. The worktree is also the child process's working directory. [SourceGit CLI](https://github.com/sourcegit-org/sourcegit/blob/master/README.md#commandline-arguments)

The Visual Studio row button runs a tracked `bari vs <product>` for the profile's goal and logging level on every click, including when a solution already exists. It runs without `--open` so Barbarian can resolve the solution after successful generation from the captured worktree and settings. A profile override relative to `target` takes precedence. Otherwise Automatic checks `<product>-withtests.sln` first and `<product>.sln` second when the profile runs tests after building. For a profile without tests it checks `<product>.sln` first and falls back to `<product>-withtests.sln`, so a leftover tests solution from another profile does not take precedence. An explicit variant requires its corresponding file. Bari can produce other filenames, including hashes, which the override can select. Generation uses the product and goal even when the global run mode is Pack. Barbarian launches the full solution path through the Visual Studio Version Selector or an installed `devenv.exe`. The separate Generate VS solution action follows the profile's **Open after generating a solution** checkbox and passes `--open` if enabled. [bari solution naming](https://github.com/p5ych08illy/bari/blob/master/src/dotnetplugins/Bari.Plugins.VsCore/cs/VisualStudio/SolutionName/ReadableSlnNameGenerator.cs) · [Visual Studio command line](https://learn.microsoft.com/en-us/visualstudio/ide/reference/devenv-command-line-switches)

## From a saved row to a command

1. The desktop combines the saved profile values with the selected global mode, active checkout and configured bari executable. It checks product and goal availability. Copy renders the plan even when a missing local requirement prevents execution.
2. A plan uses bari's argument order. For example, `-v --target viewer-release-x64 build sp-viewer` enables verbose Viewer Release and `--target debug-x64 rebuild --soft-clean regtest` requests a soft rebuild. Pack uses the rebuild sequence, any enabled tests and a final `pack <product>`. With tests enabled for `sp-all`, the plan runs `vs` before `build` and precedes generation with `clean` in Rebuild and Pack. The separate Clean utility omits the product. The Generate VS solution utility places `--open` before the product when requested.
3. The runner executes directly with `ProcessStartInfo.ArgumentList` and redirected stdout and stderr. CMD is the default clipboard format. PowerShell uses the call operator and literal quoting, for example `& 'C:\Build Tools\bari.exe' --target viewer-release-x64 build sp-viewer`. Both formats render the same ordered steps with shell-specific conditional execution. The tooltip names the worktree in which to paste the command.
4. Before launch, the runner takes an immutable snapshot. It drains both streams asynchronously and owns the process tree through completion or cancellation. The run tracks elapsed time and publishes activity through its log.
5. The runner allows one active bari operation per application instance. It serializes build and maintenance writes within the same checkout. Switching worktrees, editing profiles and copying commands remain available during a run.
6. The runner derives the outcome from cancellation, exit code and recognized failure diagnostics. A failed step ends the plan. The main window, tray icon and optional Windows notification use the same result.

[Global CLI parser](https://github.com/p5ych08illy/bari/blob/master/src/core/bari/cs/UI/ConsoleParameters.cs) · [Rebuild](https://github.com/p5ych08illy/bari/blob/master/src/core/Bari.Core/cs/Commands/RebuildCommand.cs) · [Visual Studio command](https://github.com/p5ych08illy/bari/blob/master/src/dotnetplugins/Bari.Plugins.VsCore/cs/Commands/VisualStudioCommand.cs)

## Per-run log lifetime

Each invocation plan gets a new run ID and in-memory log, including a retry of the same command. Its context stores the canonical worktree path, branch or detached commit, profile, plan and start time. If the main window is visible when the run starts, it opens a resizable, non-modal Avalonia log window with `Show()`. Expand log opens or focuses the latest run's window. Closing the window releases its UI subscription. The runner continues to own the process, and the main window retains the latest run for reopening. Older open windows retain their original runs.

Both views read the same per-run log model. It stores text, line terminators and severity separately. It recognizes bari prefixes and compiler diagnostic shapes, including warnings written to stdout, and keeps indented `Hints:` lines with their diagnostic group. It strips terminal control codes from visible and copied output. The views apply theme brushes for severity and use the normal foreground for ordinary output. Recognized failure diagnostics can mark a zero-exit-code run as failed.

The run tracks both filter flags and total warning and error counts. The views show the union of selected severities with their associated details. With neither filter checked, the views show all output. The underlying run retains every line as output arrives.

## Manifest version and pin writes

The Suite catalog snapshot stores the root `version` scalar from the selected checkout's `suite.yaml` as text, preserving four-part values, suffixes and leading zeros. The read-only field and clipboard use the same string. Switching worktrees or externally editing or replacing the manifest refreshes the snapshot. An unavailable version clears the displayed value and disables its Copy action.

The pin dialog works from a snapshot of the checkout path and exact manifest bytes. It indexes live `fsrepo://` URIs inside the relevant YAML alias nodes, including scalar and inline mapping forms and both conditional branches, and records the source span for each URI's version segment. Revisions may include underscores and build suffixes. The candidate must be a single literal path segment resolved under the configured binary-repository root.

| Family | Manifest scope and check |
| --- | --- |
| 3DCore | Match `3DCore.SPRESV` and `3DCore.FULL` in the `3dcore`, `3dcore-com` and `filter` aliases. The inspected layout has 7 SPRESV and 8 FULL references. Validate the complete published x64 release inventories, 12 SPRESV and 13 FULL files, by expected names and nonzero sizes. FULL also includes `CTBridge.dll`. |
| MathLib | Match `MathLib.SPRESV_w_LIC` and `MathLib.FULL` in `mathlib` and `mathlibCommon`. The current layout has 7 revision-bearing references. Validate the referenced binaries for each variant, including FULL's `SFUSER.DLL`. Independent `MathLib.XTRA` runtime and licensing package versions stay outside this family. |
| GDnTlib | Match `gdntlib-spresv` and `gdntlib` in the `gdntlib` alias. In the current layout, check both variants of `kotemgdt.dll` and the normal package's `kotemgdt.xml`. |

For MathLib and GDnTlib, the validator expands the checkout's applicable version-bearing `fs-repositories` patterns using `BINREPOS`, the target architecture, requested pack name, version and filename. It checks nonempty, version-specific files in versioned directories or with versioned filenames. 3DCore uses the published x64 pack contract above. Unsupported alias layouts and inconsistent current pins are reported for the affected family.

On OK, the pin service skips unchanged families and validates every edited family before preparing a replacement. It preserves unrelated bytes, local edits, comments, BOM and line endings. It serializes pin writers for the checkout and rechecks the manifest before publishing. If the manifest changed, the dialog reports the conflict. Otherwise, the service stages the patched bytes in the same directory and atomically replaces the manifest once. The desktop refreshes the catalog after success. This is a local manifest edit independent of builds and source-control publication.

## Session and persistence

The versioned `settings.json` file lives in `%LOCALAPPDATA%\Barbarian\UserData`, outside the installation. It holds the global run mode, other preferences, recent repositories, the last selected worktree per repository, saved profiles with stable IDs and the last working settings. Profiles are portable across repositories. An optional EXE override is relative to the product output and is resolved again in the active checkout. The editor keeps a private draft until **Use settings** or a save action commits the changes. Only **Save** and **Save as** write a profile record from the editor.

`SettingsStore` writes a temporary file and atomically replaces the settings file, preserving a readable previous copy as a backup. The desktop saves preferences and session changes and flushes before hide, exit and update. The per-user single-instance mutex and activation signal let a second ordinary launch restore the existing window. Windows sign-in uses `--tray`.

## Windows lifecycle and packaging

Velopack hooks run before ordinary UI startup with Velopack's automatic startup apply disabled. Once the process owns the single-instance mutex, Barbarian may apply an already downloaded update. A second ordinary launch activates the existing instance, including during a background build. The explicit restart action becomes available when no bari operation or cleanup is active. The app persists state before applying an update and passes `--tray` when restarting in the background. Windows sign-in registration points to the installed executable at its stable Velopack `current` path.

The Windows release uses a self-contained `win-x64` publish. The [packaging script](../scripts/Pack.ps1) restores the pinned Velopack CLI, publishes the desktop app with the requested version, includes third-party notices and packages `Barbarian.exe` with package ID `Barbarian` and channel `win`. The installer, portable ZIP, versioned package and matching update feed assets are distributed together through [GitHub Releases](https://github.com/attixray/Barbarian/releases). Installed copies use the public stable feed. The portable ZIP is for direct use without the installed update lifecycle. A Suite checkout and bari installation are supplied separately.

[Velopack integration](https://docs.velopack.io/integrating/overview) · [Update sources](https://docs.velopack.io/integrating/update-sources) · [Windows packaging](https://docs.velopack.io/packaging/operating-systems/windows)

## Verification

The [Windows verification record](Verification.md) covers the automated tests, desktop behavior and installed Windows scenarios.
