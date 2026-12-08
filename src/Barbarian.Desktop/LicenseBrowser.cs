using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Barbarian.Desktop;

internal static partial class LicenseBrowser
{
    private sealed record Document(string Path, string Caption);

    internal static async Task ShowAsync(Window owner, DesktopUi ui)
    {
        var title = ui.T("Third-party licenses", "Külső összetevők licencei");
        List<Document> documents;
        try
        {
            var overview = ui.T("Third-party overview", "Külső összetevők áttekintése");
            documents = await Task.Run(() => FindDocuments(AppContext.BaseDirectory, overview));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (owner.IsVisible)
                await ui.Notice(owner, title, ui.T("The license folder could not be opened.",
                    "A licencmappa nem nyitható meg."));
            return;
        }

        if (!owner.IsVisible)
            return;
        if (documents.Count == 0)
        {
            await ui.Notice(owner, title, ui.T("This copy does not include third-party license documents.",
                "Ez a példány nem tartalmaz külső licencdokumentumokat."));
            return;
        }

        var dialog = ui.Dialog(owner, title, 750, resizable: true);
        dialog.SizeToContent = SizeToContent.Manual;
        dialog.Height = Math.Min(540, dialog.MaxHeight);
        dialog.MinHeight = 330;

        var label = ui.T("License document", "Licencdokumentum");
        var chooser = ui.Choice(label, documents, documents[0], document => document.Caption, document => document.Caption);
        chooser.MaxDropDownHeight = 340;
        var licenseFont = new FontFamily("Cascadia Mono, Consolas, monospace");
        var viewer = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap
        };
        ScrollViewer.SetVerticalScrollBarVisibility(viewer, ScrollBarVisibility.Auto);
        DesktopUi.Describe(viewer, ui.T("License text", "Licencszöveg"));

        var close = ui.Button(ui.T("Close", "Bezárás"), dialog.Close);
        close.IsCancel = true;
        var selection = DesktopUi.Vertical(4);
        selection.Children.Add(ui.Text(label));
        selection.Children.Add(chooser);
        var layout = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            RowSpacing = 10,
            Margin = new Thickness(18),
            Children = { selection }
        };
        DesktopUi.Add(layout, viewer, 1);
        DesktopUi.Add(layout, ui.Footer(close), 2);
        dialog.Content = ui.Shell(dialog, title, layout, resizable: true);

        var request = 0;
        async Task ReadAsync()
        {
            var revision = ++request;
            var document = DesktopUi.Value(chooser, documents[0]);
            var isOverview = Path.GetFileName(document.Path) == "ThirdParty.md";
            viewer.FontFamily = isOverview ? FontFamily.Default : licenseFont;
            viewer.Text = ui.T("Loading license…", "Licenc betöltése…");
            string text;
            try
            {
                text = await File.ReadAllTextAsync(document.Path);
                if (isOverview)
                    text = FormatOverview(text);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                text = ui.T("This license document could not be read.", "Ez a licencdokumentum nem olvasható.");
            }

            if (revision == request)
            {
                viewer.Text = text;
                viewer.CaretIndex = viewer.SelectionStart = viewer.SelectionEnd = 0;
                viewer.ScrollToLine(0);
            }
        }

        dialog.Opened += async (_, _) => await ReadAsync();
        chooser.SelectionChanged += async (_, _) => await ReadAsync();
        dialog.Closed += (_, _) => request++;
        await dialog.ShowDialog(owner);
    }

    private static string FormatOverview(string markdown)
    {
        var overview = new StringBuilder();
        var text = OverviewLink().Replace(markdown, "$1 ($2)").Replace("`", "", StringComparison.Ordinal);
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.StartsWith('|') && line.Trim('|').Split('|', StringSplitOptions.TrimEntries)
                is [var component, var purpose, var notices])
            {
                if (component is "Component" or "---")
                    continue;
                overview.AppendLine($"• {component}")
                    .AppendLine($"  {purpose}")
                    .AppendLine($"  {notices}")
                    .AppendLine();
            }
            else
            {
                overview.AppendLine(line.StartsWith('#') ? line.TrimStart('#', ' ') : line);
            }
        }

        return overview.ToString().TrimEnd();
    }

    [GeneratedRegex(@"\[([^\]\r\n]+)\]\(([^)\r\n]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex OverviewLink();

    private static List<Document> FindDocuments(string baseDirectory, string overviewCaption)
    {
        var documents = new List<Document>();
        var overview = Path.Combine(baseDirectory, "ThirdParty.md");
        if (File.Exists(overview))
            documents.Add(new Document(overview, overviewCaption));

        var folder = Path.Combine(baseDirectory, "licenses");
        if (Directory.Exists(folder))
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
            documents.AddRange(Directory.EnumerateFiles(folder, "*", options)
                .Select(path => new Document(path, Path.GetRelativePath(folder, path).Replace('\\', '/')))
                .OrderBy(document => document.Caption, StringComparer.OrdinalIgnoreCase));
        }

        return documents;
    }
}
