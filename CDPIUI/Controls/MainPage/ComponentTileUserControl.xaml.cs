using CDPIUI.Controls.Dialogs.ComponentSettings;
using CDPIUI.Controls.ComponentSettings;
using CDPIUI.Core;
using CDPIUI.Core.ComponentServices;
using CDPIUI.Core.ComponentServices.Helpers;
using CDPIUI.Core.Store.Data;
using CDPIUI.Core.Store.Database;
using CDPIUI.Helper;

using CDPIUI.Shared;
using CDPIUI.ViewModels;
using CDPIUI.Views.Main.Components;
using CDPIUI.Views.CreateConfigUtil;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Windows.Input;
using Windows.Foundation;
using Windows.Foundation.Collections;
using WinUI3Localizer;
using static CDPIUI.Helper.UIHelper;
using ToolTip = Microsoft.UI.Xaml.Controls.ToolTip;
using ToolTipService = Microsoft.UI.Xaml.Controls.ToolTipService;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace CDPIUI.Controls.MainPage;

public enum ComponentState
{
    SetupRequired,
    Stopped,
    Runned,
    ExitedWithException,
}

public class ConfigSettingsItem
{
    public string DisplayName { get; set; }
    public string Id { get; set; }
    public bool Value { get; set; }
}


public sealed partial class ComponentTileUserControl : UserControl
{
    private ILocalizer localizer = Localizer.Get();

    public ICommand ViewOutputClickCommand { get; }
    public ICommand ViewSettingsButtonClickCommand { get; }
    public ICommand ToggleProcessButtonClickCommand { get; }

    private ComponentPresetListSubscription presetListSubscription;
    private ObservableCollection<ConfigSettingsItem> ConfigSettingsList = [];
    private ObservableCollection<FeaturesViewModel> AvailableFeaturesList = [];
    private int settingsVersion;

    

    


    public ComponentTileUserControl()
    {
        InitializeComponent();

        ViewOutputIconButton.DisplayText = localizer.GetLocalizedString("ViewOutputIconButton");
        SettingsIconButton.DisplayText = localizer.GetLocalizedString("SettingsIconButton");

        ViewOutputClickCommand = new RelayCommand(p => ViewOutputButtonClick());
        ViewSettingsButtonClickCommand = new RelayCommand(p => ViewSettingsButtonClick());
        ToggleProcessButtonClickCommand = new RelayCommand(p => ToggleProcessButtonClick());

        Loaded += ComponentTileUserControl_Loaded;

        CheckVisualState();

        this.SizeChanged += ComponentTileUserControl_SizeChanged;

        ConfigSettingsListView.ItemsSource = ConfigSettingsList;
        AdditionalFeaturesListView.ItemsSource = AvailableFeaturesList;

        StatusFontIcon.Glyph = SharedUtils.IsOsSupportedNewGlyph() ? "\uF4A5" : "\uE8B0";

        this.Unloaded += ComponentTileUserControl_Unloaded;
    }

