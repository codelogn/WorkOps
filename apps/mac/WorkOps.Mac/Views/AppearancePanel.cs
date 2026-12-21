using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace WorkOps.Mac.Views;

/// <summary>
/// "Window colors &amp; transparency" controls, mirroring the Windows Interface settings group:
/// a transparency slider with a live % readout, the application background colour as hex plus a
/// picker, one-click presets and a reset. Raises <see cref="Changed"/> for every valid value.
/// </summary>
public sealed class AppearancePanel : StackPanel
{
    private readonly Slider _slider;
    private readonly TextBlock _readout;
    private readonly TextBox _hex;
    private readonly Border _swatch;
    private readonly TextBlock _error;
    private readonly ColorView _picker;
    private readonly WrapPanel _presets;
    private readonly int _defaultOpacity;
    private bool _updating;

    public int Opacity => MacAppearance.ClampOpacity(_slider.Value);
    /// <summary>Last valid colour, normalized to #AARRGGBB.</summary>
    public string Color { get; private set; }
    public bool IsColorValid => MacAppearance.IsValidColor(_hex.Text);
    public event Action<int, string>? Changed;

    public Slider OpacitySlider => _slider;
    public TextBox ColorInput => _hex;
    public ColorView Picker => _picker;

    /// <param name="defaultOpacity">Opacity restored by "Reset to default" (the shared edition default).</param>
    public AppearancePanel(int opacity, string color, int defaultOpacity = MacAppearance.DefaultOpacity)
    {
        _defaultOpacity = MacAppearance.ClampOpacity(defaultOpacity);
        Spacing = 12;
        Color = MacAppearance.TryNormalizeColor(color, out var normalized) ? normalized : MacAppearance.DefaultColor;
        _slider = new Slider
        {
            Name = "TransparencySlider", Minimum = MacAppearance.MinOpacity, Maximum = MacAppearance.MaxOpacity,
            Value = MacAppearance.ClampOpacity(opacity), TickFrequency = 1, IsSnapToTickEnabled = true,
            SmallChange = 1, LargeChange = 5, HorizontalAlignment = HorizontalAlignment.Stretch
        };
        _readout = new TextBlock { Name = "TransparencyReadout", Text = MacAppearance.FormatOpacity(_slider.Value),
            FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Right };
        _slider.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty) return;
            _readout.Text = MacAppearance.FormatOpacity(_slider.Value);
            if (!_updating) Raise();
        };
        var sliderHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        sliderHeader.Children.Add(Ui.Text("Window transparency (%)", 13, Ui.Muted));
        Grid.SetColumn(_readout, 1);
        sliderHeader.Children.Add(_readout);
        var scale = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        scale.Children.Add(Ui.Text($"{MacAppearance.MinOpacity}% · most see-through", 11, Ui.Muted));
        var solid = Ui.Text("100% · solid", 11, Ui.Muted);
        solid.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(solid, 1);
        scale.Children.Add(solid);

        _swatch = new Border { Name = "ColorSwatch", Width = 34, Height = 34, CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1), BorderBrush = Brush.Parse("#33FFFFFF"),
            VerticalAlignment = VerticalAlignment.Center };
        _hex = Ui.Input("#FF2B2D30", Color);
        _hex.Name = "BackgroundColorHex";
        _hex.VerticalAlignment = VerticalAlignment.Center;
        _hex.Margin = new Thickness(10, 0);
        _picker = new ColorView
        {
            Name = "BackgroundColorPicker", Color = MacAppearance.ParseColor(Color),
            IsAlphaEnabled = false, IsAlphaVisible = false, IsColorPaletteVisible = false,
            Width = 300, Height = 380
        };
        var pick = new Button { Content = "Pick background color", VerticalAlignment = VerticalAlignment.Center,
            Flyout = new Flyout { Content = _picker, Placement = PlacementMode.BottomEdgeAlignedRight } };
        var colorRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        colorRow.Children.Add(_swatch);
        Grid.SetColumn(_hex, 1); colorRow.Children.Add(_hex);
        Grid.SetColumn(pick, 2); colorRow.Children.Add(pick);
        _error = Ui.Styled("", "error");
        _error.FontSize = 12;
        _error.IsVisible = false;

        _presets = new WrapPanel { Name = "ColorPresets", Orientation = Orientation.Horizontal };
        foreach (var preset in MacAppearance.Presets)
        {
            var dot = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13),
                Background = new SolidColorBrush(MacAppearance.ParseColor(preset.Color)),
                BorderThickness = new Thickness(1), BorderBrush = Brush.Parse("#40FFFFFF") };
            var button = new Button { Content = dot, Tag = preset.Color, Padding = new Thickness(4),
                MinHeight = 0, Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(17) };
            button.Classes.Add("swatch");
            ToolTip.SetTip(button, $"{preset.Name} ({preset.Color})");
            button.Click += (_, _) => SetColor(preset.Color, fromText: false);
            _presets.Children.Add(button);
        }

        _hex.TextChanged += (_, _) => { if (!_updating) SetColor(_hex.Text, fromText: true); };
        _picker.ColorChanged += (_, e) => { if (!_updating) SetColor(MacAppearance.ToHex(e.NewColor), fromText: false); };
        var reset = Ui.Button("Reset to default", Reset);
        reset.Name = "ResetAppearance";
        reset.HorizontalAlignment = HorizontalAlignment.Left;

        var sliderBlock = new StackPanel { Spacing = 4, Children = { sliderHeader, _slider, scale } };
        Children.Add(Ui.Text("Window colors & transparency", 17));
        Children.Add(Ui.Text("One colour and transparency for every WorkOps window, previewed live and saved as you change it.", 12, Ui.Muted));
        Children.Add(sliderBlock);
        Children.Add(Ui.Field("Application background color (Hex)", new StackPanel { Spacing = 6, Children = { colorRow, _error } }));
        Children.Add(Ui.Field("Presets", _presets));
        Children.Add(reset);
        Children.Add(Ui.Text("Only the background fades; text and controls stay fully readable. macOS shows acrylic → blur → " +
            "plain transparency depending on support. The menu bar menu is a native macOS menu and keeps the system look.", 12, Ui.Muted));
        UpdateColorVisuals();
    }

    /// <summary>Applies a colour from any control; invalid typed text shows an error and changes nothing.</summary>
    public void SetColor(string? value, bool fromText)
    {
        if (!MacAppearance.TryNormalizeColor(value, out var normalized))
        {
            _error.Text = "Use #RRGGBB or #AARRGGBB, for example #2B2D30.";
            _error.IsVisible = true;
            return;
        }
        _error.IsVisible = false;
        var changed = normalized != Color;
        Color = normalized;
        _updating = true;
        try
        {
            if (!fromText) _hex.Text = normalized;
            _picker.Color = MacAppearance.ParseColor(normalized);
        }
        finally { _updating = false; }
        UpdateColorVisuals();
        if (changed) Raise();
    }

    public void SetValues(int opacity, string color)
    {
        _updating = true;
        try { _slider.Value = MacAppearance.ClampOpacity(opacity); }
        finally { _updating = false; }
        _readout.Text = MacAppearance.FormatOpacity(_slider.Value);
        var before = Color;
        SetColor(color, fromText: false);
        if (before == Color) Raise();
    }

    public void Reset() => SetValues(_defaultOpacity, MacAppearance.DefaultColor);

    private void UpdateColorVisuals()
    {
        _swatch.Background = new SolidColorBrush(MacAppearance.ParseColor(Color));
        foreach (var button in _presets.Children.OfType<Button>())
            if (string.Equals(button.Tag as string, Color, StringComparison.OrdinalIgnoreCase)) button.Classes.Add("selected");
            else button.Classes.Remove("selected");
    }

    private void Raise() => Changed?.Invoke(Opacity, Color);
}
