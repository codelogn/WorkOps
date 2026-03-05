using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.UI.Utils;

namespace WinWork.UI.Views
{
    /// <summary>
    /// Displays sync conflicts and allows the user to resolve each one with:
    ///   - Accept Server Change (overwrite local with server data)
    ///   - Accept Local Change (push local data to server on next sync)
    ///   - Save Server as Copy (accept server version AND duplicate local data as new entity)
    /// </summary>
    public partial class SyncConflictWindow : Window
    {
        private readonly ISyncService _syncService;
        private List<SyncConflict> _conflicts;
        private int _resolvedCount;

        public SyncConflictWindow(ISyncService syncService, List<SyncConflict>? initialConflicts = null)
        {
            InitializeComponent();
            try
            {
                WindowStylingHelper.ApplyModernChrome(this);
                var settingsService = (App.Current as App)?.Services?.GetService(typeof(ISettingsService)) as ISettingsService;
                WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
            }
            catch { }
            _syncService = syncService;
            _conflicts = initialConflicts ?? new List<SyncConflict>();
            _resolvedCount = 0;
            Loaded += async (_, _) => await LoadConflictsAsync();
        }

        // ─── Load & Render ──────────────────────────────────────────

        private async Task LoadConflictsAsync()
        {
            try
            {
                if (_conflicts.Count == 0)
                    _conflicts = await _syncService.GetPendingConflictsAsync();

                RenderConflicts();
            }
            catch (Exception ex)
            {
                ConflictSummaryText.Text = $"Error loading conflicts: {ex.Message}";
            }
        }

        private void RenderConflicts()
        {
            ConflictListPanel.Children.Clear();

            if (_conflicts.Count == 0)
            {
                ConflictSummaryText.Text = "No conflicts found.";
                StatusText.Text = "All conflicts resolved.";
                ResolveAllServerButton.Visibility = Visibility.Collapsed;

                var noConflictsBlock = new TextBlock
                {
                    Text = "✅ There are no sync conflicts to resolve.",
                    Foreground = new SolidColorBrush(Color.FromRgb(100, 255, 100)),
                    FontSize = 15,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 40, 0, 0)
                };
                ConflictListPanel.Children.Add(noConflictsBlock);
                return;
            }

            ConflictSummaryText.Text = $"{_conflicts.Count} conflict{(_conflicts.Count == 1 ? "" : "s")} detected";
            StatusText.Text = $"{_resolvedCount} resolved, {_conflicts.Count} remaining";

            for (int i = 0; i < _conflicts.Count; i++)
            {
                var conflict = _conflicts[i];
                var card = CreateConflictCard(conflict, i + 1);
                ConflictListPanel.Children.Add(card);
            }
        }

        private Border CreateConflictCard(SyncConflict conflict, int index)
        {
            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
                CornerRadius = new CornerRadius(8),
                BorderBrush = new SolidColorBrush(Color.FromArgb(50, 255, 200, 50)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16),
                Margin = new Thickness(0, 0, 0, 12)
            };

            var mainStack = new StackPanel();

            // ── Header: entity type + action ──
            var headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var headerText = new TextBlock
            {
                Text = $"#{index}  {FormatEntityType(conflict.EntityType)}  (ID: {conflict.LocalId})",
                Foreground = Brushes.White,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold
            };
            Grid.SetColumn(headerText, 0);
            headerGrid.Children.Add(headerText);

