# Windows x64 verification

## Barbarian 1.0.8 release

- With a background picture, profile rows and the compact log console showed the picture slightly through their 80% fills in Dark (English) and Light (Hungarian). Text stayed readable. With None they remained opaque.
- With 14 profiles and 12 visible rows, a 1000-pixel window showed exactly 12 rows with a scrollbar. At 670 pixels the list stopped at four whole rows and at 520 pixels at one, each time keeping the expanded build log's toolbar and at least two output lines. With four profiles and eight rows chosen, the list area kept eight rows of space with empty room below the profiles, and the handle dragged to 12, which was saved. The user tried the build with a copy of their own settings before release.
- Retook the dark and light main window screenshots from the 1.0.8 Release build.
- The Release build completed with zero warnings and errors. All 118 automated tests passed, including the extended settings test that clamps stored values above 12.

## Barbarian 1.0.7 release

- Moved the MIT license and third-party licenses to the bottom of the About page so the face in its picture stays visible. Captured the page at the default Settings size in Dark (English) and Light (Hungarian). The heading, license controls and Close button stayed readable while the face and the middle of the picture showed through a lighter veil. The expanded license still scrolls.
- The Release build completed with zero warnings and errors. All 118 automated tests passed.

## Barbarian 1.0.6 release

- Ran the Debug build against a real Suite checkout with isolated settings. Dragging the handle under **Saved profiles** snapped the list from four rows to two and, after a drag of about one and a half rows, to three. Double-clicking showed all four. The handle turned the accent color with its tooltip on hover. `visibleProfiles` was saved and restored after a restart.
- The `suite.yaml` pencil between version Copy and **Pinned versions…** opened the checkout's manifest through the user's `.yaml` association (Notepad, no system-wide association). The file stayed unchanged on disk.
- Switched the background between Highlands and Sunset in Dark and Light. The main window updated live and kept the choice after a restart. Text stayed readable over every picture. Two issues surfaced over the pictures and were fixed: the About page's Close button lost contrast against the bottom of its picture, so the fade now strengthens again behind it, and the compact Build log header kept an opaque band from the solid-background era, so it is now transparent like the rest of its frame. The resize handle now uses the secondary text color because the border color nearly vanished on the light veil.
- Captured the README screenshots from the 1.0.6 Release build with isolated settings and a neutral fixture checkout: the dark main window, the light Hungarian main window, New profile, Settings → Appearance and Settings → About. The log and CsaBari import screenshots are unchanged.
- The Release build completed with zero warnings and errors. All 118 automated tests passed.

## Barbarian 1.0.1 release

- Native pixel checks reproduced the bright resting suggestion in both the New profile and Edit profile dialogs. With the fix, the suggestion rendered as `#929292` in dark mode and `#626262` in light mode, whether the field was idle, hovered or focused. Accepting it with Tab produced regular text and advanced focus to Product.
- Verified that the long profile name, right-aligned product and goal, and five action buttons fit on a single row in the standard 766-DIP window. At a narrower width and font size 18, the name wrapped and its details moved below it. All five action buttons stayed within their row. The name button still loads the profile and exposes its full command in the tooltip.
- The Release build completed with zero warnings and errors. All 114 automated tests passed.

## Barbarian 1.0.0 release

- All 114 automated tests passed on Windows. The Release build completed with zero warnings and errors.
- Captured all seven README screenshots from the final 1.0.0 build. Checked the centered profile heading, left-aligned selector and right-aligned New profile button in both languages and all four font sizes. The title stayed within one pixel of the window center. Verified the log outline at 680 × 611 in expanded and collapsed states.
- Opened the Product and Goal dropdowns in New and Edit with mixed-case, deliberately unsorted manifest entries. Both lists appeared in alphabetical order and retained their selected values. Saved identifiers absent from the checkout appeared at their sorted positions and remained in the command preview.
- Cleared the name of an existing profile in the native editor. Verified the muted product-and-goal suggestion, live changes when changing parameters, plain Tab acceptance and forward navigation, and Shift+Tab navigation without acceptance. Saving the accepted name kept the original profile ID.
- Exercised the native profile VS button with real bari and an isolated Visual Studio handoff recorder. The button was available from an empty target directory, regenerated an existing solution, and resolved the configured solution after a successful run. Failed and canceled generation left a pre-existing solution unopened.
- Verified that an explicitly selected, missing plain solution produced a notice instead of opening the with-tests solution. The generation run was independent of the global Pack selection.