    private void ComponentTileUserControl_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        CheckVisualState();
    }

    private void ComponentTileUserControl_Loaded(object sender, RoutedEventArgs e)
    {
        ComponentTasksManager.Instance.TaskStateUpdated += TaskUpdated;
        Init();
    }

    private void ComponentTileUserControl_Unloaded(object sender, RoutedEventArgs e)
    {
        ComponentTasksManager.Instance.TaskStateUpdated -= TaskUpdated;
        presetListSubscription?.Dispose();
        presetListSubscription = null;
        ++settingsVersion;
    }

    public void CheckVisualState()
    {
        if (ActualWidth < 400)
        {
            VisualStateManager.GoToState(this, "SmallVisualState", true);
        }
        else if (ActualWidth < 824)
        {
            VisualStateManager.GoToState(this, "MediumVisualState", true);
        }
        else
        {
            VisualStateManager.GoToState(this, "BigVisualState", true);
        }
    }

    public string StoreId
    {
        get { return (string)GetValue(StoreIdProperty); }
        set {
            if (string.Equals(value, GetValue(StoreIdProperty))) return;
            Debug.WriteLine($"Init for {value}, {GetValue(StoreIdProperty)}");
            SetValue(StoreIdProperty, value);
            if (IsLoaded) Init();
        }
    }

    public static readonly DependencyProperty StoreIdProperty =
        DependencyProperty.Register(
            nameof(StoreId), typeof(string), typeof(ComponentTileUserControl), new PropertyMetadata(string.Empty)
        );

    public string ImageUrl
    {
        get { return (string)GetValue(ImageUrlProperty); }
        set { 
            SetValue(ImageUrlProperty, value);
            MainImage.Source = new BitmapImage(new Uri(value));
        }
    }

    public static readonly DependencyProperty ImageUrlProperty =
        DependencyProperty.Register(
            nameof(ImageUrl), typeof(string), typeof(ComponentTileUserControl), new PropertyMetadata(string.Empty)
        );

    private void TaskUpdated(Tuple<string, bool> tuple)
    {
        if (tuple.Item1 != StoreId) return;
        

        PreferTaskStateActions();
    }

    private void Init()
    {
        presetListSubscription?.Dispose();
        ++settingsVersion;
        string id = StoreId;
        if (string.IsNullOrEmpty(id)) return;
        var item = DatabaseHelper.Instance.GetItemById(id);
        TitleTextBlock.Text = item?.ShortName ?? id;
        if (item == null) return;

        PreferTaskStateActions();
        TileBackgroungBorder.Background = UIHelper.HexToSolidColorBrushConverter(item.BackgroudColor);
        bool autorun = SettingsManager.Instance.GetValue<bool>(["CONFIGS", id], "usedForAutorun");
        AutorunBadgeGrid.Visibility = autorun ? Visibility.Visible : Visibility.Collapsed;
        GetAvailableFeaturesForItem();
        presetListSubscription = new(id, ConfigChooseCombobox, ToggleVisibility, InitConfigSettings);
    }

    private async void InitConfigSettings(ConfigSelectorItem selected)
    {
        int request = ++settingsVersion;
        ConfigSettingsLoadFailureTextBlock.Visibility = Visibility.Visible;
        ConfigSettingsList.Clear();
        if (selected == null) return;

        var component = ComponentItemsLoaderHelper.Instance.GetComponentHelperFromId(StoreId);
        if (component == null) return;
        try
        {
            var settings = await Task.Run(() =>
            {
                var configs = component.GetConfigHelper();
                return configs.GetVariables(selected.FileName, selected.PackId)
                    .Select(variable => new ConfigSettingsItem
                    {
                        DisplayName = configs.GetLocalizedConfigVarName(variable.name, selected.PackId),
                        Id = variable.name,
                        Value = variable.value
                    }).ToList();
            });
            if (request != settingsVersion) return;
            foreach (var setting in settings) ConfigSettingsList.Add(setting);
            if (settings.Count > 0) ConfigSettingsLoadFailureTextBlock.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            Core.Basic.Logger.Instance.CreateWarningLog(nameof(ComponentTileUserControl), ex.ToString());
        }
    }

    private void GetAvailableFeaturesForItem()
    {
        AvailableFeaturesList.Clear();
        FeaturesData.AvailableFeaturesForComponent.TryGetValue(StoreId, out var availableFeatures);
        if (availableFeatures == null) return;

        foreach (var feature in availableFeatures)
        {
            FeaturesData.AvailableComponentFeatureImages.TryGetValue(feature, out var imageSource);
            if (imageSource == null) continue;

            AvailableFeaturesList.Add(new()
            {
                DisplayName = localizer.GetLocalizedString(feature.ToString()),
                Id = feature,
                Image = new Uri(imageSource)
            });
        }
    }

    private async Task<ProcessService> GetProcessManager()
    {
        return (await ComponentTasksManager.Instance.GetTaskFromId(StoreId))?.ProcessManager;
    }

    private async void PreferTaskStateActions()
    {
        bool isRunned = await ComponentTasksManager.Instance.IsTaskRunned(StoreId);

        if (isRunned)
        {
            StateToggleButton.DisplayText = localizer.GetLocalizedString("Stop");
            ShowComponentState(ComponentState.Runned);
        }
        else
        {
            StateToggleButton.DisplayText = localizer.GetLocalizedString("Start");
            CheckComponentState();
        }

        StateToggleButton.Checked = isRunned;
    }

    private async void ToggleProcessButtonClick()
    {
        bool isRunned = await ComponentTasksManager.Instance.IsTaskRunned(StoreId);

        if (!isRunned)
        {
            _ = ComponentTasksManager.Instance.CreateAndRunNewTask(StoreId);
        }
        else
        {
            await ComponentTasksManager.Instance.StopTask(StoreId);
        }
    }

    private async void CheckComponentState()
    {
        ShowComponentState(await GetComponentState());
    }

    private async Task<ComponentState> GetComponentState()
    {
        ProcessService processManager = await GetProcessManager();
        if (processManager == null) return ComponentState.SetupRequired;

        if (processManager.IsErrorHappens)
        {
            return ComponentState.ExitedWithException;
        }
        else if (processManager.IsProcessRunning)
        {
            return ComponentState.Runned;
        }
        else
        {
            return ComponentState.Stopped;
        }
    }

    private void ShowComponentState(ComponentState componentState)
    {
        switch (componentState)
        {
            case ComponentState.SetupRequired:
                BackgroundStatusFontIcon.Foreground = (SolidColorBrush)Application.Current.Resources["SystemFillColorSolidNeutralBrush"];
                ForegroundStatusFontIcon.Glyph = "\uE713";
                ForegroundStatusFontIcon.FontSize = 22;
                SetStatusToolTip(localizer.GetLocalizedString("ComponentStatusSetupRequired"));
                break;
            case ComponentState.Stopped:
                BackgroundStatusFontIcon.Foreground = (SolidColorBrush)Application.Current.Resources["SystemFillColorCriticalBrush"];
                ForegroundStatusFontIcon.Glyph = "\uE7E8";
                ForegroundStatusFontIcon.FontSize = 20;
                SetStatusToolTip(localizer.GetLocalizedString("ComponentStatusStopped"));
                break;
            case ComponentState.Runned:
                BackgroundStatusFontIcon.Foreground = (SolidColorBrush)Application.Current.Resources["SystemFillColorSuccessBrush"];
                ForegroundStatusFontIcon.Glyph = "\uF13E";
                ForegroundStatusFontIcon.FontSize = 28;
                SetStatusToolTip(localizer.GetLocalizedString("ComponentStatusStarted"));
                break;
            case ComponentState.ExitedWithException:
                BackgroundStatusFontIcon.Foreground = (SolidColorBrush)Application.Current.Resources["SystemFillColorCautionBrush"];
                ForegroundStatusFontIcon.Glyph = "\uE7BA";
                ForegroundStatusFontIcon.FontSize = 18;
                SetStatusToolTip(localizer.GetLocalizedString("ComponentStatusExceptionHappens"));
                break;
        }
    }

    private void SetStatusToolTip(string text)
    {
        ToolTip toolTip = new();
        toolTip.Content = text;
        ToolTipService.SetToolTip(StatusGrid, toolTip);
    }

    private async void ViewOutputButtonClick()
    {
        var window = await ((App)Application.Current).UnsafeCreateNewWindow<ViewWindow>(id: StoreId);
    }

    private async void ViewSettingsButtonClick()
    {
        var window = await ((App)Application.Current).SafeCreateNewWindow<ModernMainWindow>();
        window.NavView_Navigate(typeof(ViewComponentSettingsPage), 
            new NameValueCollection()
                {
                    { "componentId", StoreId }
                }, 
                new DrillInNavigationTransitionInfo());
    }

    private void ToggleVisibility(bool visible)
    {
        if (!visible)
        {
            ContentStackPanel.Visibility = Visibility.Collapsed;
            ErrorStackPanel.Visibility = Visibility.Visible;
        }
        else
        {
            ContentStackPanel.Visibility = Visibility.Visible;
            ErrorStackPanel.Visibility = Visibility.Collapsed;
        }
    }

    private async void ConfigSettingToggleSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleSwitch { DataContext: ConfigSettingsItem item } toggle ||
            !ConfigSettingsList.Contains(item) || item.Value == toggle.IsOn ||
            ConfigChooseCombobox.SelectedItem is not ConfigSelectorItem sel) return;

        var component = ComponentItemsLoaderHelper.Instance.GetComponentHelperFromId(StoreId);
        if (component == null) return;
        item.Value = toggle.IsOn;
        component.GetConfigHelper().ChangeVariableValue(sel.FileName, sel.PackId, item.Id, item.Value);

        if (await ComponentTasksManager.Instance.IsTaskRunned(StoreId)) _ = ComponentTasksManager.Instance.RestartTask(StoreId);
    }

    private async void AvailableFeaturesButton_Click(object sender, RoutedEventArgs e)
    {
        var action = (AvailableComponentFeatures)((Button)sender).Tag;
        switch (action)
        {
            case AvailableComponentFeatures.SetupProxy:
                _ = ((App)Application.Current).SafeCreateNewWindow<ProxySetupUtilWindow>();
                break;
            case AvailableComponentFeatures.AutoSelectConfig:
                CreateConfigUtilWindow gwindow = await ((App)Application.Current).SafeCreateNewWindow<CreateConfigUtilWindow>();
                gwindow.TargetStoreId = StoreId;
                break;
            case AvailableComponentFeatures.CreateConfig:
                await ConfigMakerWindow.CreateForComponentAsync(StoreId);
                break;
            case AvailableComponentFeatures.ExploreNewConfigs:
                StoreWindow window = await ((App)Application.Current).SafeCreateNewWindow<StoreWindow>();
                window.NavigateSubPage(typeof(Views.Store.CategoryViewPage),
                    new NameValueCollection() {
                        { "categoryId", "C002CS" }
                    }, 
                    new SuppressNavigationTransitionInfo());
                break;
            case AvailableComponentFeatures.VisitForum:
                UrlOpenHelper.LaunchComponentForumUrl(StoreId);
                break;
            case AvailableComponentFeatures.ConnectTgWsProxy:
                ConnectTelegramProxyContentDialog dialog = new()
                {
                    XamlRoot = this.XamlRoot,
                };
                await dialog.ShowAsync();
                break;
        }
    }

    private void GoToComponentSettings_Click(object sender, RoutedEventArgs e)
    {
        ViewSettingsButtonClick();
    }
}
