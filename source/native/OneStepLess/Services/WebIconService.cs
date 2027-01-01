using System.Net.Http;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OneStepLess.Models;

namespace OneStepLess.Services;

/// <summary>Web-AI 卡片图标：自定义图片优先，其次内置 Assets\Icons，最后交给首字母块。</summary>
public sealed class WebIconService
{
    private readonly string _dir;
    private readonly string _assetsDir;
    private readonly Dictionary<string, ImageSource?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public WebIconService(string dir)
    {
        _dir = dir;
        _assetsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Icons");
        Directory.CreateDirectory(_dir);
    }

    public ImageSource? Get(WebSite site)
    {
        if (_cache.TryGetValue(site.Id, out var cached)) return cached;

        var image = LoadCustom(site) ?? LoadBuiltin(site);
        _cache[site.Id] = image;
        return image;
    }

    private ImageSource? LoadCustom(WebSite site)
    {
        if (string.IsNullOrWhiteSpace(site.Icon)) return null;
        var path = Path.Combine(_dir, site.Icon!);
        return File.Exists(path) ? LoadImage(path) : null;
    }

    private ImageSource? LoadBuiltin(WebSite site)
    {
        foreach (var ext in new[] { ".png", ".ico" })
        {
            var path = Path.Combine(_assetsDir, site.Id + ext);
            if (File.Exists(path))
            {
                var image = LoadImage(path);
                if (image != null) return image;
            }
        }
        return null;
    }

    /// <summary>把用户选择的图片存成 256px 的 png，返回清单里要记录的图标文件名。</summary>
    public string? Set(string id, string sourcePath)
    {
        try
        {
            var image = LoadImage(sourcePath);
            if (image == null) return null;

            var file = id + ".png";
            var target = Path.Combine(_dir, file);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var stream = File.Create(target))
                encoder.Save(stream);

            _cache.Remove(id);
            return file;
        }
        catch
        {
            return null;
        }
    }

    public void Clear(string id)
    {
        foreach (var ext in new[] { ".png", ".ico" })
        {
            try
            {
                var path = Path.Combine(_dir, id + ext);
                if (File.Exists(path)) File.Delete(path);
            }
            catch { }
        }
        _cache.Remove(id);
    }

    /// <summary>尝试从站点根目录抓取 favicon，成功时返回临时 png 路径，交给调用方决定是否落盘。</summary>
    public async Task<string?> FetchFaviconAsync(string siteUrl)
    {
        if (!Uri.TryCreate(siteUrl, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) OneStepLess/1.4");

        var candidates = new[]
        {
            $"{uri.Scheme}://{uri.Host}/favicon.ico",
            $"{uri.Scheme}://{uri.Host}/favicon.png",
            $"{uri.Scheme}://{uri.Host}/apple-touch-icon.png",
        };

        foreach (var candidate in candidates)
        {
            try
            {
                var bytes = await http.GetByteArrayAsync(candidate);
                if (bytes.Length == 0) continue;

                var image = Decode(bytes);
                if (image == null) continue;

                var temp = Path.Combine(Path.GetTempPath(), "osl-favicon-" + Guid.NewGuid().ToString("N") + ".png");
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using (var stream = File.Create(temp))
                    encoder.Save(stream);
                return temp;
            }
            catch
            {
                // 单个候选地址失败时继续尝试下一个
            }
        }
        return null;
    }

    private static BitmapSource? Decode(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.OrderByDescending(f => f.PixelWidth * f.PixelHeight).FirstOrDefault();
            return frame == null ? null : Resize(frame);
        }
        catch
        {
            return null;
        }
    }

    private static BitmapSource? LoadImage(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.OrderByDescending(f => f.PixelWidth * f.PixelHeight).FirstOrDefault();
            if (frame == null) return null;
            return Resize(frame);
        }
        catch
        {
            return null;
        }
    }

    private static BitmapSource Resize(BitmapSource frame)
    {
        if (frame.PixelWidth <= 256 && frame.PixelHeight <= 256)
        {
            frame.Freeze();
            return frame;
        }

        var scale = 256.0 / Math.Max(frame.PixelWidth, frame.PixelHeight);
        var resized = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
        resized.Freeze();
        return resized;
    }
}
