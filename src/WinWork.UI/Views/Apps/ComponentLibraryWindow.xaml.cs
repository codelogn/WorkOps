using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;
using WinWork.UI.Utils;

namespace WinWork.UI.Views.Apps;

public partial class ComponentLibraryWindow : Window
{
    private readonly IComponentTypeService _componentTypeService;
    private ObservableCollection<ComponentType> _allComponents = new();
    public ObservableCollection<ComponentType> DisplayedComponents { get; set; } = new();

    public ComponentLibraryWindow(IComponentTypeService componentTypeService)
    {
        InitializeComponent();
        _componentTypeService = componentTypeService;
        
        // Apply consistent styling
        try
        {
            var settingsService = (App.Current as App)?.Services?.GetService(typeof(ISettingsService)) as ISettingsService;
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
        }
        catch { }
        
        ComponentsListView.ItemsSource = DisplayedComponents;
        Loaded += ComponentLibraryWindow_Loaded;
    }

    private async void ComponentLibraryWindow_Loaded(object sender, RoutedEventArgs e)
    {
        await LoadComponentsAsync();
    }

    private async System.Threading.Tasks.Task LoadComponentsAsync()
    {
        try
        {
            var components = await _componentTypeService.GetAllComponentTypesAsync();
            _allComponents = new ObservableCollection<ComponentType>(components);
            
            ApplyFilter();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to load components:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ApplyFilter()
    {
        DisplayedComponents.Clear();
        
        var selectedCategory = (CategoryFilter.SelectedItem as ComboBoxItem)?.Content?.ToString();
        
        var filteredComponents = selectedCategory == "All Categories"
            ? _allComponents
            : _allComponents.Where(c => c.Category == selectedCategory);

        foreach (var component in filteredComponents)
        {
            DisplayedComponents.Add(component);
        }
    }

    private void CategoryFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ApplyFilter();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await LoadComponentsAsync();
    }

    private void ViewDetails_Click(object sender, RoutedEventArgs e)
    {
        var selected = ComponentsListView.SelectedItem as ComponentType;
        if (selected == null)
        {
            MessageBox.Show("Please select a component to view details.", 
                "No Selection", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var details = $"Name: {selected.DisplayName}\n" +
                     $"Category: {selected.Category}\n" +
                     $"Description: {selected.Description}\n" +
                     $"Executor Class: {selected.ExecutorClass}\n" +
                     $"Status: {(selected.IsEnabled ? "Enabled" : "Disabled")}\n" +
                     $"Created: {selected.CreatedAt:yyyy-MM-dd HH:mm}";

        MessageBox.Show(details, "Component Details", 
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async void Enable_Click(object sender, RoutedEventArgs e)
    {
        var selected = ComponentsListView.SelectedItem as ComponentType;
        if (selected == null)
        {
            MessageBox.Show("Please select a component to enable.", 
                "No Selection", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (selected.IsEnabled)
        {
            MessageBox.Show("This component is already enabled.", 
                "Already Enabled", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            selected.IsEnabled = true;
            await _componentTypeService.UpdateComponentTypeAsync(selected);
            
            MessageBox.Show("Component enabled successfully.", 
                "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            
            await LoadComponentsAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to enable component:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Disable_Click(object sender, RoutedEventArgs e)
    {
        var selected = ComponentsListView.SelectedItem as ComponentType;
        if (selected == null)
        {
            MessageBox.Show("Please select a component to disable.", 
                "No Selection", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!selected.IsEnabled)
        {
            MessageBox.Show("This component is already disabled.", 
                "Already Disabled", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show(
            $"Are you sure you want to disable '{selected.DisplayName}'?\n\nApps using this component may not work correctly.", 
            "Confirm Disable", 
            MessageBoxButton.YesNo, 
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
            return;

        try
        {
            selected.IsEnabled = false;
            await _componentTypeService.UpdateComponentTypeAsync(selected);
            
            MessageBox.Show("Component disabled successfully.", 
                "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            
            await LoadComponentsAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to disable component:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // Window control methods
    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            MaximizeButton_Click(sender, e);
        }
        else
        {
            DragMove();
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            WindowState = WindowState.Normal;
            MaximizeButton.Tag = "🗖";
            MainBorder.CornerRadius = new CornerRadius(12);
        }
        else
        {
            WindowState = WindowState.Maximized;
            MaximizeButton.Tag = "🗗";
            MainBorder.CornerRadius = new CornerRadius(0);
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
