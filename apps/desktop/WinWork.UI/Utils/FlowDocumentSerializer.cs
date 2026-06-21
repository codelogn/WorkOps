using System.IO;
using System.Windows;
using System.Windows.Documents;

namespace WinWork.UI.Utils;

/// <summary>
/// Shared FlowDocument &lt;-&gt; Base64 XamlPackage serialization, used by both the Notes and
/// Sticky Note rich-text editors so the format/logic lives in exactly one place.
/// </summary>
public static class FlowDocumentSerializer
{
    public static string SerializeToXaml(FlowDocument doc)
    {
        var range = new TextRange(doc.ContentStart, doc.ContentEnd);
        using var ms = new MemoryStream();
        range.Save(ms, DataFormats.XamlPackage);
        return System.Convert.ToBase64String(ms.ToArray());
    }

    public static FlowDocument? DeserializeFromXaml(string? base64)
    {
        if (string.IsNullOrEmpty(base64)) return null;
        try
        {
            var bytes = System.Convert.FromBase64String(base64);
            using var ms = new MemoryStream(bytes);
            var doc = new FlowDocument();
            var range = new TextRange(doc.ContentStart, doc.ContentEnd);
            range.Load(ms, DataFormats.XamlPackage);
            return doc;
        }
        catch
        {
            return null;
        }
    }
}
