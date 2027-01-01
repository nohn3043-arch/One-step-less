using System.Text.Json.Serialization;

namespace OneStepLess.Models;

public sealed class SigninSite
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("appId")]
    public string? AppId { get; set; }

    /// <summary>设为 false 可在保留条目的同时把它从签到清单里隐藏。</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonIgnore]
    public bool Ready => !string.IsNullOrWhiteSpace(Url);

    public SigninSite()
    {
    }

    public SigninSite(string id, string name, string? url, string? appId)
    {
        Id = id;
        Name = name;
        Url = url;
        AppId = appId;
    }
}

public sealed class AppSettings
{
    [JsonPropertyName("left")]
    public double? Left { get; set; }

    [JsonPropertyName("top")]
    public double? Top { get; set; }

    [JsonPropertyName("width")]
    public double Width { get; set; } = 1280;

    [JsonPropertyName("height")]
    public double Height { get; set; } = 860;

    [JsonPropertyName("maximized")]
    public bool Maximized { get; set; }

    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "light";

    [JsonPropertyName("listView")]
    public bool ListView { get; set; }

    [JsonPropertyName("skipVersion")]
    public string? SkipVersion { get; set; }

    /// <summary>背景图："bg-main.png"/"bg.png"/"none"，或自定义图片的绝对路径；null 视为 bg-main.png。</summary>
    [JsonPropertyName("background")]
    public string? BackgroundImage { get; set; } = "bg-main.png";

    /// <summary>毛玻璃强度：背景图模糊半径 0-40，0 为关闭。</summary>
    [JsonPropertyName("backgroundBlur")]
    public double BackgroundBlur { get; set; }

    /// <summary>背景图不透明度 0.2-1.0。</summary>
    [JsonPropertyName("backgroundOpacity")]
    public double BackgroundOpacity { get; set; } = 0.55;

    /// <summary>主题色 hex（如 #7C4DFF），null/无效时用主题默认。</summary>
    [JsonPropertyName("accentColor")]
    public string? AccentColor { get; set; }

    /// <summary>图标底色 hex，null/无效时用主题默认。</summary>
    [JsonPropertyName("iconBgColor")]
    public string? IconBgColor { get; set; }

    /// <summary>卡片背景色 hex，null/无效时用主题默认；hover 色自动随之提亮。</summary>
    [JsonPropertyName("cardBgColor")]
    public string? CardBgColor { get; set; }

    /// <summary>背景适配方式：fill（填充裁剪）/ uniform（完整显示）/ stretch（拉伸变形）。</summary>
    [JsonPropertyName("backgroundFit")]
    public string BackgroundFit { get; set; } = "fill";

    /// <summary>当前模块：apps（AI 应用）/ web（Web-AI）。</summary>
    [JsonPropertyName("module")]
    public string Module { get; set; } = "apps";

    /// <summary>Web-AI 模块的列表视图状态，与 AI 应用模块互不影响。</summary>
    [JsonPropertyName("webListView")]
    public bool WebListView { get; set; }

    /// <summary>左侧侧边栏是否显示（收窄为图标条）。</summary>
    [JsonPropertyName("sidebarVisible")]
    public bool SidebarVisible { get; set; } = true;
}
