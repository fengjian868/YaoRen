namespace YaoRen.Plugin.Models;

public enum Gender
{
    Unknown = 0,
    Male = 1,
    Female = 2
}

public enum GenderFilter
{
    All = 0,
    Male = 1,
    Female = 2
}

public enum DrawMode
{
    /// <summary>
    /// 加权公平抽取：结合手动权重与最近抽中降权。
    /// </summary>
    WeightedFair = 0,

    /// <summary>
    /// 本轮不重复：抽中的人本轮不再出现，抽完自动开新一轮。
    /// </summary>
    NoRepeatRound = 1
}

/// <summary>
/// 悬浮抽人按钮的外形。
/// </summary>
public enum QuickPickShape
{
    /// <summary>胶囊：图标 + 文字的圆角按钮（参考图样式，配一个重置本轮小按钮）。</summary>
    Pill = 0,

    /// <summary>圆球。</summary>
    Ball = 1,

    /// <summary>方框（圆角矩形）。</summary>
    Square = 2
}

/// <summary>
/// 名单中的一个学生。
/// </summary>
public class Student
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = "";

    public Gender Gender { get; set; } = Gender.Unknown;

    /// <summary>
    /// 手动权重，默认 1.0；0 表示不参与抽取。
    /// </summary>
    public double Weight { get; set; } = 1.0;

    /// <summary>
    /// 分组名（如 1 组、2 组），空字符串表示未分组。
    /// </summary>
    public string Group { get; set; } = "";

    /// <summary>
    /// 临时排除（请假、免抽等），不参与抽取。
    /// </summary>
    public bool IsExcluded { get; set; }
}
