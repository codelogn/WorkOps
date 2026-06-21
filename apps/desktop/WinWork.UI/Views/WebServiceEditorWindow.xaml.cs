using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public partial class WebServiceEditorWindow : Window
{
    private WebServiceConfig _config;
    public WebServiceConfig? ResultConfig { get; private set; }

    private static readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(60) };

    public WebServiceEditorWindow(WebServiceConfig config)
    {
        InitializeComponent();

        try
        {
            WindowStylingHelper.ApplyModernChrome(this);
            WindowStylingHelper.ApplyConsistentStyling(this, TryGetSettingsService());
        }
        catch { }

        _config = config;
        LoadConfig();
    }

    private static ISettingsService? TryGetSettingsService()
    {
        try
        {
            if (Application.Current is App app)
                return app.Services?.GetService(typeof(ISettingsService)) as ISettingsService;
        }
        catch { }
        return null;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void LoadConfig()
    {
        // Method
        foreach (ComboBoxItem item in MethodCombo.Items)
        {
            if ((string)item.Content == _config.Method)
            {
                MethodCombo.SelectedItem = item;
                break;
            }
        }

        // URL
        UrlBox.Text = _config.Url ?? string.Empty;

        // Headers
        foreach (var h in _config.Headers)
            AddHeaderRow(h.Key, h.Value);

        // Auth
        AuthTypeCombo.SelectedIndex = (int)_config.AuthType;
        AuthValueBox.Text = _config.AuthValue ?? string.Empty;
        ApiKeyHeaderBox.Text = _config.ApiKeyHeader ?? "X-API-Key";
        UpdateAuthUI();

        // Body
        BodyTypeCombo.SelectedIndex = (int)_config.BodyType;
        BodyBox.Text = _config.Body ?? string.Empty;
        foreach (var f in _config.FormFields)
            AddFormFieldRow(f.Key, f.Value);
        UpdateBodyUI();

        // Options
        TimeoutBox.Text = _config.TimeoutSeconds.ToString();
        FollowRedirectsCheck.IsChecked = _config.FollowRedirects;

        // Last response
        if (!string.IsNullOrEmpty(_config.LastResponseBody))
        {
            ResponseStatusText.Text = $"Last: {_config.LastResponseStatus} at {_config.LastExecutedAt:g}";
            ResponseBodyBox.Text = _config.LastResponseBody;
            ResponseBodyBox.Visibility = Visibility.Visible;
        }
    }

    private void AddHeader_Click(object sender, RoutedEventArgs e) => AddHeaderRow("", "");

    private void AddHeaderRow(string name, string value)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });

        var nameBox = new TextBox { Text = name, Tag = "HeaderName" };
        ApplyFieldStyle(nameBox);
        nameBox.Margin = new Thickness(0, 0, 4, 0);
        nameBox.ToolTip = "Header name";
        Grid.SetColumn(nameBox, 0);

        var valBox = new TextBox { Text = value, Tag = "HeaderValue" };
        ApplyFieldStyle(valBox);
        valBox.Margin = new Thickness(4, 0, 4, 0);
        valBox.ToolTip = "Header value";
        Grid.SetColumn(valBox, 1);

        var removeBtn = new Button
        {
            Content = "✕",
            Background = System.Windows.Media.Brushes.Transparent,
            Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(153, 255, 255, 255)),
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            FontSize = 14
        };
        removeBtn.Click += (s, _) => HeadersPanel.Children.Remove(grid);
        Grid.SetColumn(removeBtn, 2);

        grid.Children.Add(nameBox);
        grid.Children.Add(valBox);
        grid.Children.Add(removeBtn);
        HeadersPanel.Children.Add(grid);
    }

    private void AddFormField_Click(object sender, RoutedEventArgs e) => AddFormFieldRow("", "");

    private void AddFormFieldRow(string key, string value)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });

        var keyBox = new TextBox { Text = key, Tag = "FormKey" };
        ApplyFieldStyle(keyBox);
        keyBox.Margin = new Thickness(0, 0, 4, 0);
        keyBox.ToolTip = "Field key";
        Grid.SetColumn(keyBox, 0);

        var valBox = new TextBox { Text = value, Tag = "FormValue" };
        ApplyFieldStyle(valBox);
        valBox.Margin = new Thickness(4, 0, 4, 0);
        valBox.ToolTip = "Field value";
        Grid.SetColumn(valBox, 1);

        var removeBtn = new Button
        {
            Content = "✕",
            Background = System.Windows.Media.Brushes.Transparent,
            Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(153, 255, 255, 255)),
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            FontSize = 14
        };
        removeBtn.Click += (s, _) => FormFieldsPanel.Children.Remove(grid);
        Grid.SetColumn(removeBtn, 2);

        grid.Children.Add(keyBox);
        grid.Children.Add(valBox);
        grid.Children.Add(removeBtn);
        FormFieldsPanel.Children.Add(grid);
    }

    private void AuthType_Changed(object sender, SelectionChangedEventArgs e) => UpdateAuthUI();

    private void UpdateAuthUI()
    {
        if (AuthTypeCombo == null || AuthValuePanel == null || ApiKeyHeaderPanel == null || AuthValueLabel == null) return;
        var idx = AuthTypeCombo.SelectedIndex;
        AuthValuePanel.Visibility = idx > 0 ? Visibility.Visible : Visibility.Collapsed;
        ApiKeyHeaderPanel.Visibility = idx == 3 ? Visibility.Visible : Visibility.Collapsed;

        AuthValueLabel.Text = idx switch
        {
            1 => "Bearer Token",
            2 => "Username:Password",
            3 => "API Key Value",
            _ => "Token"
        };
    }

    private void BodyType_Changed(object sender, SelectionChangedEventArgs e) => UpdateBodyUI();

    private void UpdateBodyUI()
    {
        if (BodyTypeCombo == null || BodyBox == null || FormFieldsPanel == null || AddFormFieldBtn == null) return;
        var idx = BodyTypeCombo.SelectedIndex;
        // 0=None, 1=JSON, 2=FormData, 3=RawText, 4=XML
        BodyBox.Visibility = (idx == 1 || idx == 3 || idx == 4) ? Visibility.Visible : Visibility.Collapsed;
        FormFieldsPanel.Visibility = idx == 2 ? Visibility.Visible : Visibility.Collapsed;
        AddFormFieldBtn.Visibility = idx == 2 ? Visibility.Visible : Visibility.Collapsed;
    }

    private WebServiceConfig BuildConfig()
    {
        var config = new WebServiceConfig
        {
            Method = (MethodCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "GET",
            Url = UrlBox.Text.Trim(),
            BodyType = (HttpBodyType)BodyTypeCombo.SelectedIndex,
            Body = BodyBox.Text,
            AuthType = (HttpAuthType)AuthTypeCombo.SelectedIndex,
            AuthValue = AuthValueBox.Text,
            ApiKeyHeader = ApiKeyHeaderBox.Text,
            TimeoutSeconds = int.TryParse(TimeoutBox.Text, out var t) ? t : 30,
            FollowRedirects = FollowRedirectsCheck.IsChecked == true,
            LastResponseStatus = _config.LastResponseStatus,
            LastResponseBody = _config.LastResponseBody,
            LastResponseHeaders = _config.LastResponseHeaders,
            LastExecutedAt = _config.LastExecutedAt
        };

        // Collect headers
        foreach (Grid grid in HeadersPanel.Children)
        {
            var nameBox = grid.Children.OfType<TextBox>().FirstOrDefault(tb => tb.Tag?.ToString() == "HeaderName");
            var valBox = grid.Children.OfType<TextBox>().FirstOrDefault(tb => tb.Tag?.ToString() == "HeaderValue");
            if (nameBox != null && !string.IsNullOrWhiteSpace(nameBox.Text))
            {
                config.Headers.Add(new HttpHeaderItem { Key = nameBox.Text.Trim(), Value = valBox?.Text ?? "" });
            }
        }

        // Collect form fields
        foreach (Grid grid in FormFieldsPanel.Children)
        {
            var keyBox = grid.Children.OfType<TextBox>().FirstOrDefault(tb => tb.Tag?.ToString() == "FormKey");
            var valBox = grid.Children.OfType<TextBox>().FirstOrDefault(tb => tb.Tag?.ToString() == "FormValue");
            if (keyBox != null && !string.IsNullOrWhiteSpace(keyBox.Text))
            {
                config.FormFields.Add(new HttpFormField { Key = keyBox.Text.Trim(), Value = valBox?.Text ?? "" });
            }
        }

        return config;
    }

    private async void TestRequest_Click(object sender, RoutedEventArgs e)
    {
        var config = BuildConfig();
        if (string.IsNullOrWhiteSpace(config.Url))
        {
            ResponseStatusText.Text = "Error: URL is required";
            return;
        }

        ResponseStatusText.Text = "Sending...";
        ResponseBodyBox.Text = "";
        ResponseBodyBox.Visibility = Visibility.Visible;

        try
        {
            var (status, body, headers) = await ExecuteRequestAsync(config);
            _config.LastResponseStatus = status;
            _config.LastResponseBody = body;
            _config.LastResponseHeaders = headers;
            _config.LastExecutedAt = DateTime.UtcNow;

            ResponseStatusText.Text = $"Status: {status}";
            ResponseBodyBox.Text = body;
        }
        catch (Exception ex)
        {
            ResponseStatusText.Text = $"Error: {ex.Message}";
            ResponseBodyBox.Text = ex.ToString();
        }
    }

    internal static async Task<(string status, string body, string headers)> ExecuteRequestAsync(WebServiceConfig config)
    {
        using var request = new HttpRequestMessage(new HttpMethod(config.Method), config.Url);

        // Add headers
        foreach (var h in config.Headers)
            request.Headers.TryAddWithoutValidation(h.Key, h.Value);

        // Add auth
        switch (config.AuthType)
        {
            case HttpAuthType.Bearer:
                request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {config.AuthValue}");
                break;
            case HttpAuthType.Basic:
                var basicBytes = Encoding.UTF8.GetBytes(config.AuthValue ?? "");
                request.Headers.TryAddWithoutValidation("Authorization", $"Basic {Convert.ToBase64String(basicBytes)}");
                break;
            case HttpAuthType.ApiKey:
                request.Headers.TryAddWithoutValidation(config.ApiKeyHeader ?? "X-API-Key", config.AuthValue ?? "");
                break;
        }

        // Add body
        if (config.BodyType != HttpBodyType.None && config.Method != "GET" && config.Method != "HEAD")
        {
            switch (config.BodyType)
            {
                case HttpBodyType.Json:
                    request.Content = new StringContent(config.Body ?? "", Encoding.UTF8, "application/json");
                    break;
                case HttpBodyType.Xml:
                    request.Content = new StringContent(config.Body ?? "", Encoding.UTF8, "application/xml");
                    break;
                case HttpBodyType.RawText:
                    request.Content = new StringContent(config.Body ?? "", Encoding.UTF8, "text/plain");
                    break;
                case HttpBodyType.FormData:
                    var formContent = new FormUrlEncodedContent(
                        config.FormFields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value)));
                    request.Content = formContent;
                    break;
            }
        }

        using var handler = new HttpClientHandler
        {
            AllowAutoRedirect = config.FollowRedirects
        };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(config.TimeoutSeconds) };
        var response = await client.SendAsync(request);

        var responseBody = await response.Content.ReadAsStringAsync();
        var responseHeaders = string.Join("\n", response.Headers.Select(h => $"{h.Key}: {string.Join(", ", h.Value)}"));

        return ($"{(int)response.StatusCode} {response.ReasonPhrase}", responseBody, responseHeaders);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ResultConfig = BuildConfig();
        DialogResult = true;
        Close();
    }

    private static void ApplyFieldStyle(TextBox tb)
    {
        tb.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(51, 255, 255, 255));
        tb.Foreground = System.Windows.Media.Brushes.White;
        tb.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(68, 255, 255, 255));
        tb.BorderThickness = new Thickness(1);
        tb.Padding = new Thickness(8, 6, 8, 6);
        tb.FontSize = 13;
    }
}