## Build, migration and desktop integration

Tests used Windows 11 x64 (build 26300), .NET SDK 10.0.404, Avalonia 11.3.23, bari 1.0.3.76 and Velopack 1.2.161. The Windows UI ran with isolated settings and disposable worktrees. To repeat the automated suite from the repository root, run `dotnet test Barbarian.slnx -c Release`.

| Area | Observed result |
| --- | --- |
| Build, Rebuild and Pack | Selecting a mode updated the command preview and survived a restart. In Pack mode a passing NUnit test was followed by a real NuGet package. A failing test stopped the run before packaging. The Pack action was disabled for a product without a packager. |
| Visual Studio and Clean utilities | Generated a solution and opened the Clean confirmation while global Pack was unavailable. The selected mode was preserved. Switching worktrees during VS generation handed the launcher the original worktree's solution. |
| Profiles and command copying | Use settings, Save and Save as retained their distinct effects on the draft and profile ID. Edit and Delete worked from the ellipsis. Cancel preserved the profile. Changing the command format to PowerShell updated rows, the editor and an already-open log. Native command round trips covered quotes, spaces and shell metacharacters. |
| CsaBari migration | Previewed six real presets, imported four compatible profiles into isolated settings and displayed the omitted output-copy steps. A second import identified all four duplicates. The source XML hash stayed identical. |
| Worktrees and independent runs | Explorer opened the selected checkout. Play detected an existing product. The log retained its original command and checkout after selection changes. Stop reported cancellation and disabled itself on completion. |
| Cleanup and pins | Cancel preserved a cache marker. Clearing cache preserved target output. When a requested dependency file was missing, the pin editor retained the proposed values and left the manifest byte-identical. With the missing file supplied, only the expected version pins changed. |
| Tray and updates | Closing to the tray kept the isolated instance alive and a second launch reopened it. Earlier upgrade tests through the public feed retained a saved profile, window size and user preferences. The consolidated 1.0.0 release starts a new version baseline. Existing installations at the same or a higher version require a manual install to move to it. |

## Additional acceptance scenarios

Use disposable Suite checkouts for builds, pin writes and cleanup. The detailed scenarios below include further environment-specific checks, including Windows sign-in, actual Visual Studio/SourceGit installations, multiple monitors and network failures.

