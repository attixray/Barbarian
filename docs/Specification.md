# Barbarian Application Specification

Barbarian 1.0 builds and launches Suite products from a compact Windows x64 desktop window. The first launch uses English, the system theme and Build mode. The installation instructions and screenshots show where to select the worktree, add a profile and start a build. [Project README](../README.md)

## Main window, repository history and worktrees

The **Repository** and **Worktree** selectors sit together at the top. Repository keeps recent repositories in most-recent-first order and offers Browse. Worktree lists the main and linked working directories registered for that repository. Its label includes the branch or a short detached commit ID and the directory name. Its tooltip includes the full path. The app remembers the last worktree per repository. If it disappears, the worktree selector retains the unavailable path so the user can choose another. Opening a linked checkout directly selects it on first use.

The selected worktree is the working directory for build commands and the source of `suite.yaml`, dependency pins, product EXEs and output folders. Refresh all of them on selection changes. Saved profiles remain shared across worktrees. A run that has already started retains its original path and branch.

A **Worktree maintenance** broom button offers **Clear cache…** and **Clear target…**. Each action confirms the absolute folder and clears only that folder in the selected worktree. Cleanup runs on a background worker while the UI remains interactive, reports completion or an actionable error, and excludes builds and other cleanup operations in the same worktree. The Stop build button in each console cancels the build displayed in that console.

Place **Reveal in File Explorer** immediately after the Worktree selector followed by **Copy worktree path** and **Open in Git UI**. Copy places the selected worktree path in full on the clipboard, including when its directory is unavailable. Reveal opens the selected worktree directory itself. Its tooltip names the full path and it is disabled when that directory is unavailable. One click launches the configured Git client at that worktree's root. The tooltip names the client and shows the full worktree path. Open **General**, **External tools**, **Appearance**, **Updates** and **About** from the sidebar in a single Settings window. Switching pages keeps unsubmitted tool edits until Save, Cancel or Close. Under **External tools**, provide a SourceGit preset and a custom executable with argument fields. SourceGit takes the worktree directory as its first argument. Remember this choice globally and resolve the selected worktree anew on each click. If the client is missing, offer to locate it in Settings.

The **Saved profiles** header and rows share a rounded frame. The mutually exclusive **Build**, **Rebuild** and **Pack** selector sits at the left edge, the heading is centered and **New profile** sits at the right edge after a vertical separator. At narrow widths the selector and New profile move below the centered heading and stay at opposite edges. The global mode starts in Build and is restored in later sessions. Changing it updates the row build buttons, current action, editor preview and command copy buttons. A build button or the current-settings button starts the selected operation. Each row shows the profile name on the left and a right-aligned product and goal immediately before the five action icons. The details take their natural width. If both texts do not fit on one line, the details move below the name and remain right-aligned. Long names wrap. The name tooltip includes the product, goal and command. The list shows four rows by default and scrolls beyond them. A handle under the rows sets the visible count: dragging snaps to whole rows between one and the number of profiles, double-clicking shows every profile, and the count is saved as `visibleProfiles`. The compact Build log below the current action has the same rounded frame and inset, and collapses independently. Settings opens from the title bar. The profile editor groups related fields, stacks them at narrow widths and keeps its action buttons below the scrolling form. [Main window](images/barbarian-desktop.png) · [Profile editor](images/barbarian-profile.png)

| Interaction | Result |
| --- | --- |
| Select the profile name | Load its values as the working settings. Use **… → Edit profile** to change them. |
| Click the arrow-and-tray build icon | Execute the selected global mode using the row's saved profile in the active checkout in one click. The profile becomes the current working selection, just as it does when clicking Play, Visual Studio, Copy or the profile menu. For Rebuild and Pack, disclose the checkout-wide cleanup when confirming the operation. |
| Click the play triangle | Play is available when the expected EXE exists under the active checkout's `target/<product>/` folder, including on first launch with an empty build history. The tooltip shows the full path, followed by the local file modification date and time and the age in minutes, refreshed on hover. Clicking Play starts the existing EXE. Worktree maintenance temporarily disables the action in that worktree. |
| Click the Visual Studio icon | Run `bari vs <product>` for the profile's goal and logging level in the selected worktree on every click, including when a solution already exists. Use the normal log, Stop and build/cleanup exclusion rules. On success resolve the solution from that run's worktree and profile. Automatic prefers `target/<product>-withtests.sln`, then `target/<product>.sln`. Explicit variants require the selected file. A profile-specific path under `target` takes precedence. Disable the action if generation is unavailable or the path is invalid. Report a missing output after successful generation. Failed and canceled runs skip the launch. |
| Click the copy icon | Use the global **Settings → General → Command format** selection. CMD is the default for fresh and existing installations. Selecting PowerShell updates all command previews and copy actions, including open log windows. Copy the full plan including switches, shell-specific quoting and conditional test steps. CMD uses the standard command extensions setting with delayed expansion off. Keep Copy available while a build is running and when a profile is unavailable in this checkout. The tooltip names the working folder and any missing requirement. Briefly replace the icon with a check mark after copying. |
| Click the ellipsis | Start with **Launch product** and a separator, followed by **Build**, **Rebuild**, **Clean**, **Pack**, **Generate VS solution**, **Reveal in File Explorer**, **Edit command in CMD/PowerShell**, **Edit profile** and **Delete profile**. Launch product uses the same executable and availability as the Play button. Build, Rebuild and Pack run the chosen operation directly and preserve the header mode. The terminal action opens the existing product output folder in the configured command shell with an editable command for the header mode. Pressing Enter switches to the selected worktree and runs the plan. Reveal selects the saved profile executable in the active worktree and is available whenever that file exists, even before a new build. Generate VS solution and Clean are also available beside the current settings. Confirm the named profile before deletion. Removing a saved profile preserves the current settings and existing runs. New profile starts with the current working values. |

