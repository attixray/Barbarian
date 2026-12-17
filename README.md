# Barbarian

Barbarian is a Windows desktop app for building Suite products with [bari](https://github.com/p5ych08illy/bari). Choose a Git worktree and run a saved build profile. The same row can launch an existing product EXE or regenerate the product solution and open it in Visual Studio.

**[Download the Windows x64 installer](https://github.com/attixray/Barbarian/releases/latest/download/Barbarian-win-Setup.exe)** · [Portable ZIP](https://github.com/attixray/Barbarian/releases/latest/download/Barbarian-win-Portable.zip) · [Release notes](https://github.com/attixray/Barbarian/releases/latest)

![Barbarian 1.0.8 in dark mode over the Highlands background, with translucent profile rows and build log, four saved profiles in a three-row list, the resize handle below it and the suite.yaml pencil](docs/images/barbarian-desktop.png)

## First build

1. Select **Browse** and choose the checkout containing `suite.yaml`. Pick the branch in **Worktree**. The folder button opens it in Explorer, and the branch button opens it in your Git client.
2. Open **Settings → External tools** and locate your existing `bari.exe` if needed. SourceGit is the default Git client. A custom client can receive the selected directory through `{worktree}`.
3. Select **New profile** and choose a product and build goal from the alphabetically sorted lists. An empty name field suggests a title when you create a profile or clear an existing name while editing. Press **Tab** to accept it or enter your own name. Select **Save**. Choose **Build**, **Rebuild** or **Pack** in the **Saved profiles** header, then click the build icon beside the profile. The selector only changes the mode and remembers it across restarts.
4. To run tests after a successful build, select **Run tests after build**. **Solution to open** independently controls whether the Visual Studio button opens a solution with or without test projects.

![New profile with a suggested name, separate test options and a CMD preview](docs/images/barbarian-profile.png)

## Working with profiles

| Action | What it does |
| --- | --- |
| Select a profile name | Loads its settings. The product and goal align to the right beside the action buttons. On narrow rows they move below the name. Hover over the name for the full command. A tick and orange edge mark every profile that matches the current settings. Profiles follow the selected worktree. |
| Package a product | Select **Pack** and click the build icon. Barbarian rebuilds the product, runs any enabled tests, then calls `bari pack`. If a step fails or is stopped, subsequent steps do not run. The build icon's tooltip explains when the product has no packager for its goal. |
| Play | Launches the existing product EXE under `target`, including one built outside Barbarian. |
| Open in Visual Studio | Runs `bari vs` for the profile's product and goal in the selected worktree. After successful generation, Barbarian opens the selected solution (automatic, with tests, plain or an explicit path). This also works before the first `.sln` exists. For a product with declared tests, bari may generate only the `-withtests.sln` variant. An explicitly selected plain solution must exist under `target`. |
| Copy a command | Choose **Settings → General → Command format** once. All command previews and copy buttons use that shell. **Command Prompt (CMD)** is the default and **PowerShell** is also available. The editor and row follow the selected run mode. A log keeps its original run's command. Paste in the selected worktree. |
| Edit or delete a profile | Open **…** at the end of its row. **Generate VS solution** and **Clean** are one-off actions. **Edit profile** opens the editor. **Delete profile** asks you to confirm the profile name. |
| Inspect or stop a build | Each run opens a separate log. Filter errors and warnings, search, copy output or select **Stop build**. Previous logs stay available until closed. |
| Resize the profile list | Drag the handle under **Saved profiles** to choose how many profiles, up to 12, are visible before the list scrolls. The list snaps to whole rows and remembers the count. Double-click the handle to show every profile. In a short window the list shows fewer rows and scrolls, so the expanded build log keeps at least two lines. |
| Edit `suite.yaml` | The pencil beside **Suite version** opens the worktree's `suite.yaml` in the default editor for `.yaml` files. Without one, Windows asks which app to use. |
| Inspect Suite versions | Copy the version read from `suite.yaml` or open **Pinned versions** for 3DCore, MathLib and GDnTlib. Edited pins are checked against the configured binary repository before saving. |
| Clear generated files | The broom beside **Worktree** clears the selected checkout's cache or target in the background after you confirm the folder. |

## Import from CsaBari 2.1

Open **Settings → General → Import CsaBari profiles…**. Barbarian finds the latest CsaBari 2.x `settings.xml` in your Windows user profile, or you can browse to a backup. Review the list, select the profiles you want and click **Import**. Imported profiles use the current Barbarian worktree.

The preview imports product and goal settings from compatible single-product Build, Rebuild, PackRebuild, solution and clean presets. Choose the run mode in the header after importing. It flags CsaBari post-build file copies and folder or solution opening steps that cannot carry over. It lists unsupported workflows, including standalone Test, standalone Pack and automatic build-folder deletion, separately. Repeating an import skips profiles already added. The source XML stays untouched.

![CsaBari import preview with two sample profiles, an omitted output copy and an unsupported packaging preset](docs/images/barbarian-import.png)

## Appearance and updates

Choose English or Hungarian in **Settings → General**. **Settings → Appearance** controls the theme, accent color, color intensity, font size and the main window's background image: **Highlands** (the default), **Sunset**, **Shepherd** or **None**. A veil in the theme's background color keeps text readable over the picture, and the profile rows and compact build log let it show through slightly. The **About** page has its own picture, faded behind the text and the Close button. Barbarian remembers the last checkout and settings. Optional sign-in startup and close-to-tray keep build status visible in the Windows notification area.

Installed copies receive Velopack updates from GitHub Releases. Open **Settings → Updates** to check manually or read release notes. A pending update can restart the app once the build or cleanup finishes. **Settings → About** shows the running version and links to GitHub. The MIT license and the **Browse licenses** viewer for bundled third-party notices work offline.

<details>
<summary>More screenshots</summary>

**Light theme, Hungarian**

![Main window in the light theme with Hungarian controls over the Highlands background](docs/images/barbarian-main.png)

**Detached log**

![A build and test run with its CMD command, output filters and search](docs/images/barbarian-log.png)

**Settings and About**

![Settings → Appearance with the theme, accent, intensity, font size and background image choices](docs/images/barbarian-settings.png)

![Settings → About with the running version, GitHub link, MIT license and Browse licenses over its background picture](docs/images/barbarian-about.png)

</details>

## Build from source

Use the .NET 10 SDK on Windows x64. Run these commands from the repository root to build, test and launch the Avalonia app.

```powershell
dotnet build Barbarian.slnx -c Release
dotnet test Barbarian.slnx -c Release --no-build
dotnet run --project src/Barbarian.Desktop
```

Use PowerShell 7 to build the self-contained Windows installer and update feed.

```powershell
./scripts/Pack.ps1 -Version 1.0.8
```

The installer, portable ZIP and Velopack packages are written to `artifacts/releases`.

[Documentation](docs/README.md) · [Specification](docs/Specification.md) · [Architecture](docs/Architecture.md) · [Windows verification](docs/Verification.md) · [MIT license](LICENSE) · [Third-party notices](docs/ThirdParty.md)
