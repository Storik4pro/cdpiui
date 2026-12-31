using CDPIUI.AddOns.AppFilter;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.WindowsAPICodePack.Shell;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace CDPIUI.Helper.AddOns.AppFilter;

public sealed class InstalledAppItem(string name, string fullPath, string processName, byte[] iconData)
{
    public string Name { get; } = name;
    public string FullPath { get; } = fullPath;
    public string ProcessName { get; } = processName;
    public bool UseFallbackIcon => iconData == null && icon == null;

    // The list requests images on the UI thread only for rows it displays.
    private BitmapImage icon;
    public BitmapImage Icon
    {
        get
        {
            if (icon == null && iconData != null)
            {
                icon = new BitmapImage();
                _ = LoadIconAsync();
            }
            return icon;
        }
    }

    private async Task LoadIconAsync()
    {
        try
        {
            using var stream = new MemoryStream(iconData).AsRandomAccessStream();
            await icon.SetSourceAsync(stream);
        }
        catch (Exception exception)
        {
            Debug.WriteLine(exception);
        }
        finally
        {
            iconData = null;
        }
    }
}

internal static class InstalledAppsCatalog
{
    private static Task<IReadOnlyList<InstalledAppItem>> loadTask;

    // All pickers share the UI thread. Closing one does not cancel an in-flight scan.
    public static Task<IReadOnlyList<InstalledAppItem>> GetAsync()
    {
        if (loadTask == null || loadTask.IsFaulted || loadTask.IsCanceled)
            loadTask = Task.Run(ReadApps);
        return loadTask;
    }

    private static IReadOnlyList<InstalledAppItem> ReadApps()
    {
        var apps = new List<InstalledAppItem>();
        using var folder = (ShellContainer)ShellObject.FromParsingName("shell:AppsFolder");
        foreach (ShellObject item in folder)
        {
            using (item)
            {
                try
                {
                    var target = item.Properties.GetProperty("System.Link.TargetParsingPath")?.ValueAsObject as string;
                    var directory = item.Properties.GetProperty("System.AppUserModel.PackageInstallPath")?.ValueAsObject as string;
                    string path = InstalledAppPath.Resolve(target, directory, item.ParsingName);
                    string processName = Zapret2AppFilter.GetProcessName(path);
                    if (processName == null) continue;

                    apps.Add(new InstalledAppItem(item.Name, path, processName, ReadIcon(item)));
                }
                catch (Exception exception)
                {
                    // A broken shortcut or inaccessible package should not hide the other apps.
                    Debug.WriteLine(exception);
                }
            }
        }
        return apps.OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private static byte[] ReadIcon(ShellObject item)
    {
        try
        {
            item.Thumbnail.FormatOption = ShellThumbnailFormatOption.IconOnly;
            using var bitmap = item.Thumbnail.MediumBitmap;
            using var stream = new MemoryStream();
            // Code Pack labels the Shell's premultiplied BGRA pixels as RGB.
            // Saving that bitmap directly turns transparent areas black.
            if (bitmap.PixelFormat == PixelFormat.Format32bppRgb)
            {
                var bounds = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
                var data = bitmap.LockBits(bounds, ImageLockMode.ReadOnly, bitmap.PixelFormat);
                try
                {
                    using var icon = new Bitmap(data.Width, data.Height, data.Stride,
                        PixelFormat.Format32bppPArgb, data.Scan0);
                    icon.Save(stream, ImageFormat.Png);
                }
                finally
                {
                    bitmap.UnlockBits(data);
                }
            }
            else
            {
                bitmap.Save(stream, ImageFormat.Png);
            }
            return stream.ToArray();
        }
        catch (Exception exception)
        {
            Debug.WriteLine(exception);
            return null;
        }
    }
}
