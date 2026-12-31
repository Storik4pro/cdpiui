using CDPIUI.Controls.ComponentSettings;
using CDPIUI.Controls.Default;
using CDPIUI.AddOns.AppFilter;
using CDPIUI.Controls.Dialogs;
using CDPIUI.Controls.Dialogs.ComponentSettings;
using CDPIUI.Controls.Dialogs.Universal;
using CDPIUI.Core;
using CDPIUI.Core.ComponentServices;
using CDPIUI.Core.ComponentServices.Configuration;
using CDPIUI.Core.ComponentServices.Helpers;
using CDPIUI.Core.ComponentServices.Helpers.Configuration;
using CDPIUI.Core.Features;
using CDPIUI.Core.Proxy;
using CDPIUI.Core.Store.Data;
using CDPIUI.Core.Store.Database;
using CDPIUI.Core.System;
using CDPIUI.Helper;
using CDPIUI.Shared.Extentions;
using CDPIUI.Shared.Models;
using CDPIUI.Views.CreateConfigUtil;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using WinUI3Localizer;
using static CDPIUI.Helper.UIHelper;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace CDPIUI.Views.Main.Components
{
    public sealed partial class DefaultComponentSettingsPage : TemplatePage
    {
        private string ComponentId = string.Empty;
        private int settingsVersion;

        private readonly ObservableCollection<UIElement> _tiles = new();

        private bool ShowAnim = true;
        private ILocalizer localizer = Localizer.Get();
        public DefaultComponentSettingsPage()
        {
            InitializeComponent();

            Loaded += PresetPage_Loaded;
            Unloaded += PresetPage_Unloaded;

            StaggeredRepeater.ItemsSource = _tiles;

            DataContext = this;
            ToggleLoading(true);
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            if (Parameter != null)
            {
                ComponentId = Parameter.Get("componentId") ?? string.Empty;
                EmptyPlaceholder.StoreId = ComponentId;
            }

        }

        private async void RefreshSettingsTiles(ConfigSelectorItem selected)
        {
            int request = ++settingsVersion;
            _tiles.Clear();
            HelpfulLinksControl.Visibility = Visibility.Collapsed;
            SetupAsProxyHelpfulLink.IsVisible = ProxyHelper.ProxyLikeComponents.Contains(ComponentId);
            if (selected == null) return;
            var component = ComponentItemsLoaderHelper.Instance.GetComponentHelperFromId(ComponentId);
            if (component == null) return;

            try
            {
                var tiles = await Task.Run(() => BuildSettingsTiles(selected, component));
                if (request != settingsVersion) return;
                foreach (var tile in tiles)
                    _tiles.Add(CreateSettingTile(tile, HandleSettingTileElementClick));
                HelpfulLinksControl.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                Core.Basic.Logger.Instance.CreateWarningLog(nameof(DefaultComponentSettingsPage), ex.ToString());
            }
        }

        private List<SettingsTile> BuildSettingsTiles(ConfigSelectorItem sel, ComponentHelper componentHelper)
        {
            List<SettingsTile> tiles = [];
            bool _flag;
            List<VariableItem> variables = componentHelper.GetConfigHelper().GetVariables(sel.FileName, sel.PackId);
            List<CommaVariableItem> commaVariables = componentHelper.GetConfigHelper()
                .GetCommaVariables(sel.FileName, sel.PackId);
            List<string> toggleLists = componentHelper.GetConfigHelper().GetToggleLists(sel.FileName, sel.PackId);

            if (variables.Count > 0 || toggleLists.Count > 0)
            {

                SettingsTile variablesItem = new()
                {
                    IconGlyph = "\uE713",
                    Title = localizer.GetLocalizedString("/SettingTiles/AvailableSettings"),
                    Description = localizer.GetLocalizedString("/SettingTiles/SetupConfig")
                };

                _flag = false;
                foreach (var variable in variables)
                {
                    SettingsTileItem settingsTileItem = new()
                    {
                        Title = $"{componentHelper.GetConfigHelper().GetLocalizedConfigVarName(variable.name, sel.PackId)}",
                        ShowTopRectangle = _flag,
                    };

                    settingsTileItem.Contents.Add(new SettingTileContentDefinition
                    {
                        ContentType = SettingTileContentType.ToggleSwitch,
                        VariableName = variable.name,
                        InitialToggleState = variable.value,
                        PackId = sel.PackId,
                        FileName = sel.FileName,
                    });

                    variablesItem.Items.Add(settingsTileItem);

                    _flag = true;
                }
                tiles.Add(variablesItem);
            }

            List<SiteListItem> list = componentHelper.GetConfigHelper().GetSiteListItems(sel.FileName, sel.PackId, ignoreNull: true);
            if (list.Count > 0)
            {
                SettingsTile sitelistTile = new()
                {
                    IconGlyph = "\uE7C3",
                    Title = localizer.GetLocalizedString("/SettingTiles/UsedSiteLists"),
                    Description = localizer.GetLocalizedString("/SettingTiles/UsedSiteListsTip")
                };

                _flag = false;
                foreach (SiteListItem item in list)
                {
                    if (item.Type == "NULL")
                        continue;

                    string hardLinkTargetFile = FileSystemLinksManager.IsFileLinked(sel.PackId, item.FilePath);

                    string title =
                        localizer.GetLocalizedString($"/SettingTiles/{item.Type}") +
                        $" {item.Name}" + (string.IsNullOrEmpty(hardLinkTargetFile) ? "" : $" ({Path.GetFileName(hardLinkTargetFile)})");

                    SettingsTileItem settingsTileItem = new()
                    {
                        Title = title,
                        ShowTopRectangle = _flag,
                    };
                    
                    settingsTileItem.Contents.Add(new SettingTileContentDefinition
                    {
                        ContentType = item.Type == "AutoSiteList" ? SettingTileContentType.OnlyViewButton : SettingTileContentType.EditViewButtons,
                        EditFilePath = item.FilePath,
                        PackId = sel.PackId,
                        ViewParams = item.ApplyParams,
                        PrettyViewParams = item.PrettyApplyParams,
                        IsFileHardLinked = !string.IsNullOrEmpty(hardLinkTargetFile),
                        HardLinkTargetFile = hardLinkTargetFile,
                        IsIPSet = item.Type == "IpList"
                    });

                    sitelistTile.Items.Add(settingsTileItem);

                    _flag = true;
                }

                tiles.Add(sitelistTile);
            }
            List<SiteListItem> excludeList = componentHelper.GetConfigHelper().GetExcludedSiteListItems(sel.FileName, sel.PackId, ignoreNull: true);
            if (excludeList.Count > 0)
            {
                SettingsTile sitelistTile = new()
                {
                    IconGlyph = "\uE7C3",
                    Title = localizer.GetLocalizedString("/SettingTiles/UsedExcludedSiteLists"),
                    Description = localizer.GetLocalizedString("/SettingTiles/UsedExcludedSiteListsTip")
                };

                _flag = false;
                foreach (SiteListItem item in excludeList)
                {
                    if (item.Type == "NULL")
                        continue;

                    string hardLinkTargetFile = FileSystemLinksManager.IsFileLinked(sel.PackId, item.FilePath);

                    string title =
                        localizer.GetLocalizedString($"/SettingTiles/{item.Type}") +
                        $" {item.Name}" + (string.IsNullOrEmpty(hardLinkTargetFile) ? "" : $" ({Path.GetFileName(hardLinkTargetFile)})");

                    SettingsTileItem settingsTileItem = new()
                    {
                        Title = title,
                        ShowTopRectangle = _flag,
                    };
                    
                    settingsTileItem.Contents.Add(new SettingTileContentDefinition
                    {
                        ContentType = item.Type == "AutoSiteList" ? SettingTileContentType.OnlyViewButton : SettingTileContentType.EditViewButtons,
                        PackId = sel.PackId,
                        EditFilePath = item.FilePath,
                        ViewParams = item.ApplyParams,
                        PrettyViewParams = item.PrettyApplyParams,
                        IsFileHardLinked = !string.IsNullOrEmpty(hardLinkTargetFile),
                        HardLinkTargetFile = hardLinkTargetFile,
                        IsIPSet = item.Type == "IpList"
                    });

                    sitelistTile.Items.Add(settingsTileItem);

                    _flag = true;
                }

                tiles.Add(sitelistTile);
            }

            if (commaVariables.Count > 0)
            {
                SettingsTile commaVariablesWidget = new()
                {
                    IconGlyph = "\uEC7A",
                    Title = localizer.GetLocalizedString("/SettingTiles/AdvancedSettings"),
                    Description = localizer.GetLocalizedString("/SettingTiles/ConfigVariablesTip"),
                };

                _flag = false;
                foreach (CommaVariableItem variable in commaVariables)
                {
                    SettingsTileItem variableButton = new()
                    {
                        Title = variable.name,
                        ShowTopRectangle = _flag,
                    };
                    variableButton.Contents.Add(new SettingTileContentDefinition
                    {
                        ContentType = SettingTileContentType.FullButton,
                        Text = variable.value,
                        VariableName = variable.name,
                        PackId = sel.PackId,
                        FileName = sel.FileName,
                        ClickId = "EDITCOMMAVAR"
                    });
                    commaVariablesWidget.Items.Add(variableButton);
                    _flag = true;
                }

                tiles.Add(commaVariablesWidget);
            }

            SettingsTile helpTile = new()
            {
                IconGlyph = "\uE754",
                Title = localizer.GetLocalizedString("/Flashlight/Title"),
                Description = localizer.GetLocalizedString("/Flashlight/DefaultTip")
            };

            SettingsTileItem helpTileItem = new()
            {
                Title = localizer.GetLocalizedString("/Flashlight/OpenOfflineHelp"),
                ShowTopRectangle = false,
            };
            helpTileItem.Contents.Add(new SettingTileContentDefinition
            {
                ContentType = SettingTileContentType.FullButton,
                ClickId = "HELPOFFLINE"
            });

            helpTile.Items.Add(helpTileItem);

            SettingsTileItem whatConfigChooseHelpTileItem = new()
            {
                Title = localizer.GetLocalizedString("/Flashlight/WhatConfigChooseHelp"),
                ShowTopRectangle = true,
            };
            whatConfigChooseHelpTileItem.Contents.Add(new SettingTileContentDefinition
            {
                ContentType = SettingTileContentType.FullButton,
                ClickId = "HELPOFFLINECONFIGCHOOISE"
            });

            helpTile.Items.Add(whatConfigChooseHelpTileItem);

            

            // TODO: add dynamic help

            tiles.Add(helpTile);
            return tiles;
        }

        private async void HandleSettingTileElementClick(ActionIds actionId, List<string> arguments, SettingTileContentDefinition contentDefinition)
        {
            switch (actionId)
            {
                case ActionIds.ViewButtonClicked:
                    Controls.Dialogs.ViewApplyArgsContentDialog dialog = new()
                    {
                        DialogTitle = arguments[0],
                        Args = contentDefinition.PrettyViewParams,
                        XamlRoot = this.XamlRoot,
                    };
                    _ = dialog.ShowAsync();
                    break;
                case ActionIds.OpenFolderClicked:
                    ShellHelper.LookupFileInDirectory(contentDefinition.EditFilePath);
                    break;
                case ActionIds.ChangeSiteListClicked:
                    if (contentDefinition.IsFileHardLinked)
                    {
                        RevertFileLink(arguments[0], contentDefinition.PackId, contentDefinition.EditFilePath, contentDefinition.HardLinkTargetFile);
                    }
                    else
                    {
                        ShowChangeListDialog(arguments[0], contentDefinition.PackId, contentDefinition.EditFilePath, contentDefinition.IsIPSet);
                    }
                    break;
                case ActionIds.EditButtonClicked:
                    if (!SettingsManager.Instance.GetValue<bool>("FILEOPENACTIONS", "isDialogShown") || !SettingsManager.Instance.GetValueOrDefault<bool>("FILEOPENACTIONS", "doNotRemindAgain", defaultValue: true))
                    {
                        ShowEditAskDialog(contentDefinition.EditFilePath);
                    }
                    else
                    {
                        ShellHelper.OpenFile(contentDefinition.EditFilePath);
                    }
                    break;
                case ActionIds.SwitchToggled:
                    ComponentHelper componentHelper = ComponentItemsLoaderHelper.Instance.GetComponentHelperFromId(ComponentId);
                    bool.TryParse(arguments[0], out bool result);
                    componentHelper.GetConfigHelper().ChangeVariableValue(contentDefinition.FileName, contentDefinition.PackId, contentDefinition.VariableName, result);

                    ShowAnim = false;
                    var item = ConfigChooseCombobox.SelectedItem as ConfigSelectorItem;
                    RefreshSettingsTiles(item);
                    if (await ComponentTasksManager.Instance.IsTaskRunned(ComponentId)) _ = ComponentTasksManager.Instance.RestartTask(ComponentId);
                    break;
                case ActionIds.FullButtonElementClicked:
                    ButtonClick(contentDefinition);
                    break;

            }
        }

        private async void ShowEditCommaVariableDialog(SettingTileContentDefinition contentDefinition)
        {
            ComponentHelper componentHelper = ComponentItemsLoaderHelper.Instance.GetComponentHelperFromId(ComponentId);
            CommaVariableItem variable = componentHelper.GetConfigHelper()
                .GetCommaVariables(contentDefinition.FileName, contentDefinition.PackId)
                .FirstOrDefault(item => string.Equals(
                    item.name,
                    contentDefinition.VariableName,
                    StringComparison.OrdinalIgnoreCase));
            if (variable == null)
                return;

            var availableValues = new AvailableVarValues
            {
                Comment = variable.comment ?? string.Empty,
                VarName = variable.name,
                CurrentValueIndex = variable.values.FindIndex(value =>
                    string.Equals(value, variable.value, StringComparison.Ordinal)),
                Values = variable.values,
            };
            var dialog = new EditConfigVarValueDialog(variable.name, variable.value, availableValues)
            {
                XamlRoot = XamlRoot,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary ||
                string.Equals(dialog.VarValue, variable.value, StringComparison.Ordinal))
            {
                return;
            }

            componentHelper.GetConfigHelper().ChangeCommaVariableValue(
                contentDefinition.FileName,
                contentDefinition.PackId,
                contentDefinition.VariableName,
                dialog.VarValue);

            ShowAnim = false;
            var selectedConfig = ConfigChooseCombobox.SelectedItem as ConfigSelectorItem;
            RefreshSettingsTiles(selectedConfig);
            if (await ComponentTasksManager.Instance.IsTaskRunned(ComponentId))
                _ = ComponentTasksManager.Instance.RestartTask(ComponentId);
        }

        private async void RevertFileLink(string file, string packId, string fileName, string linkName)
        {
            var result = await FileSystemLinksManager.RemoveLinkForItemId(packId, linkName, fileName);

            Debug.WriteLine(result.Success);

            if (!result.Success)
            {
                ErrorContentDialog dialog = new();
                await dialog.ShowErrorDialogAsync(
                    string.Format(localizer.GetLocalizedString("ReplaceSiteListException"), 
                    Path.GetFileName(linkName),
                    Path.GetFileName(fileName),
                    result.Error.ErrorCode),
                    result.Error.FriendlyDescription, 
                    this.XamlRoot
                    );
            }
            else
            {

                ShowAnim = false;
                var item = ConfigChooseCombobox.SelectedItem as ConfigSelectorItem;
                RefreshSettingsTiles(item);
            }
        }

        private async void ShowChangeListDialog(string file, string packId, string fileName, bool isIPSet)
        {
            ChangeSiteListContentDialog changeListContentDialog = new()
            {
                XamlRoot = this.XamlRoot,
                ListTitle = file,
                PackId = packId,
                FileName = fileName,
                IsIpSet = isIPSet,
            };
            await changeListContentDialog.ShowAsync();

            if (changeListContentDialog.IsDialogFinishedSuccessfully)
            {
                OperationResultModel<EmptyResult> result;
                if (changeListContentDialog.SelectionType == FileSelectionType.FromTheStore)
                {
                    result = await FileSystemLinksManager.CreateHardLinkForItemId(packId, changeListContentDialog.NewFileName, fileName);
                }
                else
                {
                    result = await FileSystemLinksManager.CreateSymbolicLinkForItemId(packId, changeListContentDialog.NewFileName, fileName);
                }

                if (!result.Success)
                {
                    ErrorContentDialog dialog = new();
                    await dialog.ShowErrorDialogAsync(
                        string.Format(localizer.GetLocalizedString("ReplaceSiteListException"), Path.GetFileName(fileName), Path.GetFileName(changeListContentDialog.NewFileName), result.Error.ErrorCode), 
                        result.Error.FriendlyDescription, 
                        this.XamlRoot
                        );
                }
                else
                {
                    ShowAnim = false;
                    var item = ConfigChooseCombobox.SelectedItem as ConfigSelectorItem;
                    RefreshSettingsTiles(item);
                }

                
            }
        }
        private async void ShowEditAskDialog(string file)
        {
            EditSitelistAskApplicationContentDialog editSitelistAskApplicationContentDialog = new()
            {
                XamlRoot = this.XamlRoot,
                FilePath = file
            };
            await editSitelistAskApplicationContentDialog.ShowAsync();
            if (editSitelistAskApplicationContentDialog.IsSuccess)
                SettingsManager.Instance.SetValue("FILEOPENACTIONS", "isDialogShown", true);
        }

        private async void ButtonClick(SettingTileContentDefinition contentDefinition)
        {
            switch (contentDefinition.ClickId)
            {
                case "CFGCREATE":
                    await ConfigMakerWindow.CreateForComponentAsync(ComponentId);
                    break;
                case "CFGEDIT":
                    ComponentHelper componentHelper = ComponentItemsLoaderHelper.Instance.GetComponentHelperFromId(ComponentId);
                    var item = (ConfigSelectorItem)ConfigChooseCombobox.SelectedItem;

                    if (componentHelper != null && item != null)
                        ConfigMakerWindow.EditConfig(componentHelper.GetConfigHelper().GetConfigItems().FirstOrDefault(x => x.packId == item.PackId && x.file_name == item.FileName));
                    break;
                case "CFGGOODCHECK":
                    CreateConfigUtilWindow gwindow = await ((App)Application.Current).SafeCreateNewWindow<CreateConfigUtilWindow>();
                    gwindow.NavigateToPage<CreateViaGoodCheck>(new NameValueCollection() { { "componentId", ComponentId } });
                    break;
                case "HELPOFFLINE":
                    Commands.CommandsHandler.HandleCommand("cdpiui://Help/");
                    break;
                case "HELPOFFLINECONFIGCHOOISE":
                    Commands.CommandsHandler.HandleCommand(
                        "cdpiui://Help/Autoselection/BestConfigSelection/");
                    break;
                case "EDITCOMMAVAR":
                    ShowEditCommaVariableDialog(contentDefinition);
                    break;
            }
        }

        private ComponentPresetListSubscription presetListSubscription;

        private void PresetPage_Loaded(object sender, RoutedEventArgs e)
        {
            presetListSubscription?.Dispose();
            presetListSubscription = new(ComponentId, ConfigChooseCombobox, ToggleVisibility, ShowSelectedPreset);
        }

        private void PresetPage_Unloaded(object sender, RoutedEventArgs e)
        {
            presetListSubscription?.Dispose();
            presetListSubscription = null;
            ++settingsVersion;
        }

        private void ShowSelectedPreset(ConfigSelectorItem selected)
        {
            ShowAnim = true;
            AppFilterHelpfulLink.IsVisible = ComponentId == Zapret2AppFilter.ComponentId &&
                Zapret2AppFilter.IsSupported(DatabaseHelper.Instance.GetItemById(ComponentId));
            AppFilterWithoutPreset.Visibility = AppFilterHelpfulLink.IsVisible && selected == null
                ? Visibility.Visible : Visibility.Collapsed;
            RefreshSettingsTiles(selected);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            PresetPage_Unloaded(this, null);
        }

        private void StaggeredRepeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
        {
            if (!(args.Element is UIElement element))
                return;

            var visual = ElementCompositionPreview.GetElementVisual(element);
            var compositor = visual.Compositor;

            ElementCompositionPreview.SetIsTranslationEnabled(element, true);

            if (ShowAnim)
                visual.Properties.InsertVector3("Translation", new Vector3(0, 50, 0));

            visual.Opacity = 0f;

            element.DispatcherQueue.TryEnqueue(
                DispatcherQueuePriority.Normal,
                () =>
                {
                    var translationAnim = compositor.CreateVector3KeyFrameAnimation();
                    translationAnim.Target = "Translation";
                    translationAnim.InsertKeyFrame(0f, new Vector3(0, 50, 0));
                    translationAnim.InsertKeyFrame(1f, Vector3.Zero);
                    translationAnim.Duration = TimeSpan.FromMilliseconds(300);

                    if (ShowAnim)
                        visual.StartAnimation("Translation", translationAnim);


                    var fadeAnim = compositor.CreateScalarKeyFrameAnimation();
                    fadeAnim.Target = "Opacity";
                    if (ShowAnim)
                        fadeAnim.InsertKeyFrame(0f, 0f);
                    else
                        fadeAnim.InsertKeyFrame(0.5f, 0.5f);
                    fadeAnim.InsertKeyFrame(1f, 1f);
                    fadeAnim.Duration = TimeSpan.FromMilliseconds(ShowAnim ? 300 : 150);

                    visual.StartAnimation("Opacity", fadeAnim);


                });
        }

        private void ToggleVisibility(bool visible)
        {
            ToggleLoading(false);
            if (!visible)
            {
                MainPanel.Visibility = Visibility.Collapsed;
                EmptyPageGrid.Visibility = Visibility.Visible;
            }
            else
            {
                MainPanel.Visibility = Visibility.Visible;
                EmptyPageGrid.Visibility = Visibility.Collapsed;
            }
        }

        private void ToggleLoading(bool isLoading)
        {
            LoadingGrid.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ComponentHelpfulLinksUserControl_ConfigEditRequested(object sender, RoutedEventArgs e)
        {
            ComponentHelper componentHelper = ComponentItemsLoaderHelper.Instance.GetComponentHelperFromId(ComponentId);
            ConfigurationService service = componentHelper.GetConfigHelper();
            if (ConfigChooseCombobox.SelectedItem is ConfigSelectorItem item)
                ConfigMakerWindow.EditConfig(service.GetConfigItem(item.FileName, item.PackId));
        }
    }
}
