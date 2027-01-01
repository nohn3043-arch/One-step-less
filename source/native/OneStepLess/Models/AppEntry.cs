using System.Text.Json.Serialization;

namespace OneStepLess.Models;

public sealed class AppEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>显示名称：卡片上展示的纯工具名（可省略厂商名），为空时回退到 Name。</summary>
    [JsonPropertyName("displayName")]
    public string? DisplayName { get; set; }

    [JsonPropertyName("type")]
    public string Type { get; set; } = "exe";

    [JsonPropertyName("path")]
    public string? ExePath { get; set; }

    [JsonPropertyName("args")]
    public string? Args { get; set; }

    [JsonPropertyName("aumid")]
    public string? Aumid { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("procNames")]
    public List<string> ProcNames { get; set; } = new();

    [JsonPropertyName("note")]
    public string? Note { get; set; }

    [JsonIgnore]
    public bool IsExe => string.Equals(Type, "exe", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool IsUwp => string.Equals(Type, "uwp", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool IsWeb => string.Equals(Type, "web", StringComparison.OrdinalIgnoreCase);

    public AppEntry Clone() => new()
    {
        Id = Id,
        Name = Name,
        DisplayName = DisplayName,
        Type = Type,
        ExePath = ExePath,
        Args = Args,
        Aumid = Aumid,
        Url = Url,
        ProcNames = new List<string>(ProcNames),
        Note = Note,
    };

    public override string ToString() => string.IsNullOrWhiteSpace(Name) ? (Id ?? "") : Name;
}

public sealed class AppsFile
{
    [JsonPropertyName("apps")]
    public List<AppEntry> Apps { get; set; } = new();
}
