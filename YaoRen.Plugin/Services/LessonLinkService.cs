using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Shared;
using ClassIsland.Shared.Enums;
using ClassIsland.Shared.Models.Profile;
using Microsoft.Extensions.Logging;

namespace YaoRen.Plugin.Services;

/// <summary>
/// 课程联动服务：读取 ClassIsland 课程表（ILessonsService），上课时按当前科目
/// 自动切换到绑定的名单，并在每次时间状态变化（换课）时重置本轮不重复记录。
/// </summary>
public class LessonLinkService
{
    private readonly Plugin _plugin;
    private readonly DrawService _draw;
    private readonly RosterService _rosters;
    private readonly ILogger<LessonLinkService>? _logger;

    private ILessonsService? LessonsService { get; set; }
    private IProfileService? ProfileService { get; set; }

    /// <summary>名单因科目联动被自动切换时触发，参数为切换到的名单名与科目名。</summary>
    public event Action<string, string>? RosterSwitched;

    /// <summary>当前科目名（用于界面展示），无课程时为 null。</summary>
    public string? CurrentSubjectName { get; private set; }

    public LessonLinkService(Plugin plugin, DrawService draw, RosterService rosters)
    {
        _plugin = plugin;
        _draw = draw;
        _rosters = rosters;
        _logger = IAppHost.TryGetService<ILogger<LessonLinkService>>();
    }

    public void Initialize()
    {
        LessonsService = IAppHost.TryGetService<ILessonsService>();
        ProfileService = IAppHost.TryGetService<IProfileService>();

        if (LessonsService == null)
        {
            _logger?.LogWarning("摇人器：未能获取课程服务，课程联动不可用。");
            return;
        }

        LessonsService.CurrentTimeStateChanged += OnTimeStateChanged;
        ApplyForCurrentLesson(resetRound: false);
        _logger?.LogInformation("摇人器：课程联动已初始化。");
    }

    private void OnTimeStateChanged(object? sender, EventArgs e)
    {
        // 每次时间状态变化（换课/上下课）都重置「最近抽中」记录，避免上一节课的记录影响本节课
        _draw.ResetRecent();

        ApplyForCurrentLesson(resetRound: true);
    }

    private void ApplyForCurrentLesson(bool resetRound)
    {
        var subject = GetDisplayedSubjectName();
        CurrentSubjectName = subject;

        UpdateGate();

        if (!_plugin.Settings.EnableLessonLinkage)
        {
            return;
        }

        var state = LessonsService?.CurrentState ?? TimeState.AfterSchool;
        if (state != TimeState.OnClass)
        {
            return;
        }

        var targetRosterId = ResolveRosterIdForCurrentSubject();
        if (targetRosterId == Guid.Empty ||
            targetRosterId == _plugin.Settings.ActiveRosterId ||
            !_plugin.Settings.RosterNames.ContainsKey(targetRosterId))
        {
            return;
        }

        _rosters.SetActiveRoster(targetRosterId);
        if (resetRound)
        {
            _draw.ResetRound();
        }

        var rosterName = _plugin.Settings.RosterNames.GetValueOrDefault(targetRosterId, "?");
        _logger?.LogInformation("摇人器：检测到科目「{Subject}」，已自动切换名单「{Roster}」。", subject, rosterName);
        RosterSwitched?.Invoke(rosterName, subject ?? "");
    }

    private void UpdateGate()
    {
        var state = LessonsService?.CurrentState ?? TimeState.AfterSchool;
        if (!_plugin.Settings.BreakTimeDisable)
        {
            _draw.SetGate(true);
            return;
        }

        _draw.SetGate(state == TimeState.OnClass,
            state == TimeState.Breaking ? "当前处于课间，已按设置禁用抽取。" : "当前未在上课时间，已按设置禁用抽取。");
    }

    private string? GetDisplayedSubjectName()
    {
        return LessonsService?.CurrentSubject?.Name;
    }

    /// <summary>
    /// 解析当前科目对应的名单。找不到绑定或不在上课状态时返回空名单 Id。
    /// </summary>
    public Guid ResolveRosterIdForCurrentSubject()
    {
        if (LessonsService?.CurrentState != TimeState.OnClass)
        {
            return Guid.Empty;
        }

        var subject = LessonsService.CurrentSubject;
        var profile = ProfileService?.Profile;
        if (subject == null || profile == null)
        {
            return Guid.Empty;
        }

        var subjectId = FindSubjectId(profile, subject);
        if (subjectId != Guid.Empty &&
            _plugin.Settings.SubjectRosterMap.TryGetValue(subjectId, out var rosterId))
        {
            return rosterId;
        }

        return Guid.Empty;
    }

    private static Guid FindSubjectId(Profile profile, Subject subject)
    {
        foreach (var kv in profile.Subjects)
        {
            if (ReferenceEquals(kv.Value, subject))
            {
                return kv.Key;
            }
        }

        // 档案重载后实例可能变化，按名称兜底
        foreach (var kv in profile.Subjects)
        {
            if (kv.Value.Name == subject.Name)
            {
                return kv.Key;
            }
        }

        return Guid.Empty;
    }

    /// <summary>获取当前档案中全部科目（用于绑定界面）。</summary>
    public List<KeyValuePair<Guid, string>> GetSubjects()
    {
        var result = new List<KeyValuePair<Guid, string>>();
        var profile = ProfileService?.Profile;
        if (profile == null)
        {
            return result;
        }

        try
        {
            result.AddRange(profile.Subjects.Select(kv => new KeyValuePair<Guid, string>(kv.Key, kv.Value.Name)));
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "摇人器：读取科目列表失败。");
        }

        return result.OrderBy(kv => kv.Value, StringComparer.CurrentCulture).ToList();
    }

    public void RefreshNow()
    {
        Dispatcher.UIThread.Post(() => ApplyForCurrentLesson(resetRound: true), DispatcherPriority.Background);
    }
}
