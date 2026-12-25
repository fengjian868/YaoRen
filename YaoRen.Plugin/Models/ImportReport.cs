using System.Text;

namespace YaoRen.Plugin.Models;

/// <summary>
/// 导入分析报告：供导入对话框向用户展示解析结果。
/// </summary>
public class ImportReport
{
    public string FileName { get; set; } = "";

    public string FileType { get; set; } = "";

    /// <summary>解析出的学生总数（去重后）。</summary>
    public int TotalCount => Students.Count;

    public int MaleCount => Students.Count(s => s.Gender == Gender.Male);

    public int FemaleCount => Students.Count(s => s.Gender == Gender.Female);

    public int UnknownGenderCount => Students.Count(s => s.Gender == Gender.Unknown);

    /// <summary>被去除的重复姓名数量。</summary>
    public int DuplicateCount { get; set; }

    /// <summary>被忽略的行数（空行、注释、无法解析等）。</summary>
    public int SkippedCount { get; set; }

    /// <summary>被忽略的行内容与原因（最多展示若干条）。</summary>
    public List<string> SkippedLines { get; set; } = new();

    public List<Student> Students { get; set; } = new();

    public string Summarize()
    {
        var sb = new StringBuilder();
        sb.Append($"共解析出 {TotalCount} 人");
        if (MaleCount + FemaleCount > 0)
        {
            sb.Append($"（男 {MaleCount} / 女 {FemaleCount} / 未标注 {UnknownGenderCount}）");
        }
        if (DuplicateCount > 0)
        {
            sb.Append($"，去除重复 {DuplicateCount} 人");
        }
        if (SkippedCount > 0)
        {
            sb.Append($"，跳过 {SkippedCount} 行");
        }
        sb.Append('。');
        return sb.ToString();
    }
}
