using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Barbarian.Core;

namespace Barbarian.Desktop;

internal static class PinsDialog
{
    internal static async Task<bool> ShowAsync(Window owner, DesktopUi ui, string worktree, string? goal)
    {
        var title = ui.T("Pinned versions", "Rögzített verziók");
        var service = new PinService();
        var snapshot = await Task.Run(() => service.Read(worktree));
        var dialog = ui.Dialog(owner, title, 620);
        var body = DesktopUi.Vertical(12);
        body.Margin = new Thickness(18);
        body.Children.Add(ui.FullText(snapshot.ManifestPath));
        if (snapshot.Error is { } problem)
        {
            var error = ui.Muted(problem);
            error.Foreground = ui.Error;
            error.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(error);
        }

        var rows = new List<(PinFamilyState State, TextBox Value, TextBlock Error)>();
        var form = ui.Form();
        foreach (var family in snapshot.Families)
        {
            var label = FamilyName(family.Family);
            var original = family.Version ?? (family.IsMixed ? ui.T("Mixed", "Vegyes") : "");
            var details = string.Join(Environment.NewLine, family.Variants.Select(variant => $"{variant.Pack} · {variant.Version}"));
            var value = DesktopUi.Entry(label, original, true);
            ScrollViewer.SetHorizontalScrollBarVisibility(value, ScrollBarVisibility.Auto);
            DesktopUi.Describe(value, label, details.Length == 0 ? family.Error : details);
            var error = ui.Muted(family.Error ?? "");
            error.Foreground = ui.Error;
            error.TextWrapping = TextWrapping.Wrap;
            error.IsVisible = !string.IsNullOrEmpty(family.Error);
            var actions = DesktopUi.Horizontal(5);
            actions.Children.Add(ui.CopyButton(dialog, $"{ui.T("Copy", "Másolás")} {label}",
                () => family.IsMixed && value.IsReadOnly ? details : value.Text));
            if (family.IsMixed)
            {
                var reveal = ui.IconButton("About", ui.T("Show variants", "Változatok megjelenítése"));
                reveal.Click += async (_, _) => await ShowVariants(dialog, ui, label, family);
                actions.Children.Add(reveal);
            }

            var info = DesktopUi.Vertical(3);
            info.Children.Add(value);
            info.Children.Add(error);
            ui.Field(form, label, info, actions);
            rows.Add((family, value, error));
        }

        body.Children.Add(form);
        var diagnostics = DesktopUi.Entry(ui.T("Validation details", "Az ellenőrzés részletei"), readOnly: true);
        diagnostics.TextWrapping = TextWrapping.Wrap;
        diagnostics.AcceptsReturn = true;
        diagnostics.MaxHeight = 150;
        diagnostics.IsVisible = false;
        body.Children.Add(diagnostics);

        var editing = false;
        var busy = false;
        var edit = ui.Button(ui.T("Edit", "Szerkesztés"));
        var cancel = ui.Button(ui.T("Cancel", "Mégse"), () => dialog.Close(false));
        cancel.IsCancel = true;
        var ok = ui.Button(ui.T("OK", "OK"), primary: true);
        ok.IsDefault = true;
        edit.IsEnabled = snapshot.Error is null && rows.Any(row => row.State.Error is null);
        edit.Click += (_, _) =>
        {
            editing = true;
            edit.IsEnabled = false;
            foreach (var (family, value, _) in rows.Where(row => row.State.Error is null))
            {
                if (family.IsMixed)
                {
                    value.Text = "";
                    value.Watermark = ui.T("Mixed", "Vegyes");
                }

                value.IsReadOnly = false;
            }

            rows.FirstOrDefault(row => !row.Value.IsReadOnly).Value?.Focus();
        };

        dialog.Closing += (_, e) => e.Cancel = busy;
        ok.Click += async (_, _) =>
        {
            if (!editing)
            {
                dialog.Close(false);
                return;
            }

            var changes = rows.Where(row => !row.Value.IsReadOnly
                    && !string.Equals(row.Value.Text ?? "", row.State.Version ?? "", StringComparison.Ordinal))
                .ToDictionary(row => row.State.Family, row => row.Value.Text ?? "");
            if (changes.Count == 0)
            {
                dialog.Close(false);
                return;
            }

            busy = true;
            ok.IsEnabled = false;
            cancel.IsEnabled = false;
            foreach (var row in rows.Where(row => row.State.Error is null))
            {
                row.Error.IsVisible = false;
                row.Value.IsReadOnly = true;
                row.Value.ClearValue(TemplatedControl.BorderBrushProperty);
            }

            diagnostics.IsVisible = true;
            diagnostics.Text = ui.T("Checking published binaries…", "A közzétett binárisok ellenőrzése…");
            try
            {
                var architecture = goal?.EndsWith("-x86", StringComparison.OrdinalIgnoreCase) == true ? "x86" : "x64";
                var result = await Task.Run(() => service.Apply(snapshot, changes, ui.Settings.BinaryRepositoryPath, architecture));
                if (result.Success)
                {
                    busy = false;
                    dialog.Close(result.Changed);
                    return;
                }

                var messages = result.Issues.Select(issue => Describe(ui, issue)).ToArray();
                diagnostics.Text = string.Join(Environment.NewLine, messages);
                foreach (var group in result.Issues.Where(issue => issue.Family.HasValue).GroupBy(issue => issue.Family!.Value))
                {
                    var row = rows.Find(row => row.State.Family == group.Key);
                    row.Error.Text = string.Join(Environment.NewLine, group.Select(issue => Explain(ui, issue.Kind)));
                    row.Error.IsVisible = true;
                    row.Value.BorderBrush = ui.Error;
                }
            }
            catch (Exception ex)
            {
                diagnostics.Text = ex.Message;
            }
            finally
            {
                busy = false;
                ok.IsEnabled = true;
                cancel.IsEnabled = true;
                foreach (var row in rows.Where(row => row.State.Error is null))
                    row.Value.IsReadOnly = false;
            }
        };

        body.Children.Add(ui.Footer(edit, cancel, ok));
        dialog.Content = ui.Shell(dialog, title, new ScrollViewer { Content = body });
        return await dialog.ShowDialog<bool>(owner);
    }

