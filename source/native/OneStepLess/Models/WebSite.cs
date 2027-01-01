using System.Text.Json.Serialization;

namespace OneStepLess.Models;

/// <summary>Web-AI 模块的一条网页记录。与桌面应用的 AppEntry 分开存放，互不影响。</summary>
public sealed class WebSite
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("url")]
    public string Url { get; set; } = "";

    [JsonPropertyName("note")]
    public string? Note { get; set; }

    /// <summary>自定义图标在 web-icons 目录下的文件名；为空时回退到内置图标或首字母块。</summary>
    [JsonPropertyName("icon")]
    public string? Icon { get; set; }

    /// <summary>可选的站点专用签到脚本；为空时使用通用脚本。</summary>
    [JsonPropertyName("signinScript")]
    public string? SigninScript { get; set; }

    /// <summary>该站是否参与「网页签到」清单。很多 AI 站没有签到福利，可关掉。</summary>
    [JsonPropertyName("signinEnabled")]
    public bool SigninEnabled { get; set; } = true;

    /// <summary>自定义签到按钮文字（逗号 / 空格分隔，如「每日登录,领积分」）；为空用默认「签到,领取,打卡」。</summary>
    [JsonPropertyName("signinKeywords")]
    public string? SigninKeywords { get; set; }

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>卡片上展示的域名，去掉 www. 前缀。</summary>
    [JsonIgnore]
    public string Host
    {
        get
        {
            try
            {
                var host = new Uri(Url).Host;
                return host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;
            }
            catch
            {
                return Url;
            }
        }
    }

    public WebSite Clone() => new()
    {
        Id = Id,
        Name = Name,
        Url = Url,
        Note = Note,
        Icon = Icon,
        SigninScript = SigninScript,
        SigninEnabled = SigninEnabled,
        SigninKeywords = SigninKeywords,
        Enabled = Enabled,
    };
}

public sealed class WebSitesFile
{
    [JsonPropertyName("sites")]
    public List<WebSite> Sites { get; set; } = new();
}
