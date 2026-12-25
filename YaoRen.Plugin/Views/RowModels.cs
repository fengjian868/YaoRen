using System.ComponentModel;
using System.Runtime.CompilerServices;
using YaoRen.Plugin.Models;

namespace YaoRen.Plugin.Views;

/// <summary>名单下拉项。</summary>
public record RosterItem(Guid Id, string Name);

/// <summary>科目下拉项。</summary>
public record SubjectItem(Guid Id, string Name);

/// <summary>科目绑定列表项。</summary>
public record BindingRow(Guid SubjectId, string SubjectName, Guid RosterId, string RosterName)
{
    public string Display => $"{SubjectName}  →  {RosterName}";
}

/// <summary>
/// 学生行的展示包装：提供性别文案等展示属性，编辑属性直接透传到 Student。
/// </summary>
public class StudentRow : INotifyPropertyChanged
{
    public StudentRow(Student student)
    {
        Student = student;
        RefreshGender();
    }

    public Student Student { get; }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public string Name
    {
        get => Student.Name;
        set => Student.Name = value;
    }

    public string Group
    {
        get => Student.Group;
        set => Student.Group = value;
    }

    public double Weight
    {
        get => Student.Weight;
        set => Student.Weight = value;
    }

    public bool IsExcluded
    {
        get => Student.IsExcluded;
        set => Student.IsExcluded = value;
    }

    public string GenderText { get; private set; } = "";

    public void RefreshGender()
    {
        GenderText = Student.Gender switch
        {
            Gender.Male => "男",
            Gender.Female => "女",
            _ => "—"
        };
        OnPropertyChanged(nameof(GenderText));
    }
}
