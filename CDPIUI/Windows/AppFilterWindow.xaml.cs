using CDPIUI.AddOns.AppFilter;
using CDPIUI.Commands;
using CDPIUI.Controls.Dialogs.ProxySetupUtil;
using CDPIUI.Core;
using CDPIUI.Core.Basic;
using CDPIUI.Core.ComponentServices;
using CDPIUI.Core.Proxy;
using CDPIUI.Core.Store;
using CDPIUI.Core.Store.Database;
using CDPIUI.Default;
using CDPIUI.Helper;
using CDPIUI.Helper.AddOns.AppFilter;
using CDPIUI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using WinUI3Localizer;

namespace CDPIUI;

public sealed partial class AppFilterWindow : TemplateWindow
{
    private readonly ILocalizer localizer = Localizer.Get();
    private readonly Dictionary<string, InstalledAppItem> appsByProcess = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> selectedNames = new(StringComparer.OrdinalIgnoreCase);
    private AppFilterSettings saved;
    private bool initialized;
    private bool closed;
    private bool refreshingComponents;
    private bool refreshingSelection;
    private bool selectedOnly;
    private bool catalogLoaded;
    private bool loadingCatalog;
    private bool catalogFailed;
    private bool saving;
    private bool pickerOpen;
    private string SelectedId => (ComponentsBox.SelectedItem as ViewComponentModel)?.StoreId;
    private bool IsSupported => SelectedId == Zapret2AppFilter.ComponentId &&
        Zapret2AppFilter.IsSupported(DatabaseHelper.Instance.GetItemById(SelectedId));

    public AppFilterWindow()
    {
        InitializeComponent();
        CustomTitleBarUserControl = TitleBarUserControl;
        IconUri = @"Assets/Icons/AppFilter.ico";
        DisableResizeFeature();

        saved = Zapret2AppFilter.Load(SettingsManager.Instance) ?? new AppFilterSettings(false, false, []);
        foreach (string input in saved.Applications)
        {
            string name = Zapret2AppFilter.GetProcessName(input);
            if (name == null || !selectedNames.Add(name)) continue;
            appsByProcess[name] = CreateManualApp(name, name);
        }
        SelectedAppsRadio.IsChecked = saved.Enabled;
        SystemRadio.IsChecked = !saved.Enabled;
        KeepLists.IsChecked = !saved.ReplaceSiteLists;
        ReplaceLists.IsChecked = saved.ReplaceSiteLists;
        initialized = true;
        Localize();
        RefreshComponents();
        StoreHelper.Instance.ItemActionsStopped += StoreChanged;
        StoreHelper.Instance.ItemRemoved += StoreChanged;
        localizer.LanguageChanged += LanguageChanged;
        Closed += WindowClosed;
    }

    private void WindowClosed(object sender, WindowEventArgs args)
    {
        closed = true;
        StoreHelper.Instance.ItemActionsStopped -= StoreChanged;
        StoreHelper.Instance.ItemRemoved -= StoreChanged;
        localizer.LanguageChanged -= LanguageChanged;
    }

    private void LanguageChanged(object sender, LanguageChangedEventArgs e) => Localize();

    private void Localize()
    {
        WindowTitle = localizer.GetLocalizedString("/Help/AppFilter");
        ComponentStep.Header = localizer.GetLocalizedString("AppFilterAction");
        ComponentStep.Description = localizer.GetLocalizedString("AppFilterComponentDescription");
        CompleteStep.Header = localizer.GetLocalizedString("Ready");
        SystemCard.Header = $"{localizer.GetLocalizedString("SetupForEntireSystemTextBlock")} ({localizer.GetLocalizedString("CL_PriorityDefault").ToLowerInvariant()})";
        AutomationProperties.SetName(SelectedAppsRadio, SelectedAppsCard.Header?.ToString() ?? WindowTitle);
        AutomationProperties.SetName(SystemRadio, SystemCard.Header?.ToString() ?? WindowTitle);
        StoreButton.Content = localizer.GetLocalizedString("AppFeatureStoreOpenLink");
        SaveButton.Content = localizer.GetLocalizedString("Save");
        RestartButton.Content = localizer.GetLocalizedString("CL_ActionRestartComponent");
        SavedNotice.Message = localizer.GetLocalizedString(saved.Enabled ? "AppFilterSaved" : "AppFilterDisabled");
        VersionNotice.Message = string.Format(localizer.GetLocalizedString("AppFilterRequiresVersion"),
            Zapret2AppFilter.MinimumVersion);
        SummaryCard.Header = localizer.GetLocalizedString("ApplicationListTextBlock");
        UpdateCurrentNotice();
        UpdateApplicationList();
        UpdateButtons();
        if (Steps.SelectedItem != null) Steps.GoTo(Steps.SelectedItem);
    }

