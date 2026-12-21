using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using WinWork.Models;
using WorkOps.Mac.Platform;

namespace WorkOps.Mac.Views;

public sealed class LinkEditorWindow : GlassWindow
{
    public LinkEditorWindow(MacWorkspace workspace, Link? link = null, int? parent = null, LinkType? initialType = null)
    {
        Title = link != null ? "Edit link" : initialType == LinkType.Folder ? "New folder" : "New link";
        Width = 560; Height = 740;
        var name = Ui.Input("A useful name", link?.Name);
        var url = Ui.Input("https://… or /Users/…", link?.Url);
        var type = new ComboBox { ItemsSource = MacLinkOpener.SupportedTypes,
            SelectedItem = link?.Type ?? initialType ?? LinkType.WebUrl, HorizontalAlignment = HorizontalAlignment.Stretch };
        var tags = Ui.Input("work, reading, personal",
            string.Join(", ", link?.LinkTags.Select(t => t.Tag.Name) ?? []));
        var rich = MacWorkspace.IsRichNote(link?.Notes);
        var notes = Ui.Input("Plain text or Markdown", rich ? link?.NotesSearchText : link?.Notes);
        notes.AcceptsReturn = true; notes.TextWrapping = TextWrapping.Wrap; notes.MinHeight = 140;
        notes.IsReadOnly = rich;
        var explanation = rich ? "Windows rich-text note: text preview only. Original formatting is preserved."
            : "Notes stay searchable in both the Mac and Windows apps.";
        var form = Ui.Stack(Ui.Field("Name", name), Ui.Field("Type", type),
            Ui.Field("URL or absolute path", url), Ui.Field("Tags, separated by commas", tags),
            Ui.Field("Note", notes), Ui.Text(explanation, 12, Ui.Muted));
        if (link != null)
        {
            form.Children.Insert(0, Ui.Text("Updated " + WinWork.Core.Utils.ItemTimestampFormatter.Format(link.UpdatedAt), 10, Ui.Muted));
            form.Children.Insert(0, Ui.Text("Created " + WinWork.Core.Utils.ItemTimestampFormatter.Format(link.CreatedAt), 10, Ui.Muted));
        }
        var save = Ui.Button("Save link", () => _ = Run(async () =>
        {
            await workspace.SaveLinkAsync(new(link?.Id ?? 0, parent, name.Text ?? "",
                (LinkType)type.SelectedItem!, url.Text ?? "", notes.Text ?? "", tags.Text ?? ""));
            Close();
        }), true);
        Content = Frame(Title, "Keep the things you use close at hand.", new ScrollViewer { Content = form },
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children =
                { save, Ui.Button("Cancel", Close) } });
    }
}