| Check | Expected observation |
| --- | --- |
| First launch and restore | The first window uses English, System and font level 14. Switch to Magyar, change the font, set working values, collapse the log and close. A fresh process restores the same session and repo history. |
| Two checkouts | Use two checkouts with different product or goal availability. A single saved profile resolves against each selected root, including the tooltip and EXE path. An unavailable row explains the missing data. Copy still works. |
| Save, edit and match | Create, load and edit a profile in the dialog. Use settings without saving, then restore exact equivalent values. The tick returns. Duplicate-equivalent profiles both match. Run another saved row without replacing the draft. |
| Worktree selection | Use a repository with a main checkout and a linked worktree whose path contains a space. Verify branch and detached-HEAD display, selection restore, and unavailable-worktree handling. Switch while a run is open. Suite version, pins, Play and new commands follow the selection, while the existing run keeps its original path. |
| Reveal in File Explorer | Verify the folder icon sits between Worktree and the Git-client icon. Switch to a linked worktree and confirm the Explorer action uses its full path. An unavailable directory disables Reveal. |
| Open in Git UI | Select the main checkout, then a linked worktree with a space in its path. Use SourceGit and verify each opens at the selected root. Switch to a custom executable that records its argument list and working directory. Confirm it receives the exact path and any configured switches. Remove the executable and check the route back to Settings. |
| Open profile solution | Start with an empty target folder. Click the VS button and verify generation precedes the handoff of the selected file. Repeat with an existing solution and with Pack selected on a product without a packager. Exercise plain, with-tests, automatic and override paths. Failure or Stop must suppress the handoff even if an old file exists. Change worktrees during generation and check the original worktree is used. |
| One large window per build | Launch the same profile twice in succession. Verify two independently resizable non-modal windows and distinct output. Use the main window while a log is open. Expand focuses the correct existing window. Close the active log during a run, reopen it and confirm the build and its full output survived. A completed window stays on its own run. |
| Colored bari output | Replay two bari warnings followed by indented Hints, followed by `Build completed.` and zero exit. Both views show two amber warnings, readable hint blocks and a successful outcome. Replay a compiler error and a nonzero exit separately. Switch between Light, Dark and System during the run, check color contrast on existing and new lines, then copy and compare the plain text with the original lines. |
| Diagnostic checkboxes | With the supplied sample, both off shows everything, Warnings shows both warning groups with their hints, and Errors shows an empty state. Add an error with continuation lines and turn both on. Verify the union, full-run totals, live updates and sync on Expand. Clear both to restore the complete original stream. Open another run and verify independent filters. |
| Copy parity | Exercise a path containing a space and an apostrophe in PowerShell. Capture argv from a test executable and compare direct execution with the pasted command in the indicated repo. Check row Copy during a build and editor Copy before saving. |
| Bari operations | Check a normal build, Viewer Release, soft rebuild, clean and VS generation with Open. Compare operation, argument ordering and directory with bari. Only cleanup operations disclose checkout-wide impact. |
| Build lifecycle | Exercise success, a nonzero failure, a diagnostic with zero exit, missing executable and cancellation during child work. Observe one outcome, drained output, elapsed time, exit code if available and usable error navigation. |
| Product launch | Use a single startup, multiple startups, a relative override, a missing EXE and a product with no startup. Verify the launched path and working directory, including after switching repos. |
| Pre-existing or externally built EXE | Start with empty Barbarian history and an existing EXE. Play is enabled immediately and launches that exact file. Repeat after a failed or canceled build, during another build and with a missing profile goal. Delete and recreate the EXE externally while the window is open. Play follows the file. Switch between two checkouts with the same profile and an EXE in only one. |
| Suite manifest version | Open a checkout with no build output and a root `version: 14.0.0.12`. Verify display and clipboard both contain exactly `14.0.0.12`. Select a product built with an older version, then switch profiles. The displayed version still matches the manifest. Edit the key externally, switch to another checkout and exercise an absent or malformed key. Verify refresh and clearing of stale values. |
| View and copy pins | Open Pinned versions in a fresh checkout with no product built. Copy all three full tokens, including a long MathLib version. Confirm view-mode OK and edit-mode Cancel leave the manifest byte-identical. Inspect mixed versions without silently choosing one. |
| Apply a pin change | Use a disposable manifest and binary repository. Edit one family, then two together. Verify the exact version-segment diff across normal and Viewer references, including Filter for 3DCore. Check that MathLib.XTRA, comments, unrelated local edits and encoding survive. Reopen to read the saved values. |
| Missing pins and write conflicts | Try an incomplete 3DCore pack, an absent GDnTlib XML, an unversioned MathLib fallback and a disconnected share. Combine a valid change with an invalid one. Each failure leaves all pins intact and identifies the failing item. Change the manifest externally while the dialog is open and verify the external change survives. |
| Background and notification area | Close to tray during a build. Reopen without starting another process. Exercise success, failure and cancellation badges, tooltips, optional toasts and the active-build Exit choice. Verify sign-in with autostart on and off. |
| Background cleanup | In a disposable checkout, clear cache and then target independently. Check the confirmation path, responsive UI, worktree scope, clear status and absence of partial live output. Repeat an already completed clear. Try a competing build and an explicit exit during cleanup. |
| Compact appearance | Check the 766-DIP main window on first launch, on a smaller display and after restoring saved bounds. Verify that the five row actions remain usable. At 100% and 150% Windows scaling, test all four font sizes in English and Hungarian. Check keyboard navigation, disabled-item explanations and full paths. Compare Dark, Light and a live System change, including the title bars. |
| Update in place | Install release A, save profiles and start a build. Download B while the window is hidden. Also start a second copy while B is pending. The running build finishes once. Apply B, check the installed version, restart mode, profiles and settings. Repeat with a deferred update and with an unavailable feed. |