    private void UpdateCurrentNotice()
    {
        CurrentNotice.Title = localizer.GetLocalizedString("AppFilterCurrentTitle");
        CurrentNotice.Message = saved.Enabled
            ? string.Format(localizer.GetLocalizedString(saved.ReplaceSiteLists
                ? "AppFilterCurrentReplace" : "AppFilterCurrentKeep"), saved.Applications.Length)
            : localizer.GetLocalizedString("AppFilterCurrentSystem");
    }

    private void StoreChanged(string id)
    {
        if (id == Zapret2AppFilter.ComponentId || ProxyHelper.ProxyLikeComponents.Contains(id))
            DispatcherQueue.TryEnqueue(() => { if (!closed) RefreshComponents(); });
    }

    private void RefreshComponents()
    {
        string previous = SelectedId;
        ObservableCollection<ViewComponentModel> installed = [];
        UIHelper.LoadInstalledComponentsList(installed);
        var components = installed.Where(item => item.StoreId == Zapret2AppFilter.ComponentId ||
            ProxyHelper.ProxyLikeComponents.Contains(item.StoreId)).ToList();
        refreshingComponents = true;
        try
        {
            ComponentsBox.ItemsSource = components;
            ComponentsBox.SelectedItem = components.FirstOrDefault(item => item.StoreId == previous)
                ?? components.FirstOrDefault(item => item.StoreId == Zapret2AppFilter.ComponentId)
                ?? components.FirstOrDefault();
            ComponentsBox.Visibility = components.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        finally { refreshingComponents = false; }
        UpdateAvailability();
    }

    private void ComponentChanged(object sender, SelectionChangedEventArgs e)
    {
        if (initialized && !refreshingComponents) UpdateAvailability();
    }

    private void UpdateAvailability()
    {
        bool proxy = SelectedId != null && ProxyHelper.ProxyLikeComponents.Contains(SelectedId);
        bool supported = IsSupported;
        ProxyCard.Visibility = proxy ? Visibility.Visible : Visibility.Collapsed;
        FilterActions.Visibility = supported ? Visibility.Visible : Visibility.Collapsed;
        VersionNotice.IsOpen = !proxy && !supported;
        if (!supported && (Steps.SelectedItem == ApplicationsStep || Steps.SelectedItem == RulesStep))
            Steps.GoTo(ComponentStep);
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        if (!initialized || closed) return;
        bool first = Steps.SelectedItem == null || Steps.SelectedItem == ComponentStep;
        bool apps = Steps.SelectedItem == ApplicationsStep;
        bool rules = Steps.SelectedItem == RulesStep;
        bool complete = Steps.SelectedItem == CompleteStep;
        bool supported = IsSupported;
        NextButton.Content = localizer.GetLocalizedString(first && SystemRadio.IsChecked == true
            ? "Save" : "AppFilterNext");
        NextButton.IsEnabled = !saving && supported && (first || selectedNames.Count > 0);
        SaveButton.IsEnabled = !saving && supported && selectedNames.Count > 0;
        BackButton.IsEnabled = !saving;
        CloseButton.IsEnabled = !saving;
        Actions.SetButtonVisibilities(
            (BackButton, apps || rules ? Visibility.Visible : Visibility.Collapsed),
            (CloseButton, first || complete ? Visibility.Visible : Visibility.Collapsed),
            (NextButton, first && supported || apps ? Visibility.Visible : Visibility.Collapsed),
            (SaveButton, rules ? Visibility.Visible : Visibility.Collapsed));
    }

    private void ScopeChanged(object sender, RoutedEventArgs e) => UpdateButtons();

    private void SelectedApps_Click(object sender, RoutedEventArgs e)
    {
        SelectedAppsRadio.IsChecked = true;
        UpdateButtons();
    }

    private void SystemCard_Click(object sender, RoutedEventArgs e)
    {
        SystemRadio.IsChecked = true;
        UpdateButtons();
    }

    private async void NextButton_Click(object sender, RoutedEventArgs e)
    {
        UpdateAvailability();
        if (!IsSupported || saving) return;
        if (Steps.SelectedItem == ComponentStep || Steps.SelectedItem == null)
        {
            if (SystemRadio.IsChecked == true)
            {
                // Turning the filter off keeps the last saved app list and mode.
                await SaveAsync(saved with { Enabled = false });
                return;
            }
            Steps.GoTo(ApplicationsStep);
            UpdateApplicationList();
            UpdateButtons();
            await LoadAppsAsync();
        }
        else if (Steps.SelectedItem == ApplicationsStep && selectedNames.Count > 0)
        {
            UpdateApplicationList();
            Steps.GoTo(RulesStep);
            UpdateButtons();
        }
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (saving) return;
        if (Steps.SelectedItem == RulesStep)
        {
            Steps.GoTo(ApplicationsStep);
            UpdateApplicationList();
        }
        else if (Steps.SelectedItem == ApplicationsStep)
            Steps.GoTo(ComponentStep);
        UpdateAvailability();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
    private void StoreButton_Click(object sender, RoutedEventArgs e) =>
        CommandsHandler.HandleCommand($"cdpiui://Store/Catalog/{Zapret2AppFilter.ComponentId}");

    private async void ProxyCard_Click(object sender, RoutedEventArgs e)
    {
        if (!await Views.SetupProxy.MainPage.EnsureProxiFyreInstalledAsync()) return;
        if (closed) return;
        var window = await ((App)Application.Current).SafeCreateNewWindow<ProxySetupUtilWindow>();
        if (window.MainFrame.Content is not Views.SetupProxy.ProxiFyreSetupPage)
            window.NavigateToPageWithParameter(typeof(Views.SetupProxy.ProxiFyreSetupPage));
    }

    private static InstalledAppItem CreateManualApp(string name, string path) =>
        new(Path.GetFileNameWithoutExtension(name), path, name, null);

    private async Task LoadAppsAsync()
    {
        if (closed || loadingCatalog || catalogLoaded) return;
        loadingCatalog = true;
        catalogFailed = false;
        UpdateApplicationList();
        try
        {
            var installed = await InstalledAppsCatalog.GetAsync();
            if (closed) return;
            foreach (var app in installed.GroupBy(item => item.ProcessName, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First()))
                appsByProcess[app.ProcessName] = app;
            catalogLoaded = true;
        }
        catch (Exception exception)
        {
            Logger.Instance.CreateErrorLog(nameof(AppFilterWindow), exception.ToString());
            catalogFailed = true;
        }
        finally
        {
            loadingCatalog = false;
            if (!closed) UpdateApplicationList();
        }
    }

    private async void Retry_Click(object sender, RoutedEventArgs e) => await LoadAppsAsync();

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (initialized && !closed) UpdateApplicationList();
    }

    private void AllApps_Click(object sender, RoutedEventArgs e)
    {
        selectedOnly = false;
        UpdateApplicationList();
    }

    private void SelectedOnly_Click(object sender, RoutedEventArgs e)
    {
        selectedOnly = true;
        UpdateApplicationList();
    }

    private void UpdateApplicationList()
    {
        if (!initialized || closed) return;
        string query = SearchBox.Text.Trim();
        var visible = appsByProcess.Values.Where(app =>
            (!selectedOnly || selectedNames.Contains(app.ProcessName)) &&
            (query.Length == 0 || app.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || app.ProcessName.Contains(query, StringComparison.OrdinalIgnoreCase)
                || app.FullPath.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();

        // Selection is stored by process name, independently of filtered rows.
        // Re-select visible entries without treating filtering as user interaction.
        refreshingSelection = true;
        try
        {
            AppsList.ItemsSource = visible;
            foreach (var item in visible.Where(app => selectedNames.Contains(app.ProcessName)))
                AppsList.SelectedItems.Add(item);
        }
        finally { refreshingSelection = false; }

        AllAppsButton.IsChecked = !selectedOnly;
        SelectedAppsButton.IsChecked = selectedOnly;
        LoadingRing.IsActive = loadingCatalog;
        LoadingRing.Visibility = loadingCatalog ? Visibility.Visible : Visibility.Collapsed;
        RetryButton.Visibility = catalogFailed ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Visibility = visible.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = localizer.GetLocalizedString(loadingCatalog && !selectedOnly ? "AppFilterLoadingApps"
            : catalogFailed && !selectedOnly ? "AppFilterLoadFailed"
            : query.Length != 0 ? "AppFilterNoMatches"
            : selectedOnly ? "AppFilterNothingSelected" : "NoContentToDisplay");
        UpdateSelectionSummary();
    }

    private void AppsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!initialized || refreshingSelection || closed) return;
        foreach (InstalledAppItem item in e.RemovedItems.OfType<InstalledAppItem>())
            selectedNames.Remove(item.ProcessName);
        foreach (InstalledAppItem item in e.AddedItems.OfType<InstalledAppItem>())
            selectedNames.Add(item.ProcessName);
        UpdateSelectionSummary();
        UpdateButtons();
        if (selectedOnly && e.RemovedItems.Count > 0)
            DispatcherQueue.TryEnqueue(() => { if (selectedOnly && !closed) UpdateApplicationList(); });
    }

    private void UpdateSelectionSummary()
    {
        SelectedAppsButton.Content = string.Format(localizer.GetLocalizedString("AppFilterSelectedCount"), selectedNames.Count);
        AppListStatus.Text = loadingCatalog ? localizer.GetLocalizedString("AppFilterLoadingApps")
            : catalogFailed ? localizer.GetLocalizedString("AppFilterLoadFailed")
            : selectedNames.Count == 0 ? localizer.GetLocalizedString("AppFilterNothingSelected")
            : string.Format(localizer.GetLocalizedString("AppFilterSelectedCount"), selectedNames.Count);
        SummaryCard.Description = SelectAppContentDialog.DescribeApplications(selectedNames.OrderBy(name => name,
            StringComparer.OrdinalIgnoreCase));
    }

    private bool CanEditApps => !closed && IsSupported && Steps.SelectedItem == ApplicationsStep;
    private bool CanAddProcess(string name) => name != null && !selectedNames.Contains(name);

    private void AddManualApp(string input)
    {
        string name = Zapret2AppFilter.GetProcessName(input);
        if (!CanEditApps || !CanAddProcess(name)) return;
        if (!appsByProcess.ContainsKey(name))
            appsByProcess[name] = CreateManualApp(name, input);
        selectedNames.Add(name);
        // Show the newly selected item even if the previous search would hide it.
        selectedOnly = true;
        SearchBox.Text = string.Empty;
        UpdateApplicationList();
        UpdateButtons();
    }

    private async void Manual_Click(object sender, RoutedEventArgs e)
    {
        if (!CanEditApps || pickerOpen) return;
        pickerOpen = true;
        try
        {
            var input = new TextBox
            {
                Header = localizer.GetLocalizedString("AppFilterProcessName"),
                PlaceholderText = "example.exe"
            };
            var hint = new TextBlock { TextWrapping = TextWrapping.Wrap };
            var content = new StackPanel { Spacing = 8 };
            content.Children.Add(input);
            content.Children.Add(hint);
            var dialog = new ContentDialog
            {
                XamlRoot = Content.XamlRoot,
                Title = localizer.GetLocalizedString("AppFilterManualTitle"),
                PrimaryButtonText = localizer.GetLocalizedString("AppFilterAdd"),
                CloseButtonText = localizer.GetLocalizedString("AppFilterCancel"),
                DefaultButton = ContentDialogButton.Primary,
                IsPrimaryButtonEnabled = false,
                Content = content
            };
            void Validate()
            {
                string name = Zapret2AppFilter.GetProcessName(input.Text);
                dialog.IsPrimaryButtonEnabled = CanAddProcess(name);
                hint.Text = string.IsNullOrWhiteSpace(input.Text)
                    ? localizer.GetLocalizedString("AppFilterManualHint")
                    : name == null ? localizer.GetLocalizedString("AppFilterInvalidName")
                    : selectedNames.Contains(name) ? localizer.GetLocalizedString("AppFilterDuplicateName")
                    : string.Format(localizer.GetLocalizedString("AppFilterProcessPreview"), name);
            }
            input.TextChanged += (_, _) => Validate();
            Validate();
            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
                AddManualApp(input.Text);
        }
        catch (Exception exception)
        {
            Logger.Instance.CreateErrorLog(nameof(AppFilterWindow), exception.ToString());
        }
        finally { pickerOpen = false; }
    }

    private async void File_Click(object sender, RoutedEventArgs e)
    {
        if (!CanEditApps || pickerOpen) return;
        pickerOpen = true;
        try
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker();
            picker.FileTypeFilter.Add(".exe");
            picker.FileTypeFilter.Add(".com");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            var file = await picker.PickSingleFileAsync();
            if (file != null && CanEditApps)
            {
                // If already selected, keep the selected list visible rather than creating a duplicate.
                if (CanAddProcess(Zapret2AppFilter.GetProcessName(file.Path)))
                    AddManualApp(file.Path);
                else
                {
                    selectedOnly = true;
                    SearchBox.Text = string.Empty;
                    UpdateApplicationList();
                }
            }
        }
        catch (Exception exception)
        {
            Logger.Instance.CreateErrorLog(nameof(AppFilterWindow), exception.ToString());
        }
        finally { pickerOpen = false; }
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (Steps.SelectedItem != RulesStep) return;
        await SaveAsync(new AppFilterSettings(true, ReplaceLists.IsChecked == true,
            selectedNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray()));
    }

