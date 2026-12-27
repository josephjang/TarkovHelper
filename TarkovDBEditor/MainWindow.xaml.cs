using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;
using TarkovDBEditor.Models;
using TarkovDBEditor.Services;
using TarkovDBEditor.ViewModels;
using TarkovDBEditor.Views;

namespace TarkovDBEditor;

public partial class MainWindow : Window
{
    private MainViewModel ViewModel => (MainViewModel)DataContext;

    public MainWindow()
    {
        InitializeComponent();
        Title = $"Tarkov DB Editor - {DatabaseService.Instance.DatabasePath}";

        Loaded += MainWindow_Loaded;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        // Subscribe to ViewModel events
        ViewModel.RequestCreateTableDialog += OnRequestCreateTableDialog;
        ViewModel.RequestAddColumnDialog += OnRequestAddColumnDialog;
        ViewModel.RequestEditRowDialog += OnRequestEditRowDialog;

        // Update DataGrid when table selection changes
        ViewModel.PropertyChanged += (s, args) =>
        {
            if (args.PropertyName == nameof(ViewModel.SelectedTable))
            {
                UpdateDataGridColumns();
            }
        };
    }

    private void UpdateDataGridColumns()
    {
        DataGridView.Columns.Clear();

        if (ViewModel.SelectedTable == null) return;

        foreach (var col in ViewModel.SelectedTable.Columns)
        {
            DataGridColumn dgCol;

            if (col.Type == ColumnType.Boolean)
            {
                dgCol = new DataGridCheckBoxColumn
                {
                    Header = col.DisplayName,
                    Binding = new Binding($"[{col.Name}]")
                };
            }
            else if (col.IsForeignKey)
            {
                // For FK columns, create a ComboBox with lookup data
                var comboCol = new DataGridComboBoxColumn
                {
                    Header = $"{col.DisplayName} (FK)",
                };

                // Load lookup data
                var lookupData = DatabaseService.Instance.GetLookupData(
                    col.ForeignKeyTable!,
                    col.ForeignKeyColumn!);

                comboCol.ItemsSource = lookupData;
                comboCol.DisplayMemberPath = "Display";
                comboCol.SelectedValuePath = "Id";
                comboCol.SelectedValueBinding = new Binding($"[{col.Name}]");

                dgCol = comboCol;
            }
            else
            {
                dgCol = new DataGridTextColumn
                {
                    Header = col.DisplayName,
                    Binding = new Binding($"[{col.Name}]"),
                    IsReadOnly = col.IsAutoIncrement
                };
            }

            DataGridView.Columns.Add(dgCol);
        }
    }

