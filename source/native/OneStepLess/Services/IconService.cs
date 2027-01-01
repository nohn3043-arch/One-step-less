using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OneStepLess.Models;

namespace OneStepLess.Services;

public sealed class IconService
{
    private const uint ShgfiIcon = 0x000000100;
    private const uint ShgfiLargeIcon = 0x000000000;

    private readonly ConfigStore _store;
    private readonly Dictionary<string, ImageSource?> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _assetsDir;

    public IconService(ConfigStore store)
    {
        _store = store;
        _assetsDir = Path.Combine(AppContext.BaseDirectory, "Assets");
    }

    public Dictionary<string, ImageSource?> GetIcons(IEnumerable<AppEntry> apps)
    {
        var result = new Dictionary<string, ImageSource?>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in apps)
            result[app.Id] = GetIcon(app);
        return result;
    }

    public ImageSource? GetIcon(AppEntry app)
    {
        if (_cache.TryGetValue(app.Id, out var cached)) return cached;

        var custom = FindCustom(app.Id);
        if (custom != null)
        {
            var img = LoadImage(custom);
            if (img != null)
            {
                _cache[app.Id] = img;
                return img;
            }
        }

        var local = FindLocal(app.Id);
        if (local != null)
        {
            var img = LoadImage(local);
            if (img != null)
            {
                _cache[app.Id] = img;
                return img;
            }
        }

        if (app.IsExe && !string.IsNullOrWhiteSpace(app.ExePath) && File.Exists(app.ExePath))
        {
            var img = ExtractExeIcon(app.ExePath);
            if (img != null)
            {
                _cache[app.Id] = img;
                return img;
            }
        }

        _cache[app.Id] = null;
        return null;
    }

    public ImageSource? SetCustomIcon(string id, string filePath)
    {
        try
        {
            var decoder = BitmapDecoder.Create(
                new Uri(filePath),
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.OrderByDescending(f => f.PixelWidth * f.PixelHeight).FirstOrDefault();
            if (frame == null) return null;

            BitmapSource source = frame;
            if (frame.PixelWidth > 256 || frame.PixelHeight > 256)
            {
                var scale = 256.0 / Math.Max(frame.PixelWidth, frame.PixelHeight);
                var transformed = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
                transformed.Freeze();
                source = transformed;
            }

            var target = Path.Combine(_store.IconsDir, id + ".png");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            using (var stream = File.Create(target))
                encoder.Save(stream);

            foreach (var ext in new[] { ".ico" })
            {
                var old = Path.Combine(_store.IconsDir, id + ext);
                if (File.Exists(old)) File.Delete(old);
            }

            _cache.Remove(id);
            var image = LoadImage(target);
            _cache[id] = image;
            return image;
        }
        catch
        {
            return null;
        }
    }

    public void ClearCustomIcon(string id)
    {
        foreach (var ext in new[] { ".png", ".ico" })
        {
            var path = Path.Combine(_store.IconsDir, id + ext);
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch { }
        }
        _cache.Remove(id);
    }

    public void ClearCache(string id) => _cache.Remove(id);

    public ImageSource? LoadLogo()
        => LoadImage(Path.Combine(_assetsDir, "logo-256.png"));

    private string? FindCustom(string id)
    {
        foreach (var ext in new[] { ".png", ".ico" })
        {
            var path = Path.Combine(_store.IconsDir, id + ext);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    private string? FindLocal(string id)
    {
        foreach (var ext in new[] { ".png", ".ico" })
        {
            var path = Path.Combine(_assetsDir, "Icons", id + ext);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    private static ImageSource? LoadImage(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(
                stream,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.OrderByDescending(f => f.PixelWidth * f.PixelHeight).FirstOrDefault();
            if (frame == null) return null;
            frame.Freeze();
            return frame;
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? ExtractExeIcon(string path)
    {
        var info = new ShFileInfo();
        var result = SHGetFileInfo(
            path, 0, ref info, (uint)Marshal.SizeOf<ShFileInfo>(),
            ShgfiIcon | ShgfiLargeIcon);
        if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;

        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(
                info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
        finally
        {
            DestroyIcon(info.hIcon);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileInfo
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string pszPath, uint dwFileAttributes, ref ShFileInfo psfi, uint cbFileInfo, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