## Suite version and dependency pins

Below the repository picker, show **Suite version** in a selectable read-only text box with a Copy icon. Read the root-level `version` scalar from the active checkout's `suite.yaml`. Copy the complete version text, preserving all segments. The tooltip shows the full manifest path and the key. Switching products leaves the repository version visible. A fresh checkout with no built EXE shows the version immediately. Refresh on repo switch, manifest reload or external edits. If the file cannot be read or the key is missing or invalid, clear the previous value, explain the reason and disable version Copy. Play independently checks for the product EXE.

A pencil button between version Copy and **Pinned versions…** opens the active checkout's `suite.yaml` in the editor Windows associates with the file. Without an association, Windows shows its Open with chooser. The button is disabled when the file is missing. Place **Pinned versions…** next to the pencil. The small dialog belongs to the active checkout and opens even when there is no built EXE. Present **3DCore**, **MathLib** and **GDnTlib** as three labeled, selectable read-only text boxes, each with a Copy button. The MathLib field supports horizontal scrolling and copying the complete token. Read the current working-tree pins from `suite.yaml` on opening. For a family with divergent pins, show **Mixed** with the actual per-variant values available to inspect and copy.

- **Edit** unlocks the three value fields. **Cancel** discards all pending edits. **OK** in view mode closes the dialog. In edit mode, OK validates all changed versions together and writes just those component pins to the active checkout's `suite.yaml`. An unchanged OK closes immediately.
- Validate the requested published identifiers against the version-specific files in the configured binary repository. Check the affected component's regular and Viewer variants even if only one product is selected. An unreachable repository and a missing version or file get distinct localized warnings naming the component, requested version and path.
- If any edited component fails validation, keep the dialog open with the proposed values, highlight the affected row and leave the manifest intact. On success, save all edits together and refresh the displayed pins. The Suite version stays bound to the root `version` key, which a dependency pin edit leaves intact.

## Profiles and working settings

An empty name field in **New profile** or **Edit profile** shows a grey suggestion composed from the product, goal and applicable options, such as test execution, cleanup, logging and the Visual Studio solution variant. The suggestion keeps its grey color when the pointer is outside the field, when hovering and during keyboard focus. It updates as these fields change. Plain **Tab** accepts it and advances focus. Typing a name replaces the suggestion. Clearing a name brings the live suggestion back. **Save** and **Save as** require a name.

A profile contains its display name, product, target goal, logging level, test and cleanup preferences and optional relative paths for the startup EXE and generated solution. The bari path, repository path, branch, theme and language belong to application or session settings. Every saved profile is available in every checkout. The editor reads products, goals and startup declarations from the active checkout. The product and goal dropdowns are sorted alphabetically, ignoring case. A saved value keeps its sorted position and selection, even if it is unavailable in the current checkout. The editor explains unavailable operations. Switching checkouts preserves the saved profile.

The editor updates the command preview and Copy action as the draft changes. **Use settings** loads the draft as the current working settings while preserving saved profiles. **Save** creates or updates the named profile and makes its values current. In Edit profile, **Save as** creates a separate copy. **Cancel** discards the dialog changes. The current-settings row includes the shared **Launch when finished** checkbox and a green **Launch product** button. Play opens the executable for the working settings in the selected worktree whenever it exists and cleanup is idle. Changing the checkbox updates the active product build and the saved preference for future builds. Rebuild and Pack show the cleanup options in the editor and retain those preferences when Build is selected.

