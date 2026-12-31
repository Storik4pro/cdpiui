using CDPIUI.Controls.ComponentSettings;
using CDPIUI.Core;
using CDPIUI.Core.Basic;
using CDPIUI.Core.ComponentServices;
using CDPIUI.Core.ComponentServices.Helpers;
using CDPIUI.Core.Store.Database;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace CDPIUI.Helper;

internal sealed class ComponentPresetListSubscription : IDisposable
{
    private readonly string componentId;
    private readonly DispatcherQueue dispatcher;
    private readonly ConfigSelector selector;
    private readonly Action<bool> showList;
    private readonly Action<ConfigSelectorItem> showSelection;
    private ConfigSelectorItem[] items = [];
    private ComponentHelper helper;
    private bool disposed;
    private bool applying;
    private int selectionPending;
    private int version;

    public ComponentPresetListSubscription(string componentId, ConfigSelector selector,
        Action<bool> showList, Action<ConfigSelectorItem> showSelection)
    {
        this.componentId = componentId;
        this.selector = selector;
        dispatcher = selector.DispatcherQueue;
        this.showList = showList;
        this.showSelection = showSelection;
        selector.SelectionChanged += SelectionChanged;
        SettingsManager.Instance.EnumPropertyChanged += SettingsChanged;
        ComponentItemsLoaderHelper.Instance.InitRequested += Rebind;
        Rebind();
    }

    private void SettingsChanged(IEnumerable<string> path)
    {
        if (!path.SequenceEqual(["CONFIGS", componentId]) ||
            Interlocked.Exchange(ref selectionPending, 1) != 0) return;

        if (!dispatcher.TryEnqueue(() =>
        {
            Interlocked.Exchange(ref selectionPending, 0);
            if (!disposed) ApplySelection();
        }))
            Interlocked.Exchange(ref selectionPending, 0);
    }

    private void ApplySelection(ConfigSelectorItem[] newItems = null)
    {
        var (fileName, packId) = SettingsManager.Instance.GetSelectedPreset(componentId);
        if (newItems != null) items = newItems;
        var match = items.FirstOrDefault(item => item.FileName == fileName && item.PackId == packId);
        if (newItems == null && ReferenceEquals(selector.SelectedItem, match)) return;

        applying = true;
        try
        {
            if (newItems != null) selector.ItemsSource = items;
            selector.SelectedItem = match;
        }
        finally { applying = false; }

        if (newItems != null) showList(items.Length > 0);
        showSelection(match);
    }

    private async void SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (applying || disposed || selector.SelectedItem is not ConfigSelectorItem selected) return;
        var settings = SettingsManager.Instance;
        var choice = (selected.FileName, selected.PackId);
        if (settings.GetSelectedPreset(componentId) == choice) return;

        settings.SetSelectedPreset(componentId, selected.FileName, selected.PackId);
        showSelection(selected);

        var source = helper;
        if (selected.IsLegacyConfig && source != null)
        {
            try { await Task.Run(() => source.PrepareSelectedConfig(selected.FileName, selected.PackId)); }
            catch (Exception ex)
            {
                Logger.Instance.CreateWarningLog(nameof(ComponentPresetListSubscription),
                    $"Cannot prepare selected config '{selected.PackId}/{selected.FileName}': {ex}");
            }
        }

        if (settings.GetSelectedPreset(componentId) == choice &&
            await ComponentTasksManager.Instance.IsTaskRunned(componentId))
            await ComponentTasksManager.Instance.RestartTask(componentId);
    }

    private void Rebind() => dispatcher.TryEnqueue(() =>
    {
        if (disposed) return;
        var current = ComponentItemsLoaderHelper.Instance.GetComponentHelperFromId(componentId);
        if (!ReferenceEquals(current, helper))
        {
            if (helper != null) helper.ConfigListUpdated -= Refresh;
            helper = current;
            if (helper != null) helper.ConfigListUpdated += Refresh;
        }
        Refresh();
    });

    private void Refresh() => dispatcher.TryEnqueue(async () =>
    {
        if (disposed) return;
        int request = ++version;
        var source = helper;
        try
        {
            var items = await Task.Run(() => LoadItems(source));
            if (!disposed && request == version && ReferenceEquals(source, helper)) ApplySelection(items);
        }
        catch (Exception exception)
        {
            Logger.Instance.CreateWarningLog(nameof(ComponentPresetListSubscription), exception.ToString());
        }
    });

    private static ConfigSelectorItem[] LoadItems(ComponentHelper source)
    {
        if (source == null) return [];
        var configs = source.GetConfigHelper().GetConfigItems();
        var packNames = DatabaseHelper.Instance.GetItemsByType("configlist")
            .ToDictionary(pack => pack.Id, pack => pack.ShortName);
        return configs.Where(item => !item.MarkAsRemoved)
            .Select(item => new ConfigSelectorItem
            {
                FileName = item.file_name,
                PackId = item.packId,
                DisplayName = item.name,
                PackDisplayName = packNames.GetValueOrDefault(item.packId) ?? item.packId,
                IsLegacyConfig = item.IsLegacy
            }).ToArray();
    }

    public void Dispose()
    {
        disposed = true;
        ++version;
        selector.SelectionChanged -= SelectionChanged;
        SettingsManager.Instance.EnumPropertyChanged -= SettingsChanged;
        ComponentItemsLoaderHelper.Instance.InitRequested -= Rebind;
        if (helper != null) helper.ConfigListUpdated -= Refresh;
        helper = null;
    }
}
