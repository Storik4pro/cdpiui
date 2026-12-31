using CDPIUI.Core.Basic;
using CDPIUI.Default;
using CDPIUI.Helper.AddOns.AppFilter;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using WinUI3Localizer;

namespace CDPIUI;

public sealed partial class InstalledAppsWindow : TemplateWindow
{
    private IReadOnlyList<InstalledAppItem> apps;
    private Func<string, bool> canAdd;
    private InstalledAppItem selected;
    private bool closed;

    public InstalledAppsWindow()
    {
        InitializeComponent();
        WindowTitle = Localizer.Get().GetLocalizedString("SelectApplicationManually");
        IconUri = @"Assets/favicon.ico";
        CustomTitleBarUserControl = TitleBarControl;
        DisableResizeFeature();
        Closed += (_, _) => closed = true;
    }

    internal static async Task<InstalledAppItem> PickAsync(AppFilterWindow owner, Func<string, bool> canAdd)
    {
        var app = (App)Application.Current;
        var picker = await app.UnsafeCreateNewWindow<InstalledAppsWindow>(activate: false);
        picker.canAdd = canAdd;
        var completion = app.ShowWindowModalAsync(picker, owner);
        App.ActivateWindow(picker);
        await completion;
        return picker.selected;
    }

    private async void LoadApps(object sender, RoutedEventArgs e)
    {
        LoadingRing.IsActive = true;
        RetryButton.Visibility = StatusText.Visibility = Visibility.Collapsed;
        try
        {
            apps = await InstalledAppsCatalog.GetAsync();
            if (!closed) FilterApps();
        }
        catch (Exception exception)
        {
            Logger.Instance.CreateErrorLog(nameof(InstalledAppsWindow), exception.ToString());
            if (closed) return;
            StatusText.Text = Localizer.Get().GetLocalizedString("ErrorOccurred");
            RetryButton.Visibility = StatusText.Visibility = Visibility.Visible;
        }
        finally
        {
            if (!closed) LoadingRing.IsActive = false;
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (apps != null) FilterApps();
    }

    private void FilterApps()
    {
        string query = SearchBox.Text.Trim();
        var visible = query.Length == 0 ? apps : apps.Where(app =>
            app.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            app.FullPath.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        AppsList.ItemsSource = visible;
        StatusText.Text = Localizer.Get().GetLocalizedString("NoContentToDisplay");
        StatusText.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AppsList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        AddButton.IsEnabled = AppsList.SelectedItem is InstalledAppItem app && canAdd(app.ProcessName);

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (AppsList.SelectedItem is not InstalledAppItem app || !canAdd(app.ProcessName)) return;
        selected = app;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
}