Compare effective build and launch settings after loading, editing or restoring them. Ignore the profile name, ID and current run mode. Match the profile's stored test, cleanup and launch settings. Show a slim accent edge and a check on every exact match. Identical configurations with different names may both match. A draft can have zero matches. Closing or hiding the main window preserves the working settings, independently of explicit profile saves.

## Importing CsaBari presets

**Settings → General → Import CsaBari profiles…** discovers versioned `%LOCALAPPDATA%\CsaBari\<version>\settings.xml` files and offers a picker for another copy. The preview lists compatible single-product Build, Rebuild, PackRebuild, VS and Clean presets, the existing-profile count and named reasons for skipped presets. It flags omitted post-build output copies and folder or solution opening actions before import. Standalone Test and Pack, multiple products and automatic build-folder deletion are among the skipped workflows. Import saves the selected profiles together, preserves the active worktree and working settings and leaves the XML untouched. Imported profiles use the global header mode. Repeating an import skips already-added profiles, including ones subsequently renamed or edited. [Import preview](images/barbarian-import.png)

## Suite operations

| Operation | UI rules and examples |
| --- | --- |
| Build | Require a product. Use the checkout's default goal for a new selection. For example, `bari.exe --target debug-x64 build sp-jd`. |
| Viewer | When selecting `sp-viewer`, suggest the corresponding available viewer goal while preserving Debug or Release. For example, use `viewer-release-x64` for a Release Viewer build. Flag an incompatible saved combination before execution. |
| Rebuild | Run bari's rebuild operation. Expose `--soft-clean` and `--keep-references`. Explain that the cleanup step affects the whole checkout, including outputs of other products. |
| Pack | Rebuild, run enabled tests, then run `pack <product>`. Stop the workflow after a failure or cancellation. The build button is disabled with an explanation when the product has no packager for the selected goal. |
| Clean | Run checkout-wide clean without a product argument. Expose the two cleanup switches. |
| Generate VS solution | The utility runs `vs <product>` and passes `--open` before the product when the profile's **Open after generating a solution** checkbox is selected. Bari uses the product's declared tests when generating the solution. The Visual Studio row icon runs generation and then opens the profile's selected solution independently of this checkbox. |
| Run tests after build | Adds `test <product>` after a successful Build or Rebuild, including before packaging in Pack mode, using the same product and goal. For `sp-all`, the generated sequence runs `vs`, `build`, then `test`, with `clean` before `vs` in Rebuild and Pack and `pack` after tests in Pack. The checkbox defaults to off in fresh settings. New profile starts with the current working settings. |
| Logging | Normal has no switch. Verbose uses `-v`, quiet uses `-q`. Put global options before the command. |

For a single startup project, resolve the expected EXE under `target/<product>/`. For multiple startups, offer the available choices. Allow a relative override for a product whose shipped executable differs from its declared startup. Use the same file-existence rule for output from an earlier session, another build tool or another goal. A failed, canceled or running build and an unavailable build configuration have no bearing on Play while the EXE exists. Refresh the action when the checkout or output files change. If the file disappears, show the expected path and update availability. Start the EXE with its containing directory as the working directory. Opening the output folder is also available from the result view.

## Build log windows and color

Each new bari run started while the main window is visible automatically opens a resizable, maximizable **non-modal** log window, including repeated runs of the same profile. **Expand log** opens or focuses the window for the run shown in the compact log. Each open window keeps its original run, with its profile, worktree, start time, command and outcome. Finished windows can stay open for comparison. Closing a log window leaves the run active. Expand log can reopen the latest run with its output intact. [Detached build log](images/barbarian-log.png)

**Open output folder** selects the configured product executable in File Explorer when available. Otherwise it opens the product output folder.

In each Build, Rebuild or Pack log window, **Launch product** becomes available after the run ends if its executable exists. **Launch when finished** starts the product once after all steps succeed. The checkbox defaults to off and remembers the last choice across profiles, worktrees and app restarts. Closing and reopening the log or switching worktrees preserves the pending choice.

Use the same readable monospace output and severity colors in both views. Render `Warning:` and compiler warnings in amber, errors in red, and `Hints:` with its indented lines in a subdued, legible foreground. Routine output uses the normal foreground. Preserve the wording, indentation and blank lines when displaying, searching and copying. A successful process can finish with warnings. Use severity text and theme-aware contrast in Light, Dark and System modes.

Use these log colors on the theme's console background. System mode follows the active Windows appearance. A theme change recolors existing lines as well as incoming output.

| Log element | Dark | Light |
| --- | --- | --- |
| Background | `#252525` | `#FAF9F8` |
| Normal text | `#ECEAE8` | `#242322` |
| Warning | `#EAC36B` (warm yellow) | `#795300` (dark gold) |
| Error | `#FF8982` (coral red) | `#AF2935` (deep red) |
| Hints and continuation details | `#BDB7B1` | `#59544F` |

