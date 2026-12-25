using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ExcelDataReader;
using MiniExcelLibs;
using YaoRen.Plugin.Models;

namespace YaoRen.Plugin.Services;

/// <summary>
/// 名单导入与解析。支持：
/// - 文本名单（*.txt）：换行/逗号/空格/顿号分隔，# 开头为注释，支持「张三 *2」权重写法；
/// - CSV（*.csv）：可指定姓名列、性别列与男女映射关键字，或自动识别列；
/// - Excel（*.xlsx / *.xls）：扫描全部工作表选取数据最多的一张，列映射方式与 CSV 相同；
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
    /// autoColumns 为 true 时忽略手动列号，按内容自动识别姓名/性别列。
    /// </summary>
    public static ImportReport ParseCsv(string content, int nameColumn, int genderColumn,
        string maleKeyword, string femaleKeyword, bool hasHeader, bool autoColumns = false)
    {
        var grid = SplitCsvLines(content);
        return BuildFromGrid(grid, "CSV 名单 (*.csv)", nameColumn, genderColumn,
            maleKeyword, femaleKeyword, hasHeader, autoColumns);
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

    /// <summary>
    /// 解析 Excel 名单（.xlsx / .xls）。
    /// .xlsx 基于 MiniExcel（与 SecRandom 同方案），扫描全部工作表选取数据最多的一张；
    /// 旧版 .xls（BIFF）走 ExcelDataReader。
    /// </summary>
    public static ImportReport ParseExcel(Stream stream, string fileName, int nameColumn, int genderColumn,
        string maleKeyword, string femaleKeyword, bool hasHeader, bool autoColumns = false)
    {
        var fileType = $"Excel 名单 ({Path.GetExtension(fileName).ToLowerInvariant()})";
        return fileName.EndsWith(".xls", StringComparison.OrdinalIgnoreCase) && !fileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)
            ? ParseLegacyXls(stream, fileName, nameColumn, genderColumn, maleKeyword, femaleKeyword, hasHeader, autoColumns)
            : ParseOpenXmlExcel(stream, fileName, nameColumn, genderColumn, maleKeyword, femaleKeyword, hasHeader, autoColumns);
    }

    /// <summary>解析 .xlsx（MiniExcel）。</summary>
    private static ImportReport ParseOpenXmlExcel(Stream stream, string fileName, int nameColumn, int genderColumn,
        string maleKeyword, string femaleKeyword, bool hasHeader, bool autoColumns)
    {
        var fileType = $"Excel 名单 ({Path.GetExtension(fileName).ToLowerInvariant()})";
        ImportReport? best = null;
        var sheetSummaries = new List<string>();

        try
        {
            foreach (var sheet in MiniExcel.GetSheetNames(stream))
            {
                stream.Position = 0;
                var rows = MiniExcel.Query(stream, useHeaderRow: false, sheetName: sheet, excelType: ExcelType.XLSX);
                var grid = ReadGrid(rows);
                var report = BuildFromGrid(grid, fileType, nameColumn, genderColumn,
                    maleKeyword, femaleKeyword, hasHeader, autoColumns);
                sheetSummaries.Add($"{sheet}: {report.Students.Count} 人");

                if (best == null || report.Students.Count > best.Students.Count)
                {
                    best = report;
                }
            }

            if (best != null)
            {
                if (sheetSummaries.Count > 1)
                {
                    best.SkippedLines.Insert(0, $"共 {sheetSummaries.Count} 张工作表（{string.Join("，", sheetSummaries)}），已选取数据最多的一张");
                }
                if (best.Students.Count == 0)
                {
                    best.SkippedLines.Insert(0, "所有工作表都未解析出学生，请检查列映射或数据格式");
                }
                return best;
            }

            var empty = new ImportReport { FileType = fileType };
            empty.SkippedCount++;
            empty.SkippedLines.Add("文件中没有工作表");
            return empty;
        }
        catch (Exception ex)
        {
            var failed = new ImportReport { FileType = fileType };
            failed.SkippedCount++;
            failed.SkippedLines.Add($"Excel 解析失败：{ex.Message}");
            failed.SkippedLines.Add("请确认文件是标准的 xlsx 格式（WPS「输出为 Excel」或另存为 xlsx 后重试）");
            return failed;
        }
    }

    /// <summary>解析旧版 .xls（BIFF 格式，ExcelDataReader）。</summary>
    private static ImportReport ParseLegacyXls(Stream stream, string fileName, int nameColumn, int genderColumn,
        string maleKeyword, string femaleKeyword, bool hasHeader, bool autoColumns)
    {
        var fileType = $"Excel 名单 ({Path.GetExtension(fileName).ToLowerInvariant()})";
        var report = new ImportReport { FileType = fileType };

        try
        {
            using var reader = ExcelReaderFactory.CreateReader(stream);
            var grid = new List<List<string>>();
            do
            {
                while (reader.Read())
                {
                    var cells = new List<string>();
                    for (var i = 0; i < reader.FieldCount; i++)
                    {
                        cells.Add(reader.IsDBNull(i) ? "" : Convert.ToString(reader.GetValue(i))?.Trim() ?? "");
                    }
                    grid.Add(cells);
                }
            } while (reader.NextResult());

            report = BuildFromGrid(grid, fileType, nameColumn, genderColumn,
                maleKeyword, femaleKeyword, hasHeader, autoColumns);
        }
        catch (Exception ex)
        {
            report = new ImportReport { FileType = fileType };
            report.SkippedCount++;
            report.SkippedLines.Add($"xls 解析失败：{ex.Message}");
        }

        return report;
    }

    /// <summary>
    /// 把 MiniExcel 动态行（列键为 A/B/C…）转换为字符串网格。
    /// </summary>
    private static List<List<string>> ReadGrid(IEnumerable<dynamic> rows)
    {
        var grid = new List<List<string>>();
        foreach (IDictionary<string, object?> row in rows)
        {
            var maxIndex = 0;
            var cells = new Dictionary<int, string>();
            foreach (var (key, value) in row)
            {
                var index = ColumnLetterToIndex(key);
                if (index < 0)
                {
                    continue;
                }

                maxIndex = Math.Max(maxIndex, index);
                var text = value switch
                {
                    null => "",
                    DateTime dt => dt.ToString("yyyy-MM-dd"),
                    double d => d.ToString("0.####"),
                    float f => f.ToString("0.####"),
                    decimal m => m.ToString("0.####"),
                    _ => Convert.ToString(value)?.Trim() ?? ""
                };
                cells[index] = text;
            }

            var list = new List<string>(new string[maxIndex + 1]);
            foreach (var (index, text) in cells)
            {
                list[index] = text;
            }

            grid.Add(list);
        }

        return grid;
    }

    /// <summary>
    /// 统一的网格解析入口（CSV 与 Excel 共用）。
    /// </summary>
    private static ImportReport BuildFromGrid(List<List<string>> grid, string fileType, int nameColumn,
        int genderColumn, string maleKeyword, string femaleKeyword, bool hasHeader, bool autoColumns)
    {
        var report = new ImportReport { FileType = fileType };
        var seen = new HashSet<string>();

        grid = [.. grid.Where(cells => cells.Any(c => !string.IsNullOrWhiteSpace(c)))];
        if (grid.Count == 0)
        {
            report.SkippedCount++;
            report.SkippedLines.Add("文件中没有数据");
            return report;
        }

        var startRow = 0;
        if (autoColumns)
        {
            (nameColumn, genderColumn) = DetectColumns(grid, maleKeyword, femaleKeyword);
            report.SkippedLines.Add($"自动识别：姓名列 {nameColumn}，性别列 {(genderColumn > 0 ? genderColumn : "无")}");

            // 自动模式下即使用户没勾选「含标题行」，也尝试识别表头并跳过
            if (LooksLikeHeader(grid[0]))
            {
                hasHeader = true;
            }
        }

        if (hasHeader)
        {
            report.SkippedCount++;
            report.SkippedLines.Add($"已跳过标题行：{Truncate(string.Join(",", grid[0]))}");
            startRow = 1;
        }

        for (var i = startRow; i < grid.Count; i++)
        {
            var cells = grid[i];
            var name = nameColumn >= 1 && nameColumn <= cells.Count ? cells[nameColumn - 1].Trim() : "";

            // 支持单元格内权重写法「张三 *2」
            var weight = 1.0;
            var weightMatch = Regex.Match(name, @"^(.*?)\s*\*\s*(\d+(?:\.\d+)?)$");
            if (weightMatch.Success)
            {
                name = weightMatch.Groups[1].Value.Trim();
                weight = double.Parse(weightMatch.Groups[2].Value);
            }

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

            AddStudent(report, seen, name, gender, weight);
        }

        return report;
    }

    /// <summary>
    /// 按内容自动识别姓名列与性别列：
    /// 姓名列取「姓名样文本」最多的一列，性别列取男女关键字占比最高的一列（不足 30% 则视为无性别列）。
    /// </summary>
    private static (int NameColumn, int GenderColumn) DetectColumns(
        List<List<string>> grid, string maleKeyword, string femaleKeyword)
    {
        var columnCount = grid.Max(cells => cells.Count);
        var nameScores = new int[columnCount];
        var genderScores = new int[columnCount];

        foreach (var cells in grid.Skip(1))
        {
            for (var c = 0; c < cells.Count && c < columnCount; c++)
            {
                var text = cells[c].Trim();
                if (text.Length == 0)
                {
                    continue;
                }

                if (IsNameText(text))
                {
                    nameScores[c]++;
                }

                if (IsGenderText(text, maleKeyword, femaleKeyword))
                {
                    genderScores[c]++;
                }
            }
        }

        var rowCount = Math.Max(1, grid.Count - 1);
        var nameColumn = 0;
        var bestScore = 0;
        for (var c = 0; c < columnCount; c++)
        {
            if (nameScores[c] > bestScore)
            {
                bestScore = nameScores[c];
                nameColumn = c + 1;
            }
        }

        var genderColumn = 0;
        var bestGender = 0;
        for (var c = 0; c < columnCount; c++)
        {
            if (c + 1 != nameColumn && genderScores[c] > bestGender && genderScores[c] >= rowCount * 0.3)
            {
                bestGender = genderScores[c];
                genderColumn = c + 1;
            }
        }

        return (nameColumn, genderColumn);
    }

    /// <summary>是否像姓名：中文/字母/间隔号组成、1~10 字、非纯数字、不是性别词。</summary>
    private static bool IsNameText(string text)
    {
        if (text.Length is < 1 or > 10 || text.All(char.IsDigit))
        {
            return false;
        }

        return Regex.IsMatch(text, @"^[\u4E00-\u9FA5A-Za-z·•\s]+$");
    }

    private static bool IsGenderText(string text, string maleKeyword, string femaleKeyword)
    {
        return MapGender(text, maleKeyword, femaleKeyword) != Gender.Unknown ||
               text is "男" or "女" or "M" or "F" or "m" or "f";
    }

    private static bool LooksLikeHeader(List<string> cells)
    {
        // 精确匹配短单元格，避免把「李名单」这类正常姓名误判为表头
        return cells.Any(c =>
            c.Trim() is "姓名" or "名字" or "性别" or "学号" or "序号" or "编号" or "Name" or "Gender"
            || c.Trim().Equals("姓名名单", StringComparison.Ordinal));
    }

    /// <summary>Excel 列字母（A、B、…、AA）转列序号（1 起）。</summary>
    private static int ColumnLetterToIndex(string letter)
    {
        var index = 0;
        foreach (var ch in letter.ToUpperInvariant())
        {
            if (ch is < 'A' or > 'Z')
            {
                return -1;
            }

            index = index * 26 + (ch - 'A' + 1);
        }

        return index - 1;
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
