using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Barbarian.Desktop;

internal static class AboutDialog
{
    internal static HyperlinkButton RepositoryLink(DesktopUi ui)
    {
        var link = new HyperlinkButton
        {
            Content = "GitHub", NavigateUri = new Uri(WindowsServices.RepositoryUrl),
            Padding = new Thickness(7, 4), VerticalAlignment = VerticalAlignment.Center
        };
        DesktopUi.Describe(link, "GitHub", ui.T("Open the Barbarian repository", "A Barbarian tároló megnyitása") + "\n" + WindowsServices.RepositoryUrl);
        return link;
    }

    internal static Task ShowAsync(Window owner, DesktopUi ui, string version)
    {
        var title = ui.T("About Barbarian", "A Barbarian névjegye");
        var dialog = ui.Dialog(owner, title, 470);
        var body = DesktopUi.Vertical(12);
        body.Margin = new Thickness(18);
        var heading = DesktopUi.Horizontal(15);
        heading.Children.Add(DesktopUi.Icon("Brand", ui.Accent, 40));
        var product = DesktopUi.Vertical(2);
        product.Children.Add(ui.Text("Barbarian", 23, FontWeight.SemiBold));
        product.Children.Add(ui.Muted(ui.T($"Version {version}", $"{version} verzió")));
        heading.Children.Add(product);
        body.Children.Add(heading);
        var description = ui.Text(ui.T("A Windows desktop companion for building Suite products with bari.",
            "Windows-alkalmazás Suite-termékek bari-val történő buildeléséhez."));
        description.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(description);

        using var stream = typeof(AboutDialog).Assembly.GetManifestResourceStream("Barbarian.License")!;
        using var reader = new StreamReader(stream);
        var license = new SelectableTextBlock { Text = reader.ReadToEnd(), TextWrapping = TextWrapping.Wrap };
        var licenseTitle = ui.T("MIT License", "MIT-licenc");
        var terms = new Expander
        {
            Header = licenseTitle, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = license
        };
        DesktopUi.Describe(terms, licenseTitle, ui.T("Read the license included with this copy.", "A mellékelt licencszöveg megjelenítése."));
        body.Children.Add(terms);
        var close = ui.Button(ui.T("Close", "Bezárás"), dialog.Close);
        close.IsCancel = true;
        close.IsDefault = true;
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        layout.Children.Add(new ScrollViewer { Content = body });
        var footer = ui.Footer(close);
        footer.Margin = new Thickness(12, 4, 12, 10);
        DesktopUi.Add(layout, footer, 1);
        dialog.Content = ui.Shell(dialog, title, layout);
        return dialog.ShowDialog(owner);
    }
}