In both log toolbars, show independent **Errors** and **Warnings** filter checkboxes with totals for this run. Both start unchecked, showing the entire output. Checking one shows that severity, checking both shows their union, and clearing both restores all lines. Keep attached hint blocks and multi-line diagnostic details with their parent. Numeric totals reflect the full run, including fresh output arriving while a filter is active. If there are no matches, show a localized empty state and keep both filters accessible. A run shares its filter settings between its compact and expanded views. Filtering changes only the view. Search and selection Copy use the visible lines.

## Build status and background operation

Show the immutable run context (checkout, profile, product and goal), output, elapsed time and Stop. Allow log search, copy and navigation to the first recognized error. Show the exit code and a terminal outcome. Keep relevant bari diagnostics such as `has cycle` and `no results` visible even if the exit code is zero. Retain the command and context of the run if the user switches checkouts mid-build.

Start at Windows sign-in and Close to notification area are independent preferences. When enabled, sign-in starts a single background instance. Closing the window saves settings and hides it while its build continues. The tray menu offers Open, Stop build and Exit. Explicit exit during an active build offers keeping the app running or stopping the build and exiting.

| Tray state | Indicator |
| --- | --- |
| Idle | Plain app glyph. |
| Running | Activity ring, profile and elapsed time on hover. |
| Succeeded / failed / canceled | Check, exclamation mark or stop symbol. Keep the outcome visible until acknowledged or another run starts. Open a failure directly at the relevant log output. |

Windows build notifications offer All completions, Failures only and Off. The tray icon carries the status in all three modes. Save the active repo, repo history, working settings, bari location, profiles, theme, font level, language, window bounds and log expansion across sessions.

## Appearance and language

The default main window width is 766 device-independent units. Cap it to the monitor work area and left-align both the selected value and the items in every dropdown. Keep toolbar glyphs, row heights and the compact dialogs at their established scale. Restore user-resized window bounds on later launches. Scale row height with the font. At narrow widths truncate secondary text first, retain keyboard-accessible actions and expose the full values on hover or focus.

| Element | Dark | Light |
| --- | --- | --- |
| Window and tinted title bar | Graphite `#252525`, title `#3B302A` | Warm grey `#F3F2F0`, title `#F1E1D5` |
| Surfaces and primary text | `#303030` / `#ECEAE8` | `#FAF9F8` / `#242322` |
| Accent and matching-row fill | Amber orange `#FF994F` / `#473629` | Burnt orange `#A54512` / `#F7E5D6` |

In **Settings → Appearance**, choose **System**, **Light** or **Dark** and select an accent from the swatches or the Windows system color. Orange and Mid are the initial accent and intensity. High and Low adjust the saturation and the tint on selected rows and title bars. The accent colors keyboard focus, the profile match indicator, build activity and primary actions. Play stays green, and the log retains its diagnostic colors. Offer font levels **12, 14, 16 and 18** device-independent units, initially 14. Account for Windows display scaling independently. The main title bar shows the running version beside Barbarian and uses a transparent background for the Settings button. **Background image** offers **None**, **Highlands**, **Sunset** and **Shepherd** as thumbnails, initially Highlands. The picture fills the main window behind a 72% veil in the theme's background color and changes live with the theme. The About page shows its own picture behind a vertical fade that is strongest under the text and the Close button.

Offer **English** (initial default) and **Magyar**. Change the UI language live, including settings, dialogs, tooltips, accessibility names, tray menus and notifications. Keep user profile names, raw build output, product identifiers and copied commands verbatim. Each control and list item has a full-information tooltip. Profile details include repo path, product, goal, command and resolved launch path or the reason it is unavailable.

## Installation and updates

Barbarian 1.0 runs on Windows x64. Install with **Barbarian-win-Setup.exe** to receive stable Velopack updates. **Barbarian-win-Portable.zip** runs without installation. **Settings → Updates** shows the running version and update status, with **Check for updates** and a release notes link. **Settings → About** shows the version, a GitHub link and the bundled MIT license. **Browse licenses** opens a selectable, read-only view of the third-party overview and the license and notice documents shipped with that build. The viewer works offline. An installed copy checks for updates automatically and downloads available updates in the background. **Restart to update** appears in Settings and the tray when the update is ready and both bari runs and cleanup are idle. A deferred update can apply at the next eligible startup. Barbarian preserves saved settings and the foreground or tray launch mode across the restart. If an update fails to apply, Barbarian reports the issue and offers a retry. [Windows release downloads](https://github.com/attixray/Barbarian/releases/latest)

See the [architecture](Architecture.md) and [Windows verification record](Verification.md).
