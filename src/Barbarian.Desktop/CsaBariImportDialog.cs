using System.Xml;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Barbarian.Core;

namespace Barbarian.Desktop;

internal static class CsaBariImportDialog
{
    internal static async Task ShowAsync(Window parent, MainWindow main, DesktopUi ui)
    {
        var title = ui.T("Import CsaBari profiles", "CsaBari-profilok importálása");
        var dialog = ui.Dialog(parent, title, 620, true);
        var sourceLabel = ui.T("CsaBari settings file", "CsaBari-beállításfájl");
        var source = DesktopUi.Entry(sourceLabel, readOnly: true);
        var browse = ui.Button(ui.T("Browse…", "Tallózás…"));
        var sourceRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6, Children = { source } };
        DesktopUi.Add(sourceRow, browse, 0, 1);
        var top = DesktopUi.Vertical(5);
        top.Margin = new Thickness(14, 12, 14, 8);
        top.Children.Add(ui.Muted(sourceLabel));
        top.Children.Add(sourceRow);
        var destination = ui.Muted(ui.T("Imported profiles use the worktree selected in Barbarian.",
            "Az importált profilok a Barbarianban kiválasztott munkafán futnak."));
        destination.TextWrapping = TextWrapping.Wrap;
        top.Children.Add(destination);
        var summary = ui.Text("");
        summary.TextWrapping = TextWrapping.Wrap;
        top.Children.Add(summary);

        var rows = DesktopUi.Vertical(7);
        rows.Margin = new Thickness(14, 4);
        var choices = new List<(CheckBox Box, BuildProfile Profile)>();
        var cancel = ui.Button(ui.T("Cancel", "Mégse"), dialog.Close);
        cancel.IsCancel = true;
        var import = ui.Button(ui.T("Import", "Importálás"), primary: true);
        import.IsEnabled = false;
        var footer = ui.Footer(cancel, import);
        footer.Margin = new Thickness(12, 8);
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        layout.Children.Add(top);
        DesktopUi.Add(layout, new ScrollViewer
        {
            Content = rows, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        }, 1);
        DesktopUi.Add(layout, footer, 2);
        dialog.Content = ui.Shell(dialog, title, layout, resizable: true);

