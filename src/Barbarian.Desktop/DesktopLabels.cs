using Barbarian.Core;

namespace Barbarian.Desktop;

internal static class DesktopLabels
{
    internal static string Operation(DesktopUi ui, BariOperation operation) => operation switch
    {
        BariOperation.Build => ui.T("Build", "Build"),
        BariOperation.Rebuild => ui.T("Rebuild", "Újraépítés"),
        BariOperation.Pack => ui.T("Pack", "Csomagolás"),
        BariOperation.Clean => ui.T("Clean", "Tisztítás"),
        BariOperation.GenerateSolution => ui.T("Generate VS solution", "VS-megoldás létrehozása"),
        _ => operation.ToString()
    };

    internal static string Logging(DesktopUi ui, BariLogging logging) => logging switch
    {
        BariLogging.Normal => ui.T("Normal", "Normál"),
        BariLogging.Verbose => ui.T("Verbose", "Részletes"),
        BariLogging.Quiet => ui.T("Quiet", "Csendes"),
        _ => logging.ToString()
    };

    internal static string BuildIssueText(DesktopUi ui, BuildIssue issue) => issue switch
    {
        BuildIssue.None => "",
        BuildIssue.MissingWorktree => ui.T("Select an available worktree.", "Válasszon egy elérhető munkafát."),
        BuildIssue.MissingBari => ui.T("Locate bari.exe in Settings → External tools.", "Keresse meg a bari.exe fájlt a Beállítások → Külső eszközök alatt."),
        BuildIssue.MissingManifest => ui.T("The Suite manifest is unavailable.", "A Suite-leírófájl nem érhető el."),
        BuildIssue.MissingProduct => ui.T("This product is unavailable in the selected checkout.", "Ez a termék nem érhető el a kiválasztott munkafában."),
        BuildIssue.MissingGoal => ui.T("This goal is unavailable in the selected checkout.", "Ez a buildcél nem érhető el a kiválasztott munkafában."),
        BuildIssue.MissingPackager => ui.T("This product has no packager for the selected goal in this worktree.",
            "A termékhez ezen a munkafán és buildcélon nincs beállított csomagoló."),
        BuildIssue.IncompatibleViewerGoal => ui.T("Choose a Viewer goal for sp-viewer.", "Az sp-viewer termékhez válasszon Viewer buildcélt."),
        _ => issue.ToString()
    };

    internal static string LaunchIssueText(DesktopUi ui, LaunchIssue issue) => issue switch
    {
        LaunchIssue.None => "",
        LaunchIssue.MissingWorktree => BuildIssueText(ui, BuildIssue.MissingWorktree),
        LaunchIssue.MissingProduct => BuildIssueText(ui, BuildIssue.MissingProduct),
        LaunchIssue.NoStartup => ui.T("The product has no startup project. Set an executable in the profile.", "A termékhez nincs indítóprojekt. Állítson be egy futtatható fájlt a profilban."),
        LaunchIssue.MultipleStartups => ui.T("Select a startup executable in the profile.", "Válasszon indítóprogramot a profilban."),
        LaunchIssue.InvalidPath => ui.T("Choose a relative path inside the expected target folder.", "Válasszon relatív útvonalat a megfelelő target mappán belül."),
        LaunchIssue.FileMissing => ui.T("The expected file does not exist.", "A várt fájl nem létezik."),
        LaunchIssue.ToolMissing => ui.T("Locate the executable in Settings → External tools.", "Keresse meg a futtatható fájlt a Beállítások → Külső eszközök alatt."),
        _ => issue.ToString()
    };

    internal static string Worktree(DesktopUi ui, GitWorktree tree)
    {
        var revision = tree.IsDetached ? $"{ui.T("Detached", "Leválasztva")} {tree.Revision}" : tree.Revision;
        var name = string.IsNullOrEmpty(revision) ? tree.FolderName : $"{revision} · {tree.FolderName}";
        return tree.IsAvailable ? name : $"{name} · {ui.T("Unavailable", "Nem érhető el")}";
    }
}
