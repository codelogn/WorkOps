using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using WinWork.Core.Services;
using WinWork.Data;
using WinWork.UI.Utils;

namespace WinWork.UI.Views
{
    /// <summary>
    /// Read-only browser for the live WinWork SQLite schema: tables, columns, keys,
    /// relationships, indexes, and row counts. Built generically from EF Core's
    /// model metadata, so newly added entities show up with no changes here.
    /// </summary>
    public partial class DatabaseSchemaWindow : Window
    {
        private List<TableSummary> _tables = new();

        public DatabaseSchemaWindow()
        {
            InitializeComponent();
            try
            {
                WindowStylingHelper.ApplyModernChrome(this);
                var settingsService = (Application.Current as App)?.Services?.GetService(typeof(ISettingsService)) as ISettingsService;
                WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
            }
            catch { }

            Loaded += async (_, _) => await LoadSchemaAsync();
        }

        private async Task LoadSchemaAsync()
        {
            try
            {
                var dbPath = DatabaseConfiguration.GetDatabasePath();
                var optionsBuilder = new DbContextOptionsBuilder<WinWorkDbContext>();
                optionsBuilder.UseSqlite($"Data Source={dbPath}");

                using var ctx = new WinWorkDbContext(optionsBuilder.Options);
                var tables = new List<TableSummary>();

                foreach (var entityType in ctx.Model.GetEntityTypes())
                {
                    var tableName = entityType.GetTableName() ?? entityType.ClrType.Name;
                    var primaryKey = entityType.FindPrimaryKey();

                    var columns = entityType.GetProperties().Select(p => new ColumnInfo(
                        p.GetColumnName(),
                        p.ClrType.Name,
                        p.GetMaxLength(),
                        p.IsNullable,
                        primaryKey?.Properties.Contains(p) ?? false
                    )).ToList();

                    var foreignKeys = entityType.GetForeignKeys().Select(fk => new ForeignKeyInfo(
                        string.Join(", ", fk.Properties.Select(p => p.GetColumnName())),
                        fk.PrincipalEntityType.GetTableName() ?? fk.PrincipalEntityType.ClrType.Name,
                        string.Join(", ", fk.PrincipalKey.Properties.Select(p => p.GetColumnName())),
                        fk.DeleteBehavior.ToString()
                    )).ToList();

                    var indexes = entityType.GetIndexes().Select(ix => new IndexInfo(
                        ix.GetDatabaseName() ?? "(unnamed)",
                        string.Join(", ", ix.Properties.Select(p => p.GetColumnName())),
                        ix.IsUnique
                    )).ToList();

                    int rowCount = 0;
                    try { rowCount = await GetRowCountAsync(ctx, tableName); }
                    catch { /* table may not exist yet on an older DB file */ }

                    tables.Add(new TableSummary(tableName, rowCount, columns, foreignKeys, indexes));
                }

                _tables = tables.OrderBy(t => t.TableName).ToList();
                TablesListBox.ItemsSource = _tables;
                TableCountText.Text = $"{_tables.Count} table(s)";
                StatusText.Text = $"Database: {dbPath}";
            }
            catch (Exception ex)
            {
                TableCountText.Text = "Failed to load schema";
                StatusText.Text = $"Error: {ex.Message}";
            }
        }

        private static async Task<int> GetRowCountAsync(WinWorkDbContext ctx, string tableName)
        {
            var conn = ctx.Database.GetDbConnection();
            if (conn.State != ConnectionState.Open) await conn.OpenAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT COUNT(*) FROM \"{tableName}\"";
            var result = await cmd.ExecuteScalarAsync();
            return Convert.ToInt32(result);
        }

        private void TablesListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            TableDetailPanel.Children.Clear();
            if (TablesListBox.SelectedItem is not TableSummary table) return;

            TableDetailPanel.Children.Add(new TextBlock
            {
                Text = $"{table.TableName}  ({table.RowCount} row(s))",
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 12)
            });

