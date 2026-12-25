namespace YaoRen.Plugin.Models;

/// <summary>
/// 一份名单档案。
/// </summary>
public class Roster
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = "未命名名单";

    public List<Student> Students { get; set; } = new();

    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}
