using System.Text;
using System.Text.Json;
using OneStepLess.Models;

namespace OneStepLess.Services;

/// <summary>Web-AI 的按天签到状态，与桌面应用的签到状态分开保存。</summary>
public sealed class WebSigninService
{
    private sealed class StateFile
    {
        public string Date { get; set; } = "";
        public List<string> Done { get; set; } = new();
    }

    private readonly string _path;

    public WebSigninService(string path) => _path = path;

    public HashSet<string> LoadToday()
    {
        try
        {
            if (!File.Exists(_path)) return new HashSet<string>();
            var json = File.ReadAllText(_path, Encoding.UTF8);
            var state = JsonSerializer.Deserialize<StateFile>(json);
            if (state == null || state.Date != DateTime.Now.ToString("yyyy-MM-dd"))
                return new HashSet<string>();
            return new HashSet<string>(state.Done ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new HashSet<string>();
        }
    }

    public void SetDone(string id, bool done)
    {
        try
        {
            var items = LoadToday();
            if (done) items.Add(id);
            else items.Remove(id);

            var state = new StateFile
            {
                Date = DateTime.Now.ToString("yyyy-MM-dd"),
                Done = items.ToList(),
            };
            var json = JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true });
            var temp = _path + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            File.Move(temp, _path, true);
        }
        catch
        {
            // 状态写不进去不影响本次签到结果
        }
    }

    /// <summary>通用签到脚本：找可见的「签到 / 领取 / 打卡」元素并点击。可由站点脚本覆盖。</summary>
    public static string DefaultScript => SigninService.BuildScript(null);
}