    private static Task ShowVariants(Window owner, DesktopUi ui, string family, PinFamilyState state)
    {
        var title = $"{family} · {ui.T("Pinned variants", "Rögzített változatok")}";
        var dialog = ui.Dialog(owner, title, 570);
        var body = DesktopUi.Vertical();
        body.Margin = new Thickness(18);
        var form = ui.Form();
        foreach (var variant in state.Variants)
            ui.Field(form, variant.Pack, DesktopUi.Entry(variant.Pack, variant.Version, true),
                ui.CopyButton(dialog, $"{ui.T("Copy", "Másolás")} {variant.Pack}", () => variant.Version));
        body.Children.Add(form);
        var ok = ui.Button(ui.T("OK", "OK"), dialog.Close, true);
        ok.IsDefault = true;
        ok.IsCancel = true;
        body.Children.Add(ui.Footer(ok));
        dialog.Content = ui.Shell(dialog, title, new ScrollViewer { Content = body });
        return dialog.ShowDialog(owner);
    }

    private static string FamilyName(PinFamily family)
        => family == PinFamily.ThreeDCore ? "3DCore" : family.ToString();

    private static string Describe(DesktopUi ui, PinIssue issue)
        => string.Join(" · ", new[] { issue.Family is { } family ? FamilyName(family) : null,
            issue.Version, Explain(ui, issue.Kind), issue.Path, issue.Detail }.Where(value => !string.IsNullOrEmpty(value)));

    private static string Explain(DesktopUi ui, PinIssueKind kind) => kind switch
    {
        PinIssueKind.ManifestUnavailable => ui.T("The Suite manifest is unavailable.", "A Suite-leírófájl nem érhető el."),
        PinIssueKind.UnsupportedLayout => ui.T("This pin layout is unsupported.", "A rögzített verziók ezen elrendezése nem támogatott."),
        PinIssueKind.MixedVersions => ui.T("The manifest contains mixed pins.", "A leírófájl egymástól eltérő verziókat tartalmaz."),
        PinIssueKind.InvalidVersion => ui.T("Enter a valid version identifier.", "Adjon meg egy érvényes verzióazonosítót."),
        PinIssueKind.RepositoryUnavailable => ui.T("The binary repository is unreachable.", "A bináris fájlok tárolója nem érhető el."),
        PinIssueKind.MissingFile => ui.T("A required binary is missing or empty.", "Egy szükséges bináris fájl hiányzik vagy üres."),
        PinIssueKind.UnexpectedFile => ui.T("The version contains an unexpected file.", "A verzióban egy nem várt fájl található."),
        PinIssueKind.ManifestChanged => ui.T("The manifest changed. Reopen this dialog to reload it.", "A leírófájl megváltozott. Nyissa meg újra ezt az ablakot a frissítéshez."),
        PinIssueKind.WriteFailed => ui.T("The manifest could not be saved.", "A leírófájlt nem sikerült menteni."),
        _ => kind.ToString()
    };
}
