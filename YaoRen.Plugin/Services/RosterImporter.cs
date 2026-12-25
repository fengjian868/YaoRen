using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ExcelDataReader;
using YaoRen.Plugin.Models;

namespace YaoRen.Plugin.Services;

/// <summary>
/// 名单导入与解析。支持：
/// - 文本名单（*.txt）：换行/逗号/空格/顿号分隔，# 开头为注释，支持「张三 *2」权重写法；
/// - CSV（*.csv）：可指定姓名列、性别列与男女映射关键字；
/// - Excel（*.xlsx / *.xls）：与 CSV 相同的列映射方式；
/// - SecRandom 名单（*.json）：{"张三": {"gender": "男"}} 结构。
/// </summary>
public static class RosterImporter
{
    private static readonly string[] NameSeparators = ["，", ",", "、", "\t", "    "];

    static RosterImporter()
    {
        // 旧版 .xls（BIFF）可能使用 GBK 等系统代码页，需注册编码提供方
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <summary>
    /// 解析文本名单。
    /// </summary>
    /// <param name="content">文件内容。</param>
    /// <param name="wholeLineAsName">true 时整行视为一个姓名（支持「1 张三」等行内编号会被原样保留）。</param>
    public static ImportReport ParseText(string content, bool wholeLineAsName = false)
    {
        var report = new ImportReport { FileType = "文本名单 (*.txt)" };
        var seen = new HashSet<string>();
        var lines = content.Split(["\r\n", "\n"], StringSplitOptions.None);

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                if (line.Length > 0)
                {
                    report.SkippedCount++;
                    report.SkippedLines.Add($"已忽略注释行：{Truncate(line)}");
                }
                continue;
            }

            // 解析行尾权重语法「张三 *2」
            var lineWeight = 1.0;
            var weightMatch = Regex.Match(line, @"^(.*?)\s*\*\s*(\d+(?:\.\d+)?)$");
            if (weightMatch.Success)
            {
                line = weightMatch.Groups[1].Value.Trim();
                lineWeight = double.Parse(weightMatch.Groups[2].Value);
            }

            var names = wholeLineAsName ? [line] : SplitNames(line);
            if (names.Count == 0)
            {
                report.SkippedCount++;
                report.SkippedLines.Add($"无法识别姓名：{Truncate(line)}");
                continue;
            }

            foreach (var name in names)
            {
                AddStudent(report, seen, name.Trim(), Gender.Unknown, lineWeight);
            }
        }