            AddDetailHeader("Columns");
            var columnsGrid = new DataGrid { ItemsSource = table.Columns };
            columnsGrid.Columns.Add(new DataGridTextColumn { Header = "Name", Binding = new System.Windows.Data.Binding("Name"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            columnsGrid.Columns.Add(new DataGridTextColumn { Header = "Type", Binding = new System.Windows.Data.Binding("ClrTypeName"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            columnsGrid.Columns.Add(new DataGridTextColumn { Header = "Max Length", Binding = new System.Windows.Data.Binding("MaxLength"), Width = new DataGridLength(0.8, DataGridLengthUnitType.Star) });
            columnsGrid.Columns.Add(new DataGridTextColumn { Header = "Nullable", Binding = new System.Windows.Data.Binding("IsNullable"), Width = new DataGridLength(0.7, DataGridLengthUnitType.Star) });
            columnsGrid.Columns.Add(new DataGridTextColumn { Header = "PK", Binding = new System.Windows.Data.Binding("IsPrimaryKey"), Width = new DataGridLength(0.5, DataGridLengthUnitType.Star) });
            TableDetailPanel.Children.Add(columnsGrid);

            if (table.ForeignKeys.Count > 0)
            {
                AddDetailHeader("Foreign Keys");
                var fkGrid = new DataGrid { ItemsSource = table.ForeignKeys };
                fkGrid.Columns.Add(new DataGridTextColumn { Header = "Column(s)", Binding = new System.Windows.Data.Binding("FromColumn"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
                fkGrid.Columns.Add(new DataGridTextColumn { Header = "References Table", Binding = new System.Windows.Data.Binding("PrincipalTable"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
                fkGrid.Columns.Add(new DataGridTextColumn { Header = "References Column(s)", Binding = new System.Windows.Data.Binding("PrincipalColumn"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
                fkGrid.Columns.Add(new DataGridTextColumn { Header = "On Delete", Binding = new System.Windows.Data.Binding("DeleteBehavior"), Width = new DataGridLength(0.8, DataGridLengthUnitType.Star) });
                TableDetailPanel.Children.Add(fkGrid);
            }

            if (table.Indexes.Count > 0)
            {
                AddDetailHeader("Indexes");
                var ixGrid = new DataGrid { ItemsSource = table.Indexes };
                ixGrid.Columns.Add(new DataGridTextColumn { Header = "Name", Binding = new System.Windows.Data.Binding("Name"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
                ixGrid.Columns.Add(new DataGridTextColumn { Header = "Column(s)", Binding = new System.Windows.Data.Binding("Columns"), Width = new DataGridLength(1.2, DataGridLengthUnitType.Star) });
                ixGrid.Columns.Add(new DataGridTextColumn { Header = "Unique", Binding = new System.Windows.Data.Binding("IsUnique"), Width = new DataGridLength(0.6, DataGridLengthUnitType.Star) });
                TableDetailPanel.Children.Add(ixGrid);
            }
        }

        private void AddDetailHeader(string text)
        {
            TableDetailPanel.Children.Add(new TextBlock
            {
                Text = text,
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 4, 0, 6)
            });
        }

        // ─── Window Chrome ──────────────────────────────────────────

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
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

        // ─── Schema DTOs (snapshotted once at load; the DbContext is disposed after LoadSchemaAsync) ───

        private record TableSummary(string TableName, int RowCount, List<ColumnInfo> Columns, List<ForeignKeyInfo> ForeignKeys, List<IndexInfo> Indexes);
        private record ColumnInfo(string Name, string ClrTypeName, int? MaxLength, bool IsNullable, bool IsPrimaryKey);
        private record ForeignKeyInfo(string FromColumn, string PrincipalTable, string PrincipalColumn, string DeleteBehavior);
        private record IndexInfo(string Name, string Columns, bool IsUnique);
    }
}