    private void OnRequestCreateTableDialog(object? sender, TableSchema schema)
    {
        var dialog = new CreateTableDialog(schema) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            ViewModel.CreateTable(dialog.TableSchema);
        }
    }

    private void OnRequestAddColumnDialog(object? sender, ColumnSchema column)
    {
        var dialog = new AddColumnDialog(column, ViewModel.Tables.ToList()) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            ViewModel.AddColumn(dialog.ColumnSchema);
            UpdateDataGridColumns();
        }
    }

    private void OnRequestEditRowDialog(object? sender, DataRow row)
    {
        if (ViewModel.SelectedTable == null) return;

        var dialog = new EditRowDialog(row, ViewModel.SelectedTable, ViewModel.Tables.ToList()) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            // Check if this is a new row (no PK value) or existing
            var pkCol = ViewModel.SelectedTable.Columns.FirstOrDefault(c => c.IsPrimaryKey);
            if (pkCol != null && row.TryGetValue(pkCol.Name, out var pkVal) && pkVal != null && Convert.ToInt64(pkVal) > 0)
            {
                ViewModel.UpdateRow(dialog.DataRow);
            }
            else
            {
                ViewModel.InsertRow(dialog.DataRow);
            }
        }
    }
    private void NewDatabase_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "SQLite Database|*.db",
            DefaultExt = ".db",
            FileName = "tarkov_data.db"
        };

        if (dialog.ShowDialog() == true)
        {
            DatabaseService.Instance.CreateDatabase(dialog.FileName);
            ViewModel.LoadTables();
            Title = $"Tarkov DB Editor - {dialog.FileName}";
        }
    }

    private void OpenDatabase_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "SQLite Database|*.db|All files|*.*",
            DefaultExt = ".db"
        };

        if (dialog.ShowDialog() == true)
        {
            DatabaseService.Instance.Connect(dialog.FileName);
            ViewModel.LoadTables();
            Title = $"Tarkov DB Editor - {dialog.FileName}";
        }
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void EditRow_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedRow == null || ViewModel.SelectedTable == null) return;

        var dialog = new EditRowDialog(ViewModel.SelectedRow, ViewModel.SelectedTable, ViewModel.Tables.ToList()) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            ViewModel.UpdateRow(dialog.DataRow);
        }
    }

    private async void MergeMapMarkers_Click(object sender, RoutedEventArgs e)
    {
        // 데이터베이스가 연결되어 있는지 확인
        if (!DatabaseService.Instance.IsConnected)
        {
            MessageBox.Show(
                "Please open or create a database first.",
                "No Database",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        // 외부 DB 파일 선택
        var dialog = new OpenFileDialog
        {
            Filter = "SQLite Database|*.db|All files|*.*",
            DefaultExt = ".db",
            Title = "Select external database to merge markers from"
        };

        if (dialog.ShowDialog() != true) return;

        // 동일한 파일인지 확인
        if (string.Equals(Path.GetFullPath(dialog.FileName),
            Path.GetFullPath(DatabaseService.Instance.DatabasePath),
            StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(
                "Cannot merge from the same database that is currently open.",
                "Same Database",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        ViewModel.StatusMessage = "Merging map markers...";
        IsEnabled = false;

        try
        {
            var result = await MapMarkerService.Instance.MergeMarkersFromExternalDbAsync(dialog.FileName);

            if (result.Success)
            {
                // 테이블 목록 새로고침
                ViewModel.LoadTables();

                var message = new System.Text.StringBuilder();
                message.AppendLine("Map markers merged successfully!");
                message.AppendLine();
                message.AppendLine($"Source: {Path.GetFileName(dialog.FileName)}");
                message.AppendLine($"Total markers in source: {result.TotalInExternal}");
                message.AppendLine();
                message.AppendLine($"Added (new): {result.Added}");
                message.AppendLine($"Updated (existing): {result.Updated}");

                ViewModel.StatusMessage = $"Merge complete: {result.Added} added, {result.Updated} updated";

                MessageBox.Show(
                    message.ToString(),
                    "Merge Complete",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            else
            {
                ViewModel.StatusMessage = $"Merge failed: {result.ErrorMessage}";
                MessageBox.Show(
                    $"Merge failed:\n{result.ErrorMessage}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = $"Merge failed: {ex.Message}";
            MessageBox.Show(
                $"Merge failed:\n{ex.Message}",
                "Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private void OpenQuestRequirementsValidator_Click(object sender, RoutedEventArgs e)
    {
        // 데이터베이스가 연결되어 있는지 확인
        if (!DatabaseService.Instance.IsConnected)
        {
            MessageBox.Show(
                "Please open or create a database first.\n\nThe step 'prepare' of tools/DataRefresh makes a work directory with the published database.",
                "No Database",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var window = new QuestRequirementsView { Owner = this };
        window.Show();
    }

    private void TestMap_Click(object sender, RoutedEventArgs e)
    {
        var window = new MapEditorWindow { Owner = this };
        window.Show();
    }

    private void OpenQuestObjectiveEditor_Click(object sender, RoutedEventArgs e)
    {
        if (!DatabaseService.Instance.IsConnected)
        {
            MessageBox.Show(
                "Please open or create a database first.\n\nThe step 'prepare' of tools/DataRefresh makes a work directory with the published database.",
                "No Database",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var window = new QuestObjectiveEditorWindow { Owner = this };
        window.Show();
    }

    private void OpenMapPreview_Click(object sender, RoutedEventArgs e)
    {
        var window = new MapPreviewWindow { Owner = this };
        window.Show();
    }

    private void OpenMapTransfer_Click(object sender, RoutedEventArgs e)
    {
        var window = new MapTransferWindow { Owner = this };
        window.Show();
    }

    private void FloorSetup_Click(object sender, RoutedEventArgs e)
    {
        // 데이터베이스가 연결되어 있는지 확인
        if (!DatabaseService.Instance.IsConnected)
        {
            MessageBox.Show(
                "Please open or create a database first.",
                "No Database",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var window = new FloorSetupWindow { Owner = this };
        window.Show();
    }

    private void ScreenshotWatcherSettings_Click(object sender, RoutedEventArgs e)
    {
        // 데이터베이스가 연결되어 있는지 확인
        if (!DatabaseService.Instance.IsConnected)
        {
            MessageBox.Show(
                "Please open or create a database first.",
                "No Database",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var window = new ScreenshotWatcherSettingsDialog { Owner = this };
        window.ShowDialog();
    }
}