        browse.Click += async (_, _) =>
        {
            var path = await ui.PickFile(dialog, sourceLabel, "*.xml", Path.GetDirectoryName(source.Text));
            if (path is not null)
                await Preview(path);
        };
        dialog.Opened += async (_, _) =>
        {
            try
            {
                var path = FindSettings();
                if (path is null)
                    summary.Text = ui.T("Browse to a CsaBari settings.xml file.", "Válasszon egy CsaBari settings.xml fájlt.");
                else
                    await Preview(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                summary.Text = ex.Message;
            }
        };
        import.Click += (_, _) =>
        {
            try
            {
                var count = main.AddImportedProfiles(choices.Where(item => item.Box.IsChecked == true).Select(item => item.Profile));
                dialog.Close(count);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                summary.Text = ui.T("Could not save profiles. ", "A profilok mentése sikertelen. ") + ex.Message;
            }
        };
        var imported = await dialog.ShowDialog<int>(parent);
        if (imported > 0)
            await ui.Notice(parent, title, ui.T($"Imported profiles: {imported}.", $"Importált profilok: {imported}."));

        async Task Preview(string path)
        {
            browse.IsEnabled = false;
            import.IsEnabled = false;
            rows.Children.Clear();
            choices.Clear();
            source.Text = path;
            DesktopUi.Describe(source, sourceLabel, path);
            summary.Text = ui.T("Reading presets…", "Profilok beolvasása…");
            try
            {
                var existing = main.Settings.Profiles.ToArray();
                var result = await Task.Run(() => CsaBariProfileImporter.Import(path, existing));
                summary.Text = ui.T($"Available: {result.Profiles.Count}   ·   Already saved: {result.DuplicateCount}   ·   Skipped: {result.SkippedProfiles.Count}",
                    $"Elérhető: {result.Profiles.Count}   ·   Már mentve: {result.DuplicateCount}   ·   Kihagyva: {result.SkippedProfiles.Count}");
                foreach (var profile in result.Profiles)
                {
                    var box = DesktopUi.Check(profile.Name, true);
                    var settings = profile.Settings;
                    var detail = string.Join(" · ", new[] { settings.Product, settings.Goal }.Where(value => !string.IsNullOrWhiteSpace(value)));
                    DesktopUi.Describe(box, profile.Name, detail);
                    choices.Add((box, profile));
                    box.IsCheckedChanged += (_, _) => UpdateSelection();
                    rows.Children.Add(box);
                    AddDetail(detail, ui.Secondary);
                    foreach (var warning in result.Warnings.Where(item => item.ProfileName == profile.Name))
                        AddDetail(Warning(ui, warning.Reason), ui.Warning);
                }
                foreach (var skip in result.SkippedProfiles)
                {
                    var mode = string.IsNullOrEmpty(skip.BuildMode) ? "" : $" ({skip.BuildMode})";
                    AddDetail($"{skip.ProfileName}{mode} — {Reason(ui, skip.Reason)}", ui.Warning);
                }
                UpdateSelection();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException or InvalidDataException)
            {
                summary.Text = ui.T("Could not read the CsaBari file. ", "A CsaBari-fájl beolvasása sikertelen. ") + ex.Message;
            }
            finally
            {
                browse.IsEnabled = true;
            }
        }

        void UpdateSelection()
        {
            var count = choices.Count(item => item.Box.IsChecked == true);
            var label = ui.T($"Import ({count})", $"Importálás ({count})");
            import.Content = label;
            DesktopUi.Describe(import, label);
            import.IsEnabled = count > 0;
        }

        void AddDetail(string text, IBrush color)
        {
            var detail = ui.Text(text);
            detail.Foreground = color;
            detail.TextWrapping = TextWrapping.Wrap;
            rows.Children.Add(detail);
        }
    }

    private static string? FindSettings()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CsaBari");
        if (!Directory.Exists(folder))
            return null;
        return Directory.EnumerateDirectories(folder)
            .Select(dir => (File: Path.Combine(dir, "settings.xml"), Version: Version.TryParse(Path.GetFileName(dir), out var version) ? version : null))
            .Where(item => item.Version?.Major == 2 && File.Exists(item.File))
            .OrderByDescending(item => item.Version)
            .Select(item => item.File)
            .FirstOrDefault();
    }

    private static string Warning(DesktopUi ui, CsaBariProfileWarningReason reason) => reason switch
    {
        CsaBariProfileWarningReason.OutputCopy => ui.T("The CsaBari output copy step is omitted.", "A CsaBari kimeneti fájlmásolási lépése kimarad."),
        CsaBariProfileWarningReason.OpenFolder => ui.T("The post-build folder opening step is omitted.", "A build utáni mappamegnyitás kimarad."),
        _ => ui.T("The post-build solution opening step is omitted.", "A build utáni megoldásmegnyitás kimarad.")
    };

    private static string Reason(DesktopUi ui, CsaBariProfileSkipReason reason) => reason switch
    {
        CsaBariProfileSkipReason.UnsupportedOperation => ui.T("Unsupported CsaBari operation.", "Nem támogatott CsaBari-művelet."),
        CsaBariProfileSkipReason.MultipleProducts => ui.T("This preset runs multiple products.", "Ez a profil több terméken dolgozik."),
        CsaBariProfileSkipReason.DeleteBuildFolders => ui.T("This preset deletes build folders before running.", "Ez a profil indulás előtt törli a buildmappákat."),
        _ => ui.T("The preset has invalid or incomplete settings.", "A profil beállításai hibásak vagy hiányosak.")
    };
}
