using System.Text;
using System.Text.Json;
using YaoRen.Plugin.Models;

namespace YaoRen.Plugin.Services;

public class HistoryEntry
{
    public DateTime Time { get; set; } = DateTime.Now;

    public string RosterName { get; set; } = "";

    /// <summary>抽中时对应的科目名（无课程联动时为空）。</summary>
    public string SubjectName { get; set; } = "";

    public List<string> Names { get; set; } = new();

    public DrawMode Mode { get; set; }

    /// <summary>用于设置页历史列表展示。</summary>
    public string Display =>
        $"{Time:MM-dd HH:mm} [{RosterName}]{(SubjectName.Length > 0 ? $"（{SubjectName}）" : "")} {string.Join("、", Names)}";
}

/// <summary>
/// 抽取历史记录：按月保存为 History/{yyyy-MM}.json，支持统计与 CSV 导出。
/// </summary>
public class HistoryService
{
    private readonly Plugin _plugin;

    public HistoryService(Plugin plugin)
    {
        _plugin = plugin;
    }

    private string HistoryFolder => Path.Combine(_plugin.PluginConfigFolder, "History");

    private string MonthFilePath(DateTime time) =>
        Path.Combine(HistoryFolder, $"{time:yyyy-MM}.json");

    public void Initialize()
    {
        Directory.CreateDirectory(HistoryFolder);
        Cleanup(( _plugin.Settings.HistoryRetentionDays));
    }

    public void Add(HistoryEntry entry)
    {
        try
        {
            var list = LoadMonth(entry.Time);
            list.Add(entry);
            File.WriteAllText(MonthFilePath(entry.Time),
                JsonSerializer.Serialize(list, JsonOptions.Default));
        }
        catch (Exception)
        {
            // 历史记录失败不影响抽取流程
        }
    }

    /// <summary>按时间倒序取最近 limit 条记录（跨最近两个月）。</summary>
    public List<HistoryEntry> GetRecent(int limit = 50)
    {
        var entries = new List<HistoryEntry>();
        var now = DateTime.Now;
        entries.AddRange(LoadMonth(now));
        entries.AddRange(LoadMonth(now.AddMonths(-1)));
        return entries.OrderByDescending(e => e.Time).Take(limit).ToList();
    }

    /// <summary>统计最近 days 天内每个姓名被抽中的次数。</summary>
    public Dictionary<string, int> GetStats(int days = 30)
    {
        var stats = new Dictionary<string, int>();
        var now = DateTime.Now;
        for (var month = 0; month >= -2; month--)
        {
            foreach (var entry in LoadMonth(now.AddMonths(month)))
            {
                if ((now - entry.Time).TotalDays > days)
                {
                    continue;
                }
                foreach (var name in entry.Names)
                {
                    stats[name] = stats.TryGetValue(name, out var c) ? c + 1 : 1;
                }
            }
        }
        return stats.OrderByDescending(kv => kv.Value).ToDictionary(kv => kv.Key, kv => kv.Value);
    }

    /// <summary>导出全部历史为 CSV 文本（BOM 便于 Excel 直接打开）。</summary>
    public string ExportCsv()
    {
        var sb = new StringBuilder();
        sb.Append('\uFEFF');
        sb.AppendLine("时间,名单,科目,人数,抽中者,模式");
        foreach (var entry in LoadAll().OrderBy(e => e.Time))
        {
            sb.Append($"{entry.Time:yyyy-MM-dd HH:mm:ss},");
            sb.Append($"{EscapeCsv(entry.RosterName)},");
            sb.Append($"{EscapeCsv(entry.SubjectName)},");
            sb.Append($"{entry.Names.Count},");
            sb.Append($"{EscapeCsv(string.Join("、", entry.Names))},");
            sb.AppendLine(entry.Mode == DrawMode.NoRepeatRound ? "本轮不重复" : "加权公平");
        }
        return sb.ToString();
    }

    public void ClearAll()
    {
        try
        {
            if (Directory.Exists(HistoryFolder))
            {
                Directory.Delete(HistoryFolder, true);
            }
            Directory.CreateDirectory(HistoryFolder);
        }
        catch (Exception)
        {
            // 忽略清理失败
        }
    }

    private void Cleanup(int retentionDays)
    {
        try
        {
            foreach (var file in Directory.GetFiles(HistoryFolder, "*.json"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (!DateTime.TryParseExact(name, "yyyy-MM", null,
                        System.Globalization.DateTimeStyles.None, out var month))
                {
                    continue;
                }
                if ((DateTime.Now - month.AddMonths(1)).TotalDays > retentionDays)
                {
                    File.Delete(file);
                }
            }
        }
        catch (Exception)
        {
            // 忽略清理失败
        }
    }

    private List<HistoryEntry> LoadMonth(DateTime time)
    {
        try
        {
            var path = MonthFilePath(time);
            if (!File.Exists(path))
            {
                return new List<HistoryEntry>();
            }
            var list = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(path), JsonOptions.Default);
            return list ?? new List<HistoryEntry>();
        }
        catch (Exception)
        {
            return new List<HistoryEntry>();
        }
    }

    private List<HistoryEntry> LoadAll()
    {
        var all = new List<HistoryEntry>();
        try
        {
            foreach (var file in Directory.GetFiles(HistoryFolder, "*.json"))
            {
                var list = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(file), JsonOptions.Default);
                if (list != null)
                {
                    all.AddRange(list);
                }
            }
        }
        catch (Exception)
        {
            // 忽略损坏的文件
        }
        return all;
    }

    private static string EscapeCsv(string s) => $"\"{s.Replace("\"", "\"\"")}\"";
}
