using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NexusDock;

public static class IconService
{
    public static BitmapSource? GetIcon(DockItem item)
    {
        // 1) Explicit icon chosen by the user/config.
        var explicitIcon = LoadImageOrIcon(item.IconPath);
        if (explicitIcon is not null)
            return TrimTransparentMargins(explicitIcon);

        // 2) Windows shortcut: prefer its custom IconLocation, then its real target.
        if (Path.GetExtension(item.Target).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            var shortcutInfo = ResolveShortcut(item.Target);

            var custom = LoadImageOrIcon(shortcutInfo.IconPath, shortcutInfo.IconIndex);
            if (custom is not null)
                return TrimTransparentMargins(custom);

            var targetIcon = LoadJumboShellIcon(shortcutInfo.TargetPath);
            if (targetIcon is not null)
                return TrimTransparentMargins(targetIcon);
        }

        // 3) Internet/Steam URL shortcut: read IconFile from the .url itself.
        if (Path.GetExtension(item.Target).Equals(".url", StringComparison.OrdinalIgnoreCase))
        {
            var urlIcon = ResolveUrlIcon(item.Target);
            var custom = LoadImageOrIcon(urlIcon.IconPath, urlIcon.IconIndex);
            if (custom is not null)
                return TrimTransparentMargins(custom);
        }

        // 4) EXE or any regular file: ask Windows for its 256x256 Jumbo icon.
        var jumbo = LoadJumboShellIcon(item.Target);
        if (jumbo is not null)
            return TrimTransparentMargins(jumbo);

        // 5) Last-resort fallback.
        return TrimTransparentMargins(LoadAssociatedFallback(item.Target));
    }

    private static BitmapSource? TrimTransparentMargins(BitmapSource? source)
    {
        if (source is null)
            return null;

        try
        {
            BitmapSource bgra = source;

            if (source.Format != PixelFormats.Bgra32)
            {
                var converted = new FormatConvertedBitmap(
                    source,
                    PixelFormats.Bgra32,
                    null,
                    0);

                converted.Freeze();
                bgra = converted;
            }

            int width = bgra.PixelWidth;
            int height = bgra.PixelHeight;

            if (width <= 1 || height <= 1)
                return source;

            int stride = width * 4;
            byte[] pixels = new byte[stride * height];
            bgra.CopyPixels(pixels, stride, 0);

            int minX = width;
            int minY = height;
            int maxX = -1;
            int maxY = -1;

            // Ignore barely-visible antialiasing pixels.
            const byte alphaThreshold = 12;

            for (int y = 0; y < height; y++)
            {
                int row = y * stride;

                for (int x = 0; x < width; x++)
                {
                    byte a = pixels[row + x * 4 + 3];

                    if (a <= alphaThreshold)
                        continue;

                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }

            if (maxX < minX || maxY < minY)
                return source;

            int contentWidth = maxX - minX + 1;
            int contentHeight = maxY - minY + 1;

            // If the image already uses most of its canvas, cropping is unnecessary.
            double usedArea =
                (contentWidth * (double)contentHeight) /
                (width * (double)height);

            if (usedArea >= 0.72)
                return source;

            // Small padding prevents icons from visually touching the tile edges.
            int padX = Math.Max(1, contentWidth / 24);
            int padY = Math.Max(1, contentHeight / 24);

            minX = Math.Max(0, minX - padX);
            minY = Math.Max(0, minY - padY);
            maxX = Math.Min(width - 1, maxX + padX);
            maxY = Math.Min(height - 1, maxY + padY);

            var crop = new CroppedBitmap(
                bgra,
                new System.Windows.Int32Rect(
                    minX,
                    minY,
                    maxX - minX + 1,
                    maxY - minY + 1));

            crop.Freeze();
            return crop;
        }
        catch
        {
            return source;
        }
    }

    public static string? ResolveShortcutTarget(string target)
    {
        if (string.IsNullOrWhiteSpace(target))
            return null;

        if (Path.GetExtension(target).Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(target))
            return target;

        if (!Path.GetExtension(target).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
            return null;

        return ResolveShortcut(target).TargetPath;
    }

    private static (string? TargetPath, string? IconPath, int IconIndex) ResolveShortcut(string lnk)
    {
        try
        {
            if (!File.Exists(lnk))
                return (null, null, 0);

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
                return (null, null, 0);

            dynamic? shell = Activator.CreateInstance(shellType);
            dynamic? shortcut = shell?.CreateShortcut(lnk);

            string? target = shortcut?.TargetPath;
            string? iconLocation = shortcut?.IconLocation;

            var (iconPath, iconIndex) = ParseIconLocation(iconLocation);

            if (!string.IsNullOrWhiteSpace(target))
                target = Environment.ExpandEnvironmentVariables(target);

            if (!string.IsNullOrWhiteSpace(iconPath))
                iconPath = Environment.ExpandEnvironmentVariables(iconPath);

            return (target, iconPath, iconIndex);
        }
        catch
        {
            return (null, null, 0);
        }
    }

    private static (string? IconPath, int IconIndex) ResolveUrlIcon(string urlFile)
    {
        try
        {
            if (!File.Exists(urlFile))
                return (null, 0);

            string? iconFile = null;
            int iconIndex = 0;

            foreach (var raw in File.ReadLines(urlFile))
            {
                var line = raw.Trim();

                if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
                    iconFile = line["IconFile=".Length..].Trim().Trim('"');

                if (line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase))
                    int.TryParse(line["IconIndex=".Length..].Trim(), out iconIndex);
            }

            if (!string.IsNullOrWhiteSpace(iconFile))
                iconFile = Environment.ExpandEnvironmentVariables(iconFile);

            return (iconFile, iconIndex);
        }
        catch
        {
            return (null, 0);
        }
    }

    private static (string? Path, int Index) ParseIconLocation(string? iconLocation)
    {
        if (string.IsNullOrWhiteSpace(iconLocation))
            return (null, 0);

        var value = iconLocation.Trim();

        int comma = value.LastIndexOf(',');
        if (comma <= 0)
            return (value.Trim('"'), 0);

        var path = value[..comma].Trim().Trim('"');
        int.TryParse(value[(comma + 1)..].Trim(), out int index);

        return (path, index);
    }

    private static BitmapSource? LoadImageOrIcon(string? path, int iconIndex = 0)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        try
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();

            if (ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".webp")
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }

