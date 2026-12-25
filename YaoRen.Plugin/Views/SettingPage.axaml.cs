using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ClassIsland.Core;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Controls;
using ClassIsland.Core.Enums.SettingsWindow;
using ClassIsland.Shared;
using Microsoft.Extensions.Logging;
using System.Text;
using YaoRen.Plugin.Models;
using YaoRen.Plugin.Services;

namespace YaoRen.Plugin.Views;

/// <summary>
/// 摇人器设置页：名单管理、课程联动、抽取与展示设置、历史记录。
/// </summary>
[SettingsPageInfo("plugins.YaoRen", "摇人器", "\uE77B", "\uE77B", SettingsPageCategory.External)]
public partial class SettingPage : ClassIsland.Core.Abstractions.Controls.SettingsPageBase
{
    private readonly Plugin _plugin;
    private readonly RosterService _rosters;
    private readonly HistoryService _history;
    private readonly LessonLinkService _link;
    private readonly ILogger<SettingPage> _logger;

    private List<StudentRow> _studentRows = new();

    public SettingPage()
    {
        _plugin = IAppHost.GetService<Plugin>();
        _rosters = IAppHost.GetService<RosterService>();
        _history = IAppHost.GetService<HistoryService>();
        _link = IAppHost.GetService<LessonLinkService>();
        _logger = IAppHost.GetService<ILogger<SettingPage>>();

        InitializeComponent();
        LoadFromSettings();
        RefreshRosters();
        RefreshSubjects();
        RefreshBindings();
        RefreshHistory();
    }

    private Window? OwnerWindow =>
        TopLevel.GetTopLevel(this) as Window ?? AppBase.Current.GetRootWindow() as Window;

    // ---------- 设置同步 ----------

    private void LoadFromSettings()
    {
        LinkageToggle.IsChecked = _plugin.Settings.EnableLessonLinkage;
        ModeCombo.SelectedIndex = (int)_plugin.Settings.DrawMode;
        QuickCountBox.Value = (decimal)_plugin.Settings.QuickPickCount;
        AvoidRecentToggle.IsChecked = _plugin.Settings.AvoidRecentPicks;
        BreakDisableToggle.IsChecked = _plugin.Settings.BreakTimeDisable;
        ShowNotificationCheck.IsChecked = _plugin.Settings.ShowNotification;
        ShowWindowCheck.IsChecked = _plugin.Settings.ShowResultWindow;
        DurationBox.Value = (decimal)_plugin.Settings.ResultWindowDuration;
        SpeechCheck.IsChecked = _plugin.Settings.SpeechEnabled;
        SpeechBeforeBox.Text = _plugin.Settings.SpeechBeforeText;
        SpeechAfterBox.Text = _plugin.Settings.SpeechAfterText;
        QuickPickToggle.IsChecked = _plugin.Settings.ShowQuickPick;
        ShapeBox.SelectedIndex = _plugin.Settings.QuickPickShape == Models.QuickPickShape.Square ? 1 : 0;
        SizeBox.Value = (decimal)_plugin.Settings.QuickPickSize;
        DraggableToggle.IsChecked = _plugin.Settings.QuickPickDraggable;
    }

    // ---------- 名单管理 ----------

    private void RefreshRosters()
    {
        Dispatcher.UIThread.Post(() =>
        {
            var items = _plugin.Settings.RosterNames
                .OrderBy(kv => kv.Value, StringComparer.CurrentCulture)
                .Select(kv => new RosterItem(kv.Key, kv.Value))
                .ToList();

            RosterCombo.ItemsSource = items;
            RosterCombo.SelectedItem = items.FirstOrDefault(i => i.Id == _plugin.Settings.ActiveRosterId)
                                       ?? items.FirstOrDefault();

            DefaultRosterCombo.ItemsSource = items;
            DefaultRosterCombo.SelectedItem = items.FirstOrDefault(i => i.Id == _plugin.Settings.DefaultRosterId);

            BindRosterCombo.ItemsSource = items;
            BindRosterCombo.SelectedItem = items.FirstOrDefault(i => i.Id == _plugin.Settings.ActiveRosterId);

            RefreshStudents();
        });
    }

