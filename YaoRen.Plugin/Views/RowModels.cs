using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Media;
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
/// 学生行的展示包装：提供序号、性别样式、权重文案等展示属性，编辑属性直接透传到 Student。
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

    public bool IsExcluded
    {
        get => Student.IsExcluded;
        set => Student.IsExcluded = value;
    }

    /// <summary>权重：0 表示排除（不参与抽取），即滑条最左端。</summary>
    public double Weight
    {
        get => Student.Weight;
        set
        {
            if (Student.Weight == value) return;
            Student.Weight = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(WeightText));
        }
    }

    /// <summary>序号（表格第一列），由 RefreshStudents 填充。</summary>
    public int Index { get; set; } = 1;

    public string IndexText => Index.ToString();

    /// <summary>权重显示文案：0 显示「排除」，其余保留两位小数。</summary>
    public string WeightText => Student.Weight <= 0 ? "排除" : Student.Weight.ToString("0.00");

    public string GenderText { get; private set; } = "";

    /// <summary>性别按钮底色：男蓝 / 女粉 / 未标注灰。</summary>
    public IBrush GenderBrush { get; private set; } = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x5B));

    public void RefreshGender()
    {
        GenderText = Student.Gender switch
        {
            Gender.Male => "男",
            Gender.Female => "女",
            _ => "—"
        };
        GenderBrush = Student.Gender switch
        {
            Gender.Male => new SolidColorBrush(Color.FromRgb(0x4C, 0xB3, 0xE8)),
            Gender.Female => new SolidColorBrush(Color.FromRgb(0xF4, 0x8F, 0xB1)),
            _ => new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x5B))
        };
        OnPropertyChanged(nameof(GenderText));
        OnPropertyChanged(nameof(GenderBrush));
    }
}