            if (ext == ".ico")
                return LoadLargestIcoFrame(path);

            // EXE/DLL/custom resource. If the shortcut specified an icon index,
            // extract that exact resource at high resolution, just like Explorer.
            var indexed = LoadIndexedResourceIcon(path, iconIndex);
            if (indexed is not null)
                return indexed;

            return LoadJumboShellIcon(path);
        }
        catch
        {
            return null;
        }
    }

    private static BitmapSource? LoadIndexedResourceIcon(string path, int iconIndex)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        IntPtr[] handles = new IntPtr[1];
        uint[] ids = new uint[1];

        try
        {
            // PrivateExtractIcons can request the exact icon resource at 256x256.
            uint extracted = NativeMethods.PrivateExtractIcons(
                path,
                iconIndex,
                256,
                256,
                handles,
                ids,
                1,
                0);

            if (extracted == 0 || handles[0] == IntPtr.Zero)
                return null;

            var source = Imaging.CreateBitmapSourceFromHIcon(
                handles[0],
                System.Windows.Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());

            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (handles[0] != IntPtr.Zero)
                NativeMethods.DestroyIcon(handles[0]);
        }
    }

    private static BitmapSource? LoadLargestIcoFrame(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var decoder = new IconBitmapDecoder(
                stream,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);

            var best = decoder.Frames
                .OrderByDescending(f => f.PixelWidth * f.PixelHeight)
                .FirstOrDefault();

            if (best is null)
                return null;

            best.Freeze();
            return best;
        }
        catch
        {
            return null;
        }
    }

    private static BitmapSource? LoadJumboShellIcon(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        IntPtr hIcon = IntPtr.Zero;

        try
        {
            var info = new NativeMethods.SHFILEINFO();

            IntPtr result = NativeMethods.SHGetFileInfo(
                path,
                0,
                out info,
                (uint)Marshal.SizeOf<NativeMethods.SHFILEINFO>(),
                NativeMethods.SHGFI_SYSICONINDEX);

            if (result == IntPtr.Zero)
                return null;

            Guid iid = typeof(NativeMethods.IImageList).GUID;

            int hr = NativeMethods.SHGetImageList(
                NativeMethods.SHIL_JUMBO,
                ref iid,
                out var imageList);

            if (hr != 0 || imageList is null)
                return null;

            hr = imageList.GetIcon(
                info.iIcon,
                NativeMethods.ILD_TRANSPARENT,
                out hIcon);

            if (hr != 0 || hIcon == IntPtr.Zero)
                return null;

            var source = Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                System.Windows.Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());

            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (hIcon != IntPtr.Zero)
                NativeMethods.DestroyIcon(hIcon);
        }
    }

    private static BitmapSource? LoadAssociatedFallback(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        try
        {
            using var icon = Icon.ExtractAssociatedIcon(path);
            if (icon is null)
                return null;

            var source = Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle,
                System.Windows.Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(64, 64));

            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
    }
}