            var actionBadge = new Border
            {
                Background = GetActionBadgeColor(conflict.ConflictAction),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 3, 8, 3)
            };
            actionBadge.Child = new TextBlock
            {
                Text = (conflict.ConflictAction ?? "update").ToUpper(),
                Foreground = Brushes.White,
                FontSize = 11,
                FontWeight = FontWeights.Bold
            };
            Grid.SetColumn(actionBadge, 1);
            headerGrid.Children.Add(actionBadge);

            mainStack.Children.Add(headerGrid);

            // ── Data comparison ──
            var comparisonGrid = new Grid { Margin = new Thickness(0, 12, 0, 12) };
            comparisonGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            comparisonGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) }); // gap
            comparisonGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var serverPanel = CreateDataPanel("🌐 Server Version", conflict.ServerData, Color.FromArgb(30, 50, 150, 255));
            Grid.SetColumn(serverPanel, 0);
            comparisonGrid.Children.Add(serverPanel);

            var localPanel = CreateDataPanel("💻 Local Version", conflict.ClientData, Color.FromArgb(30, 50, 200, 100));
            Grid.SetColumn(localPanel, 2);
            comparisonGrid.Children.Add(localPanel);

            mainStack.Children.Add(comparisonGrid);

            // ── Action buttons ──
            var buttonPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 4, 0, 0)
            };

            var acceptServerBtn = CreateActionButton("✅ Accept Server", "#2266AA", async () =>
            {
                await ResolveConflictAsync(conflict, ConflictResolution.KeepServer, card);
            });
            buttonPanel.Children.Add(acceptServerBtn);

            var acceptLocalBtn = CreateActionButton("📝 Accept Local", "#228844", async () =>
            {
                await ResolveConflictAsync(conflict, ConflictResolution.KeepClient, card);
            });
            buttonPanel.Children.Add(acceptLocalBtn);

            var saveAsCopyBtn = CreateActionButton("📋 Save Server as Copy", "#886622", async () =>
            {
                await ResolveConflictAsync(conflict, ConflictResolution.SaveAsCopy, card);
            });
            buttonPanel.Children.Add(saveAsCopyBtn);

            mainStack.Children.Add(buttonPanel);
            card.Child = mainStack;
            return card;
        }

        private Border CreateDataPanel(string title, string? jsonData, Color bgColor)
        {
            var panel = new Border
            {
                Background = new SolidColorBrush(bgColor),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12),
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                BorderThickness = new Thickness(1)
            };

            var stack = new StackPanel();

            stack.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = Brushes.White,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8)
            });

            if (string.IsNullOrWhiteSpace(jsonData))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = "(no data captured)",
                    Foreground = new SolidColorBrush(Color.FromRgb(170, 170, 170)),
                    FontSize = 12,
                    FontStyle = FontStyles.Italic
                });
            }
            else
            {
                // Parse and display key-value pairs from JSON
                try
                {
                    var doc = JsonDocument.Parse(jsonData);
                    foreach (var prop in doc.RootElement.EnumerateObject().Take(12))
                    {
                        var kvPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 0, 1) };
                        kvPanel.Children.Add(new TextBlock
                        {
                            Text = $"{prop.Name}: ",
                            Foreground = new SolidColorBrush(Color.FromRgb(150, 200, 255)),
                            FontSize = 12,
                            FontWeight = FontWeights.SemiBold
                        });

                        var valueText = prop.Value.ValueKind switch
                        {
                            JsonValueKind.String => prop.Value.GetString() ?? "",
                            JsonValueKind.Number => prop.Value.GetRawText(),
                            JsonValueKind.True => "true",
                            JsonValueKind.False => "false",
                            JsonValueKind.Null => "null",
                            _ => prop.Value.GetRawText().Length > 60
                                ? prop.Value.GetRawText()[..60] + "..."
                                : prop.Value.GetRawText()
                        };

                        kvPanel.Children.Add(new TextBlock
                        {
                            Text = valueText.Length > 80 ? valueText[..80] + "..." : valueText,
                            Foreground = new SolidColorBrush(Color.FromRgb(220, 220, 220)),
                            FontSize = 12,
                            TextTrimming = TextTrimming.CharacterEllipsis
                        });
                        stack.Children.Add(kvPanel);
                    }

                    var propCount = doc.RootElement.EnumerateObject().Count();
                    if (propCount > 12)
                    {
                        stack.Children.Add(new TextBlock
                        {
                            Text = $"... and {propCount - 12} more fields",
                            Foreground = new SolidColorBrush(Color.FromRgb(170, 170, 170)),
                            FontSize = 11,
                            FontStyle = FontStyles.Italic,
                            Margin = new Thickness(0, 4, 0, 0)
                        });
                    }
                }
                catch
                {
                    // Fallback to raw text display
                    stack.Children.Add(new TextBlock
                    {
                        Text = jsonData.Length > 300 ? jsonData[..300] + "..." : jsonData,
                        Foreground = new SolidColorBrush(Color.FromRgb(200, 200, 200)),
                        FontSize = 11,
                        TextWrapping = TextWrapping.Wrap,
                        FontFamily = new FontFamily("Consolas")
                    });
                }
            }

            panel.Child = stack;
            return panel;
        }

        // ─── Actions ────────────────────────────────────────────────

        private async Task ResolveConflictAsync(SyncConflict conflict, ConflictResolution resolution, Border card)
        {
            try
            {
                // Disable buttons on the card
                SetCardEnabled(card, false);

                await _syncService.ResolveConflictAsync(conflict, resolution);

                _resolvedCount++;
                _conflicts.Remove(conflict);

                // Animate the card away
                card.Opacity = 0.3;
                card.IsEnabled = false;

                // Update the card to show resolved state
                var overlay = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(180, 0, 60, 0)),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(16, 8, 16, 8),
                    Margin = new Thickness(0, 0, 0, 12)
                };
                overlay.Child = new TextBlock
                {
                    Text = $"✅ Resolved: {GetResolutionLabel(resolution)} — {FormatEntityType(conflict.EntityType)} #{conflict.LocalId}",
                    Foreground = new SolidColorBrush(Color.FromRgb(100, 255, 100)),
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold
                };

                var idx = ConflictListPanel.Children.IndexOf(card);
                if (idx >= 0)
                {
                    ConflictListPanel.Children.RemoveAt(idx);
                    ConflictListPanel.Children.Insert(idx, overlay);
                }

                StatusText.Text = $"{_resolvedCount} resolved, {_conflicts.Count} remaining";
                ConflictSummaryText.Text = _conflicts.Count > 0
                    ? $"{_conflicts.Count} conflict{(_conflicts.Count == 1 ? "" : "s")} remaining"
                    : "All conflicts resolved!";

                if (_conflicts.Count == 0)
                {
                    ResolveAllServerButton.Visibility = Visibility.Collapsed;
                }
            }
            catch (Exception ex)
            {
                SetCardEnabled(card, true);
                MessageBox.Show($"Failed to resolve conflict: {ex.Message}",
                    "Resolution Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void ResolveAllServer_Click(object sender, RoutedEventArgs e)
        {
            var confirm = MessageBox.Show(
                $"Accept all {_conflicts.Count} server versions? Your local changes for these items will be discarded.",
                "Accept All Server Changes",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes) return;

            ResolveAllServerButton.IsEnabled = false;
            ResolveAllServerButton.Content = "⏳ Resolving...";

            var toResolve = _conflicts.ToList();
            foreach (var conflict in toResolve)
            {
                try
                {
                    await _syncService.ResolveConflictAsync(conflict, ConflictResolution.KeepServer);
                    _resolvedCount++;
                    _conflicts.Remove(conflict);
                }
                catch (Exception ex)
                {
                    StatusText.Text = $"Error resolving {conflict.EntityType}#{conflict.LocalId}: {ex.Message}";
                    break;
                }
            }

            RenderConflicts();
            ResolveAllServerButton.IsEnabled = true;
            ResolveAllServerButton.Content = "Accept All Server";
        }

        // ─── Helpers ────────────────────────────────────────────────

        private Button CreateActionButton(string text, string hexColor, Func<Task> action)
        {
            var color = (Color)ColorConverter.ConvertFromString(hexColor);
            var btn = new Button
            {
                Content = text,
                Background = new SolidColorBrush(color),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(12, 7, 12, 7),
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };

            // Apply rounded corner template
            var factory = new FrameworkElementFactory(typeof(Border));
            factory.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            factory.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            factory.SetValue(Border.PaddingProperty, new Thickness(12, 7, 12, 7));
            var contentFactory = new FrameworkElementFactory(typeof(ContentPresenter));
            contentFactory.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            contentFactory.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            factory.AppendChild(contentFactory);

            var template = new ControlTemplate(typeof(Button));
            template.VisualTree = factory;
            btn.Template = template;

            btn.Click += async (_, _) =>
            {
                btn.IsEnabled = false;
                try { await action(); }
                finally { btn.IsEnabled = true; }
            };

            return btn;
        }

        private static void SetCardEnabled(Border card, bool enabled)
        {
            if (card.Child is StackPanel stack)
            {
                foreach (var child in stack.Children)
                {
                    if (child is StackPanel buttonPanel && buttonPanel.Orientation == Orientation.Horizontal)
                    {
                        foreach (var btn in buttonPanel.Children.OfType<Button>())
                            btn.IsEnabled = enabled;
                    }
                }
            }
        }

        private static string FormatEntityType(string entityType)
        {
            return entityType switch
            {
                "link" => "🔗 Link",
                "tag" => "🏷️ Tag",
                "app" => "📱 App",
                "app_step" => "📋 App Step",
                "app_trigger" => "⚡ App Trigger",
                "app_version" => "📦 App Version",
                "app_execution_log" => "📊 Execution Log",
                "app_setting" => "⚙️ App Setting",
                "app_settings" => "⚙️ App Settings",
                "notification" => "🔔 Notification",
                "hot_nav" => "🔥 Hot Nav",
                "hot_nav_root" => "📁 Hot Nav Root",
                "component_type" => "🧩 Component Type",
                "component_instance" => "🧩 Component Instance",
                "instance_version" => "📦 Instance Version",
                "step_connection" => "🔀 Step Connection",
                _ => entityType
            };
        }

        private static Brush GetActionBadgeColor(string? action)
        {
            return action switch
            {
                "create" => new SolidColorBrush(Color.FromRgb(40, 167, 69)),
                "delete" => new SolidColorBrush(Color.FromRgb(220, 53, 69)),
                _ => new SolidColorBrush(Color.FromRgb(0, 122, 204))  // update
            };
        }

        private static string GetResolutionLabel(ConflictResolution resolution)
        {
            return resolution switch
            {
                ConflictResolution.KeepServer => "Accepted Server",
                ConflictResolution.KeepClient => "Kept Local",
                ConflictResolution.SaveAsCopy => "Saved Server + Kept Local Copy",
                ConflictResolution.Merge => "Merged",
                _ => resolution.ToString()
            };
        }

        // ─── Window Chrome ──────────────────────────────────────────

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                WindowState = WindowState == WindowState.Maximized
                    ? WindowState.Normal
                    : WindowState.Maximized;
            }
            else
            {
                DragMove();
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
