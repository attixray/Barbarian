using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Barbarian.Desktop;

internal static class AboutPage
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

    internal static Control Create(Window owner, DesktopUi ui, string version)
    {
        var body = DesktopUi.Vertical(12);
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

        body.Children.Add(RepositoryLink(ui));

        using var stream = typeof(AboutPage).Assembly.GetManifestResourceStream("Barbarian.License")!;
        using var reader = new StreamReader(stream);
        var license = new SelectableTextBlock { Text = reader.ReadToEnd(), TextWrapping = TextWrapping.Wrap };
        var licenseTitle = ui.T("MIT License", "MIT-licenc");
        var terms = new Expander
        {
            Header = licenseTitle, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = license
        };
        DesktopUi.Describe(terms, licenseTitle, ui.T("Read the license included with this copy.", "A mellékelt licencszöveg megjelenítése."));
        var legal = DesktopUi.Vertical(12);
        legal.Children.Add(terms);

        var thirdPartyTitle = ui.T("Third-party licenses", "Külső összetevők licencei");
        var browse = ui.Button(ui.T("Browse licenses", "Licencek böngészése"));
        DesktopUi.Describe(browse, browse.Content!.ToString()!, thirdPartyTitle);
        browse.Click += async (_, _) => await LicenseBrowser.ShowAsync(owner, ui);
        var thirdParty = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
        thirdParty.Children.Add(ui.Text(thirdPartyTitle));
        DesktopUi.Add(thirdParty, browse, 0, 1);
        legal.Children.Add(thirdParty);

        // Keep the licenses at the bottom so the picture behind the page stays visible between the two groups.
        var page = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 12, Children = { body } };
        DesktopUi.Add(page, legal, 2);
        page.AttachedToVisualTree += (_, _) =>
        {
            if (page.FindAncestorOfType<ScrollViewer>() is not { } scroll)
                return;
            void Fit() => page.MinHeight = Math.Max(0, scroll.Viewport.Height - scroll.Padding.Top - scroll.Padding.Bottom);
            scroll.PropertyChanged += (_, e) => { if (e.Property == ScrollViewer.ViewportProperty) Fit(); };
            Fit();
        };
        return page;
    }
}
