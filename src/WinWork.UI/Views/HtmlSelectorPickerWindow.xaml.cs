using System;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;

namespace WinWork.UI.Views;

public partial class HtmlSelectorPickerWindow : Window
{
    private readonly string _url;

    public string? SelectedTag { get; private set; }
    public string? SelectedAttribute { get; private set; }
    public string? SelectedAttributeValue { get; private set; }

    public HtmlSelectorPickerWindow(string url)
    {
        InitializeComponent();
        _url = url;
        TitleText.Text = $"Pick Element — {url}";

        Loaded += async (s, e) =>
        {
            await WebView.EnsureCoreWebView2Async(null);

            WebView.CoreWebView2.NavigationCompleted += async (sender, args) =>
            {
                if (args.IsSuccess)
                    await InjectPickerScript();
            };

            WebView.CoreWebView2.WebMessageReceived += (sender, args) =>
            {
                try
                {
                    var json = JsonDocument.Parse(args.WebMessageAsJson);
                    var root = json.RootElement;

                    var tag = root.GetProperty("tag").GetString();
                    var attr = root.TryGetProperty("attribute", out var a) ? a.GetString() : null;
                    var attrVal = root.TryGetProperty("attributeValue", out var av) ? av.GetString() : null;
                    var preview = root.TryGetProperty("textPreview", out var tp) ? tp.GetString() : "";

                    SelectedTag = tag;
                    SelectedAttribute = string.IsNullOrEmpty(attr) ? null : attr;
                    SelectedAttributeValue = string.IsNullOrEmpty(attrVal) ? null : attrVal;

                    var display = $"<{tag}>";
                    if (!string.IsNullOrEmpty(attr))
                        display += $" {attr}=\"{attrVal}\"";
                    if (!string.IsNullOrEmpty(preview))
                        display += $"  —  \"{preview}\"";

                    ElementInfoText.Text = display;
                    SelectButton.IsEnabled = true;
                }
                catch { }
            };

            WebView.CoreWebView2.Navigate(_url);
        };
    }

    private async System.Threading.Tasks.Task InjectPickerScript()
    {
        const string script = @"
(function() {
    if (window.__winworkPickerActive) return;
    window.__winworkPickerActive = true;

    var overlay = document.createElement('div');
    overlay.id = '__winwork_overlay';
    overlay.style.cssText = 'position:fixed;pointer-events:none;border:2px solid #0078D4;background:rgba(0,120,212,0.08);z-index:2147483647;display:none;transition:all 0.05s;';
    document.body.appendChild(overlay);

    var tooltip = document.createElement('div');
    tooltip.id = '__winwork_tooltip';
    tooltip.style.cssText = 'position:fixed;z-index:2147483647;background:#1E1E1E;color:#CCC;font:12px monospace;padding:4px 8px;border-radius:4px;pointer-events:none;display:none;white-space:nowrap;border:1px solid #555;';
    document.body.appendChild(tooltip);

    var lastEl = null;

    function getBestAttr(el) {
        if (el.id) return { name: 'id', value: el.id };
        if (el.className && typeof el.className === 'string' && el.className.trim())
            return { name: 'class', value: el.className.trim() };
        if (el.getAttribute('name')) return { name: 'name', value: el.getAttribute('name') };
        if (el.getAttribute('data-testid')) return { name: 'data-testid', value: el.getAttribute('data-testid') };
        if (el.getAttribute('role')) return { name: 'role', value: el.getAttribute('role') };
        if (el.getAttribute('href')) return { name: 'href', value: el.getAttribute('href') };
        if (el.getAttribute('src')) return { name: 'src', value: el.getAttribute('src') };
        if (el.getAttribute('type')) return { name: 'type', value: el.getAttribute('type') };
        return null;
    }

    document.addEventListener('mousemove', function(e) {
        var el = document.elementFromPoint(e.clientX, e.clientY);
        if (!el || el === overlay || el === tooltip) return;
        if (el === lastEl) return;
        lastEl = el;

        var rect = el.getBoundingClientRect();
        overlay.style.left = rect.left + 'px';
        overlay.style.top = rect.top + 'px';
        overlay.style.width = rect.width + 'px';
        overlay.style.height = rect.height + 'px';
        overlay.style.display = 'block';

        var tag = el.tagName.toLowerCase();
        var attr = getBestAttr(el);
        var label = '<' + tag + '>';
        if (attr) label += ' ' + attr.name + '=""' + attr.value.substring(0, 60) + '""';
        tooltip.textContent = label;
        tooltip.style.left = Math.min(e.clientX + 12, window.innerWidth - 300) + 'px';
        tooltip.style.top = Math.max(e.clientY - 30, 5) + 'px';
        tooltip.style.display = 'block';
    }, true);

    document.addEventListener('click', function(e) {
        e.preventDefault();
        e.stopPropagation();
        e.stopImmediatePropagation();

        var el = lastEl || document.elementFromPoint(e.clientX, e.clientY);
        if (!el || el === overlay || el === tooltip) return;

        var tag = el.tagName.toLowerCase();
        var attr = getBestAttr(el);
        var text = (el.textContent || '').trim().substring(0, 100);

        var msg = { tag: tag, textPreview: text };
        if (attr) {
            msg.attribute = attr.name;
            msg.attributeValue = attr.value;
        }
        window.chrome.webview.postMessage(msg);
    }, true);

    document.addEventListener('mouseleave', function() {
        overlay.style.display = 'none';
        tooltip.style.display = 'none';
        lastEl = null;
    });
})();
";
        await WebView.CoreWebView2.ExecuteScriptAsync(script);
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private void Select_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedTag != null)
        {
            DialogResult = true;
            Close();
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