        return report;
    }

    /// <summary>
    /// 解析 CSV 名单。列号从 1 开始；genderColumn 为 0 表示不含性别列。
    /// </summary>
    public static ImportReport ParseCsv(string content, int nameColumn, int genderColumn,
        string maleKeyword, string femaleKeyword, bool hasHeader)
    {
        var report = new ImportReport { FileType = "CSV 名单 (*.csv)" };
        var seen = new HashSet<string>();
        var rows = SplitCsvLines(content);

        for (var i = 0; i < rows.Count; i++)
        {
            var cells = rows[i];
            if (cells.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            if (hasHeader && i == 0)
            {
                report.SkippedCount++;
                report.SkippedLines.Add($"已跳过标题行：{Truncate(string.Join(",", cells))}");
                continue;
            }

            var name = nameColumn >= 1 && nameColumn <= cells.Count ? cells[nameColumn - 1].Trim() : "";
            if (string.IsNullOrWhiteSpace(name))
            {
                report.SkippedCount++;
                report.SkippedLines.Add($"第 {i + 1} 行姓名列为空");
                continue;
            }

            var gender = Gender.Unknown;
            if (genderColumn >= 1 && genderColumn <= cells.Count)
            {
                gender = MapGender(cells[genderColumn - 1].Trim(), maleKeyword, femaleKeyword);
                if (gender == Gender.Unknown && !string.IsNullOrWhiteSpace(cells[genderColumn - 1]))
                {
                    report.SkippedLines.Add($"第 {i + 1} 行性别「{Truncate(cells[genderColumn - 1])}」无法识别，按未标注处理");
                }
            }

            AddStudent(report, seen, name, gender);
        }

        return report;
    }

    /// <summary>
    /// 解析 SecRandom 名单 JSON：{"张三": {"gender": "男"}, ...}。
    /// </summary>
    public static ImportReport ParseSecRandomJson(string content, string maleKeyword, string femaleKeyword)
    {
        var report = new ImportReport { FileType = "SecRandom 名单 (*.json)" };
        var seen = new HashSet<string>();

        try
        {
            using var doc = JsonDocument.Parse(content);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                report.SkippedCount++;
                report.SkippedLines.Add("JSON 根节点不是对象");
                return report;
            }

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                var name = prop.Name.Trim();
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                var gender = Gender.Unknown;
                if (prop.Value.ValueKind == JsonValueKind.Object &&
                    prop.Value.TryGetProperty("gender", out var g) &&
                    g.ValueKind == JsonValueKind.String)
                {
                    gender = MapGender(g.GetString() ?? "", maleKeyword, femaleKeyword);
                }

                AddStudent(report, seen, name, gender);
            }
        }
        catch (JsonException ex)
        {
            report.SkippedCount++;
            report.SkippedLines.Add($"JSON 解析失败：{ex.Message}");
        }

        return report;
    }

    private static void AddStudent(ImportReport report, HashSet<string> seen, string name, Gender gender,
        double weight = 1.0)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            report.SkippedCount++;
            return;
        }

        if (!seen.Add(name))
        {
            report.DuplicateCount++;
            return;
        }

        report.Students.Add(new Student
        {
            Name = name,
            Gender = gender,
            Weight = weight
        });
    }

    private static List<string> SplitNames(string line)
    {
        // 先按常见分隔符拆分，再按空格拆分（中文姓名之间通常没有空格，英文姓名按空格拆分）
        var segments = line.Split(NameSeparators, StringSplitOptions.RemoveEmptyEntries |
                                                   StringSplitOptions.TrimEntries);
        var names = new List<string>();
        foreach (var segment in segments)
        {
            var parts = segment.Split(' ', StringSplitOptions.RemoveEmptyEntries |
                                            StringSplitOptions.TrimEntries);
            foreach (var part in parts)
            {
                if (part.Length > 0)
                {
                    names.Add(part);
                }
            }
        }

        return names;
    }

    private static Gender MapGender(string text, string maleKeyword, string femaleKeyword)
    {
        if (!string.IsNullOrWhiteSpace(maleKeyword) && text.Contains(maleKeyword.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return Gender.Male;
        }
        if (!string.IsNullOrWhiteSpace(femaleKeyword) && text.Contains(femaleKeyword.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return Gender.Female;
        }
        return Gender.Unknown;
    }

    /// <summary>
    /// 解析 Excel 名单（.xlsx / .xls）。列号从 1 开始；genderColumn 为 0 表示不含性别列。
    /// </summary>
    public static ImportReport ParseExcel(Stream stream, string fileName, int nameColumn, int genderColumn,
        string maleKeyword, string femaleKeyword, bool hasHeader)
    {
        var report = new ImportReport
        {
            FileType = $"Excel 名单 ({Path.GetExtension(fileName).ToLowerInvariant()})"
        };
        var seen = new HashSet<string>();

        try
        {
            using var reader = ExcelReaderFactory.CreateReader(stream);
            var rowIndex = 0;
            while (reader.Read())
            {
                rowIndex++;

                var cells = new string[reader.FieldCount];
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    cells[i] = reader.IsDBNull(i)
                        ? ""
                        : Convert.ToString(reader.GetValue(i))?.Trim() ?? "";
                }

                if (cells.All(string.IsNullOrWhiteSpace))
                {
                    continue;
                }

                if (hasHeader && rowIndex == 1)
                {
                    report.SkippedCount++;
                    report.SkippedLines.Add($"已跳过标题行：{Truncate(string.Join(",", cells))}");
                    continue;
                }

                var name = nameColumn >= 1 && nameColumn <= cells.Length ? cells[nameColumn - 1] : "";
                if (string.IsNullOrWhiteSpace(name))
                {
                    report.SkippedCount++;
                    report.SkippedLines.Add($"第 {rowIndex} 行姓名列为空");
                    continue;
                }

                var gender = Gender.Unknown;
                if (genderColumn >= 1 && genderColumn <= cells.Length)
                {
                    gender = MapGender(cells[genderColumn - 1], maleKeyword, femaleKeyword);
                    if (gender == Gender.Unknown && !string.IsNullOrWhiteSpace(cells[genderColumn - 1]))
                    {
                        report.SkippedLines.Add($"第 {rowIndex} 行性别「{Truncate(cells[genderColumn - 1])}」无法识别，按未标注处理");
                    }
                }

                AddStudent(report, seen, name, gender);
            }
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or ArgumentException)
        {
            report.SkippedCount++;
            report.SkippedLines.Add($"Excel 解析失败：{ex.Message}");
        }

        return report;
    }

    /// <summary>
    /// 极简 CSV 行解析：支持双引号包裹与引号内逗号。
    /// </summary>
    private static List<List<string>> SplitCsvLines(string content)
    {
        var rows = new List<List<string>>();
        var cells = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;
        var rowStarted = false;

        for (var i = 0; i < content.Length; i++)
        {
            var c = content[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    cell.Append(c);
                }
            }
            else if (c == '"')
            {
                inQuotes = true;
                rowStarted = true;
            }
            else if (c == ',')
            {
                cells.Add(cell.ToString());
                cell.Clear();
                rowStarted = true;
            }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < content.Length && content[i + 1] == '\n')
                {
                    i++;
                }
                if (rowStarted || cell.Length > 0)
                {
                    cells.Add(cell.ToString());
                    rows.Add(cells);
                    cells = new List<string>();
                    cell.Clear();
                    rowStarted = false;
                }
            }
            else
            {
                cell.Append(c);
                rowStarted = true;
            }
        }

        if (rowStarted || cell.Length > 0)
        {
            cells.Add(cell.ToString());
            rows.Add(cells);
        }

        return rows;
    }

    private static string Truncate(string s)
    {
        s = s.Trim();
        return s.Length <= 24 ? s : s[..24] + "…";
    }
}