    private void OnRosterSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (RosterCombo.SelectedItem is not RosterItem item)
        {
            return;
        }

        _rosters.SetActiveRoster(item.Id);
        RefreshStudents();
    }

    private void RefreshStudents()
    {
        var roster = _rosters.ActiveRoster;
        _studentRows = roster?.Students.Select(s => new StudentRow(s)).ToList() ?? new List<StudentRow>();
        StudentList.ItemsSource = _studentRows;
    }

    private void SaveCurrentRoster()
    {
        var roster = _rosters.ActiveRoster;
        if (roster == null)
        {
            return;
        }
        _rosters.SaveRoster(roster);
    }

    private async void OnCreateRosterClick(object? sender, RoutedEventArgs e)
    {
        var name = RosterNameBox.Text;
        if (string.IsNullOrWhiteSpace(name))
        {
            await CommonTaskDialogs.ShowDialog("摇人器", "请先在文本框中输入名单名称。");
            return;
        }

        var roster = _rosters.CreateRoster(name);
        _rosters.SetActiveRoster(roster.Id);
        if (_plugin.Settings.DefaultRosterId == Guid.Empty ||
            _plugin.Settings.RosterNames.Count == 1)
        {
            _plugin.Settings.DefaultRosterId = roster.Id;
        }
        _plugin.SaveSettings();
        RosterNameBox.Text = "";
        RefreshRosters();
        RefreshBindings();
        _logger.LogInformation("摇人器：已创建名单「{Name}」", name);
    }

    private async void OnRenameRosterClick(object? sender, RoutedEventArgs e)
    {
        if (RosterCombo.SelectedItem is not RosterItem item)
        {
            return;
        }
        var name = RosterNameBox.Text;
        if (string.IsNullOrWhiteSpace(name))
        {
            await CommonTaskDialogs.ShowDialog("摇人器", "请先在文本框中输入新的名单名称。");
            return;
        }
        _rosters.RenameRoster(item.Id, name);
        _plugin.SaveSettings();
        RosterNameBox.Text = "";
        RefreshRosters();
        RefreshBindings();
    }

    private async void OnDeleteRosterClick(object? sender, RoutedEventArgs e)
    {
        if (RosterCombo.SelectedItem is not RosterItem item)
        {
            return;
        }

        _rosters.DeleteRoster(item.Id);
        _plugin.SaveSettings();
        RefreshRosters();
        RefreshBindings();
        await CommonTaskDialogs.ShowDialog("摇人器", $"名单「{item.Name}」已删除。");
    }

    private async void OnAddStudentsClick(object? sender, RoutedEventArgs e)
    {
        var roster = _rosters.ActiveRoster;
        if (roster == null)
        {
            return;
        }

        var text = AddStudentBox.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        // 支持空格批量添加（中文姓名场景），逗号/顿号也可作为分隔
        var names = text.Split(new[] { ' ', '　', ',', '，', '、', ';' }, StringSplitOptions.RemoveEmptyEntries |
                                                                      StringSplitOptions.TrimEntries);
        var existing = new HashSet<string>(roster.Students.Select(s => s.Name));
        var added = 0;
        foreach (var name in names)
        {
            if (existing.Add(name))
            {
                roster.Students.Add(new Student { Name = name });
                added++;
            }
        }

        SaveCurrentRoster();
        AddStudentBox.Text = "";
        RefreshStudents();
        if (added < names.Length)
        {
            await CommonTaskDialogs.ShowDialog("摇人器", $"已添加 {added} 人（跳过 {names.Length - added} 个重复姓名）。");
        }
    }

    private void OnRemoveStudentClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: StudentRow row } &&
            _rosters.ActiveRoster is { } roster &&
            roster.Students.Remove(row.Student))
        {
            SaveCurrentRoster();
            RefreshStudents();
        }
    }

    private void OnGenderClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: StudentRow row })
        {
            row.Student.Gender = row.Student.Gender switch
            {
                Models.Gender.Unknown => Models.Gender.Male,
                Models.Gender.Male => Models.Gender.Female,
                _ => Models.Gender.Unknown
            };
            row.RefreshGender();
            SaveCurrentRoster();
        }
    }

    private void OnExcludeChanged(object? sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: StudentRow })
        {
            SaveCurrentRoster();
        }
    }

    private void OnStudentEdited(object? sender, RoutedEventArgs e)
    {
        SaveCurrentRoster();
    }

    // ---------- 导入 / 导出 ----------

    private async void OnImportClick(object? sender, RoutedEventArgs e)
    {
        var owner = OwnerWindow;
        if (owner == null)
        {
            await CommonTaskDialogs.ShowDialog("摇人器", "无法获取窗口上下文，导入失败。");
            return;
        }

        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择要导入的名单文件",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("支持的名单文件")
                {
                    Patterns = new[] { "*.txt", "*.csv", "*.json", "*.xlsx", "*.xls" },
                    MimeTypes = new[] { "text/plain", "text/csv", "application/json" }
                },
                new FilePickerFileType("文本名单") { Patterns = new[] { "*.txt" } },
                new FilePickerFileType("CSV 名单") { Patterns = new[] { "*.csv" } },
                new FilePickerFileType("Excel 名单") { Patterns = new[] { "*.xlsx", "*.xls" } },
                new FilePickerFileType("SecRandom 名单") { Patterns = new[] { "*.json" } }
            }
        });

        if (files.Count == 0)
        {
            return;
        }

        var file = files[0];
        string? content = null;
        byte[]? binary = null;
        try
        {
            await using var stream = await file.OpenReadAsync();
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            binary = memory.ToArray();
            var ext = Path.GetExtension(file.Name).ToLowerInvariant();
            if (ext is not ".xlsx" and not ".xls")
            {
                content = Encoding.UTF8.GetString(binary);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "摇人器：读取文件失败 {File}", file.Name);
            await CommonTaskDialogs.ShowDialog("导入失败", "读取文件时发生错误，请重试。");
            return;
        }

        var report = await new ImportDialog(file.Name, content, binary).ShowDialog<Models.ImportReport?>(owner);
        if (report == null || report.Students.Count == 0)
        {
            return;
        }

        if (AppendToCurrent.IsChecked == true && _rosters.ActiveRoster is { } current)
        {
            var existing = new HashSet<string>(current.Students.Select(s => s.Name));
            var added = 0;
            foreach (var student in report.Students)
            {
                if (existing.Add(student.Name))
                {
                    current.Students.Add(student);
                    added++;
                }
            }
            SaveCurrentRoster();
            RefreshStudents();
            await CommonTaskDialogs.ShowDialog("导入完成",
                $"{report.Summarize()}\n已追加 {added} 人到当前名单。");
        }
        else
        {
            var rosterName = Path.GetFileNameWithoutExtension(file.Name);
            var roster = _rosters.CreateRoster(rosterName);
            roster.Students.AddRange(report.Students);
            _rosters.SaveRoster(roster);
            _rosters.SetActiveRoster(roster.Id);
            _plugin.SaveSettings();
            RefreshRosters();
            RefreshBindings();
            await CommonTaskDialogs.ShowDialog("导入完成", $"{report.Summarize()}\n已创建名单「{rosterName}」。");
        }
    }

    private async void OnExportRosterClick(object? sender, RoutedEventArgs e)
    {
        var owner = OwnerWindow;
        var roster = _rosters.ActiveRoster;
        if (owner == null || roster == null)
        {
            return;
        }

        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "导出名单为 CSV",
            SuggestedFileName = roster.Name,
            DefaultExtension = "csv",
            FileTypeChoices = new[] { new FilePickerFileType("CSV 名单") { Patterns = new[] { "*.csv" } } }
        });
        if (file == null)
        {
            return;
        }

        var sb = new System.Text.StringBuilder();
        sb.Append('\uFEFF');
        sb.AppendLine("姓名,性别,分组,权重,排除");
        foreach (var s in roster.Students)
        {
            sb.AppendLine($"{EscapeCsv(s.Name)},{(int)s.Gender},{EscapeCsv(s.Group)},{s.Weight},{(s.IsExcluded ? 1 : 0)}");
        }
        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync(sb.ToString());
        await CommonTaskDialogs.ShowDialog("导出完成", $"名单已导出到 {file.Path}。");
    }

    private static string EscapeCsv(string s) => $"\"{s.Replace("\"", "\"\"")}\"";

    // ---------- 科目绑定 ----------

    private void RefreshSubjects()
    {
        var subjects = _link.GetSubjects()
            .Select(kv => new SubjectItem(kv.Key, kv.Value))
            .OrderBy(s => s.Name, StringComparer.CurrentCulture)
            .ToList();
        SubjectCombo.ItemsSource = subjects;
    }

    private void OnSubjectComboChanged(object? sender, SelectionChangedEventArgs e)
    {
        // 仅用于交互反馈，无需处理
    }

    private void RefreshBindings()
    {
        var rows = _plugin.Settings.SubjectRosterMap
            .Select(kv =>
            {
                var subjectName = _link.GetSubjects().FirstOrDefault(s => s.Key == kv.Key).Value
                                  ?? kv.Key.ToString("B");
                var rosterName = _plugin.Settings.RosterNames.GetValueOrDefault(kv.Value, "未知名单");
                return new BindingRow(kv.Key, subjectName, kv.Value, rosterName);
            })
            .OrderBy(r => r.SubjectName, StringComparer.CurrentCulture)
            .ToList();
        BindingList.ItemsSource = rows;
    }

    private async void OnBindClick(object? sender, RoutedEventArgs e)
    {
        if (SubjectCombo.SelectedItem is not SubjectItem subject ||
            BindRosterCombo.SelectedItem is not RosterItem roster)
        {
            await CommonTaskDialogs.ShowDialog("摇人器", "请先选择要绑定的科目和名单。");
            return;
        }

        _plugin.Settings.SubjectRosterMap[subject.Id] = roster.Id;
        _plugin.SaveSettings();
        RefreshBindings();
        await CommonTaskDialogs.ShowDialog("摇人器",
            $"已绑定：科目「{subject.Name}」→ 名单「{roster.Name}」。\n上课进入该科目时会自动切换名单。");
    }

    private async void OnUnbindClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: BindingRow row })
        {
            _plugin.Settings.SubjectRosterMap.Remove(row.SubjectId);
            _plugin.SaveSettings();
            RefreshBindings();
            await CommonTaskDialogs.ShowDialog("摇人器", $"已解除科目「{row.SubjectName}」的绑定。");
        }
    }

    private void OnDefaultRosterChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DefaultRosterCombo.SelectedItem is RosterItem item)
        {
            _plugin.Settings.DefaultRosterId = item.Id;
            _plugin.SaveSettings();
        }
    }

    private void OnLinkageToggled(object? sender, RoutedEventArgs e)
    {
        _plugin.Settings.EnableLessonLinkage = LinkageToggle.IsChecked == true;
        _link.RefreshNow();
    }

    // ---------- 抽取设置 ----------

    private void OnModeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ModeCombo.SelectedIndex is >= 0)
        {
            _plugin.Settings.DrawMode = (Models.DrawMode)ModeCombo.SelectedIndex;
            // 切换抽取模式时重置本轮记录
            IAppHost.TryGetService<DrawService>()?.ResetRound();
        }
    }

    private void OnQuickCountChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (e.NewValue.HasValue)
        {
            _plugin.Settings.QuickPickCount = (int)e.NewValue.Value;
        }
    }

    private void OnAvoidRecentToggled(object? sender, RoutedEventArgs e)
    {
        _plugin.Settings.AvoidRecentPicks = AvoidRecentToggle.IsChecked == true;
    }

    private void OnBreakDisableToggled(object? sender, RoutedEventArgs e)
    {
        _plugin.Settings.BreakTimeDisable = BreakDisableToggle.IsChecked == true;
        _link.RefreshNow();
    }

    private void OnTestPickClick(object? sender, RoutedEventArgs e)
    {
        _plugin.PickAsync(_plugin.Settings.QuickPickCount);
    }

    // ---------- 结果展示 ----------

    private void OnShowNotificationToggled(object? sender, RoutedEventArgs e)
    {
        _plugin.Settings.ShowNotification = ShowNotificationCheck.IsChecked == true;
    }

    private void OnShowWindowToggled(object? sender, RoutedEventArgs e)
    {
        _plugin.Settings.ShowResultWindow = ShowWindowCheck.IsChecked == true;
    }

    private void OnDurationChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (e.NewValue.HasValue)
        {
            _plugin.Settings.ResultWindowDuration = (double)e.NewValue.Value;
        }
    }

    private void OnSpeechToggled(object? sender, RoutedEventArgs e)
    {
        _plugin.Settings.SpeechEnabled = SpeechCheck.IsChecked == true;
    }

    // ---------- 悬浮窗 ----------

    private void OnQuickPickToggled(object? sender, RoutedEventArgs e)
    {
        _plugin.Settings.ShowQuickPick = QuickPickToggle.IsChecked == true;
        _plugin.UpdateQuickPickWindow();
    }

    private void OnShapeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_plugin == null) return;
        _plugin.Settings.QuickPickShape =
            ShapeBox.SelectedIndex == 1 ? Models.QuickPickShape.Square : Models.QuickPickShape.Ball;
    }

    private void OnSizeChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (_plugin == null || e.NewValue == null) return;
        _plugin.Settings.QuickPickSize = (double)e.NewValue.Value;
    }

    private void OnDraggableChanged(object? sender, RoutedEventArgs e)
    {
        if (_plugin == null) return;
        _plugin.Settings.QuickPickDraggable = DraggableToggle.IsChecked == true;
    }

    private void OnColorClick(object? sender, RoutedEventArgs e)
    {
        if (_plugin == null || sender is not Button { Tag: string color }) return;
        _plugin.Settings.QuickPickColor = color;
    }

    // ---------- 历史记录 ----------

    private void RefreshHistory()
    {
        var entries = _history.GetRecent(50);
        HistoryList.ItemsSource = entries.Select(en => en.Display).ToList();

        var stats = _history.GetStats(30).Take(8).ToList();
        StatsText.Text = stats.Count == 0
            ? "近 30 天暂无统计（每次抽取会自动记录）。"
            : "近 30 天抽中最多：" + string.Join("，", stats.Select(kv => $"{kv.Key}×{kv.Value}"));
    }

    private void OnHistoryRefreshClick(object? sender, RoutedEventArgs e) => RefreshHistory();

    private async void OnHistoryExportClick(object? sender, RoutedEventArgs e)
    {
        var owner = OwnerWindow;
        if (owner == null)
        {
            return;
        }

        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "导出抽取历史为 CSV",
            SuggestedFileName = "摇人器历史记录",
            DefaultExtension = "csv",
            FileTypeChoices = new[] { new FilePickerFileType("CSV 文件") { Patterns = new[] { "*.csv" } } }
        });
        if (file == null)
        {
            return;
        }

        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync(_history.ExportCsv());
        await CommonTaskDialogs.ShowDialog("导出完成", $"历史记录已导出到 {file.Path}。");
    }

    private async void OnHistoryClearClick(object? sender, RoutedEventArgs e)
    {
        _history.ClearAll();
        RefreshHistory();
        await CommonTaskDialogs.ShowDialog("摇人器", "历史记录已清空。");
    }
}