    private async Task SaveAsync(AppFilterSettings filter)
    {
        if (closed || saving || !IsSupported || filter.Enabled && selectedNames.Count == 0) return;
        saving = true;
        UpdateButtons();
        try
        {
            Zapret2AppFilter.Save(SettingsManager.Instance, filter);
            saved = filter;
            UpdateCurrentNotice();
            SavedNotice.Message = localizer.GetLocalizedString(saved.Enabled ? "AppFilterSaved" : "AppFilterDisabled");
            RestartButton.Visibility = Visibility.Collapsed;
            RestartButton.IsEnabled = true;
            RestartErrorNotice.IsOpen = false;
            Steps.GoTo(CompleteStep);
            UpdateButtons();
            try
            {
                bool running = await ComponentTasksManager.Instance.IsTaskRunned(Zapret2AppFilter.ComponentId);
                if (!closed && running) RestartButton.Visibility = Visibility.Visible;
            }
            catch (Exception exception)
            {
                Logger.Instance.CreateErrorLog(nameof(AppFilterWindow), exception.ToString());
            }
        }
        catch (Exception exception)
        {
            Logger.Instance.CreateErrorLog(nameof(AppFilterWindow), exception.ToString());
            if (!closed)
            {
                var dialog = new ContentDialog
                {
                    XamlRoot = Content.XamlRoot,
                    Title = localizer.GetLocalizedString("ErrorOccurred"),
                    Content = localizer.GetLocalizedString("AppFilterSaveFailed"),
                    CloseButtonText = localizer.GetLocalizedString("AppFilterCancel")
                };
                await dialog.ShowAsync();
            }
        }
        finally
        {
            saving = false;
            UpdateButtons();
        }
    }

    private async void RestartButton_Click(object sender, RoutedEventArgs e)
    {
        RestartButton.IsEnabled = false;
        RestartErrorNotice.IsOpen = false;
        try
        {
            var tasks = ComponentTasksManager.Instance;
            if (await tasks.IsTaskRunned(Zapret2AppFilter.ComponentId))
                await tasks.RestartTask(Zapret2AppFilter.ComponentId);
            if (!closed) Close();
        }
        catch (Exception exception)
        {
            Logger.Instance.CreateErrorLog(nameof(AppFilterWindow), exception.ToString());
            if (closed) return;
            RestartErrorNotice.Message = localizer.GetLocalizedString("AppFilterRestartFailed");
            RestartErrorNotice.IsOpen = true;
            RestartButton.IsEnabled = true;
        }
    }
}
