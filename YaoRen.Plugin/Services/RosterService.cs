using System.Text.Json;
using YaoRen.Plugin.Models;

namespace YaoRen.Plugin.Services;

/// <summary>
/// 名单档案管理：名单内容保存在 插件配置目录/Rosters/{id}.json，
/// 名单索引保存在插件设置的 RosterNames 字典中。
/// </summary>
public class RosterService
{
    private static readonly string[] SampleNames = ["张三", "李四", "王五", "赵六", "钱七", "孙八"];

    private readonly Dictionary<Guid, Roster> _cache = new();
    private readonly Plugin _plugin;

    public event Action? ActiveRosterChanged;

    public RosterService(Plugin plugin)
    {
        _plugin = plugin;
    }

    private Settings Settings => _plugin.Settings;

    public string RosterFolder => Path.Combine(_plugin.PluginConfigFolder, "Rosters");

    public Roster? ActiveRoster => GetRoster(Settings.ActiveRosterId);

    public IReadOnlyDictionary<Guid, string> RosterIndex => Settings.RosterNames;

    public void Initialize()
    {
        Directory.CreateDirectory(RosterFolder);

        // 首次运行：创建示例名单
        if (Settings.RosterNames.Count == 0)
        {
            var sample = new Roster { Name = "示例名单（请导入自己的名单）" };
            sample.Students.AddRange(SampleNames.Select(n => new Student { Name = n }));
            SaveRoster(sample);
            Settings.RosterNames[sample.Id] = sample.Name;
            Settings.ActiveRosterId = sample.Id;
            Settings.DefaultRosterId = sample.Id;
            _plugin.SaveSettings();
        }

        // 校正索引：文件已被删除的名单从索引中移除
        foreach (var id in Settings.RosterNames.Keys.ToList())
        {
            if (!File.Exists(GetRosterPath(id)))
            {
                Settings.RosterNames.Remove(id);
            }
        }
        if (!Settings.RosterNames.ContainsKey(Settings.ActiveRosterId))
        {
            Settings.ActiveRosterId = Settings.RosterNames.Keys.FirstOrDefault();
        }
        if (!Settings.RosterNames.ContainsKey(Settings.DefaultRosterId))
        {
            Settings.DefaultRosterId = Settings.ActiveRosterId;
        }
        _plugin.SaveSettings();

        _cache.Clear();
    }

    public string GetRosterPath(Guid id) => Path.Combine(RosterFolder, $"{id:D}.json");

    public Roster? GetRoster(Guid id)
    {
        if (!_cache.TryGetValue(id, out var roster))
        {
            var path = GetRosterPath(id);
            if (!File.Exists(path))
            {
                return null;
            }

            try
            {
                roster = JsonSerializer.Deserialize<Roster>(File.ReadAllText(path), JsonOptions.Default);
                if (roster == null)
                {
                    return null;
                }
                _cache[id] = roster;
            }
            catch (Exception)
            {
                return null;
            }
        }

        return roster;
    }

    public void SaveRoster(Roster roster)
    {
        Directory.CreateDirectory(RosterFolder);
        roster.UpdatedAt = DateTime.Now;
        _cache[roster.Id] = roster;
        File.WriteAllText(GetRosterPath(roster.Id), JsonSerializer.Serialize(roster, JsonOptions.Default));
    }

    public Roster CreateRoster(string name)
    {
        var roster = new Roster { Name = string.IsNullOrWhiteSpace(name) ? "未命名名单" : name.Trim() };
        SaveRoster(roster);
        Settings.RosterNames[roster.Id] = roster.Name;
        return roster;
    }

    public void RenameRoster(Guid id, string newName)
    {
        if (!Settings.RosterNames.ContainsKey(id) || string.IsNullOrWhiteSpace(newName))
        {
            return;
        }
        Settings.RosterNames[id] = newName.Trim();
        var roster = GetRoster(id);
        if (roster != null)
        {
            roster.Name = newName.Trim();
            SaveRoster(roster);
        }
    }

    public void DeleteRoster(Guid id)
    {
        Settings.RosterNames.Remove(id);
        Settings.SubjectRosterMap.ClearValues(v => v == id);
        _cache.Remove(id);
        try
        {
            var path = GetRosterPath(id);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception)
        {
            // 删除失败时仅移除索引，不阻断流程
        }

        if (Settings.ActiveRosterId == id)
        {
            Settings.ActiveRosterId = Settings.RosterNames.Keys.FirstOrDefault();
        }
        if (Settings.DefaultRosterId == id)
        {
            Settings.DefaultRosterId = Settings.ActiveRosterId;
        }
    }

    public void SetActiveRoster(Guid id)
    {
        if (!Settings.RosterNames.ContainsKey(id))
        {
            return;
        }
        Settings.ActiveRosterId = id;
        ActiveRosterChanged?.Invoke();
    }

    public void InvalidateCache(Guid id)
    {
        _cache.Remove(id);
    }
}

public static class DictionaryExtensions
{
    /// <summary>移除字典中所有值等于指定值的项（用于名单删除时清理科目绑定）。</summary>
    public static void ClearValues<TKey>(this Dictionary<TKey, Guid> dict, Func<Guid, bool> predicate)
        where TKey : notnull
    {
        foreach (var key in dict.Where(kv => predicate(kv.Value)).Select(kv => kv.Key).ToList())
        {
            dict.Remove(key);
        }
    }
}
