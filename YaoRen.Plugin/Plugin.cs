using System.Web;
using Avalonia.Threading;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Abstractions.Services.SpeechService;
using ClassIsland.Core.Controls;
using ClassIsland.Core.Extensions.Registry;
using ClassIsland.Shared;
using ClassIsland.Shared.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using YaoRen.Plugin.Models;
using YaoRen.Plugin.NotificationProviders;
using YaoRen.Plugin.Services;
using YaoRen.Plugin.Views;

namespace YaoRen.Plugin;

[PluginEntrance]
public class Plugin : PluginBase
{
    private static readonly string UriBase = "YaoRen";

    private CancellationTokenSource? _pickCts;
    private LessonLinkService? _link;
    private RosterService? _rosters;
    private DrawService? _draw;
    private HistoryService? _history;
    private YaoRenNotificationProvider? _notificationProvider;
    private ISpeechService? _speech;
    private QuickPickWindow? _quickPickWindow;

    public Settings Settings { get; private set; } = new();

    public RosterService? Rosters => _rosters;

    public LessonLinkService? Link => _link;

    private string SettingsPath => Path.Combine(PluginConfigFolder, "Settings.json");

    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        Settings = ConfigureFileHelper.LoadConfig<Settings>(SettingsPath) ?? new Settings();
        Settings.PropertyChanged += (_, _) => SaveSettings();

        services.AddSingleton<DrawService>();
        services.AddSingleton<RosterService>(sp => new RosterService(this));
        services.AddSingleton<HistoryService>(sp => new HistoryService(this));
        services.AddSingleton<LessonLinkService>(sp =>
            new LessonLinkService(this, sp.GetRequiredService<DrawService>(),
                sp.GetRequiredService<RosterService>()));
        services.AddNotificationProvider<YaoRenNotificationProvider>();
        services.AddSettingsPage<SettingPage>();

        AppBase.Current.AppStarted += OnAppStarted;
        AppBase.Current.AppStopping += OnAppStopping;
    }

    private void OnAppStarted(object? sender, EventArgs e)
    {
        try
        {
            _draw = IAppHost.GetService<DrawService>();
            _rosters = IAppHost.GetService<RosterService>();
            _history = IAppHost.GetService<HistoryService>();
            _link = IAppHost.GetService<LessonLinkService>();
            _notificationProvider = IAppHost.TryGetService<YaoRenNotificationProvider>() ?? new YaoRenNotificationProvider();
            _speech = IAppHost.TryGetService<ISpeechService>();

            _rosters.Initialize();
            _history.Initialize();
            _link.Initialize();

            // URI 导航：classisland://plugins/YaoRen/Pick?count=1&gender=all
            IAppHost.TryGetService<IUriNavigationService>()?.HandlePluginsNavigation(
                $"{UriBase}/Pick",
                args => HandlePickUri(args.Uri));

            // 悬浮窗
            Dispatcher.UIThread.Post(UpdateQuickPickWindow, DispatcherPriority.Background);

            var logger = IAppHost.TryGetService<ILogger<Plugin>>();
            logger?.LogInformation("摇人器初始化完成。");
        }
        catch (Exception ex)
        {
            var logger = IAppHost.TryGetService<ILogger<Plugin>>();
            logger?.LogCritical(ex, "摇人器初始化失败。");
        }
    }

    private void OnAppStopping(object? sender, EventArgs e)
    {
        _pickCts?.Cancel();
        _quickPickWindow?.Close();
    }

    public void SaveSettings()
    {
        ConfigureFileHelper.SaveConfig(SettingsPath, Settings);
    }

    // ---------- URI 处理 ----------

    private void HandlePickUri(Uri uri)
    {
        int? count = null;
        GenderFilter? gender = null;
        var query = HttpUtility.ParseQueryString(uri.Query);
        if (int.TryParse(query["count"], out var c) && c is >= 1 and <= 10)
        {
            count = c;
        }
        gender = query["gender"]?.ToLowerInvariant() switch
        {
            "male" or "boy" => GenderFilter.Male,
            "female" or "girl" => GenderFilter.Female,
            _ => null
        };

        Dispatcher.UIThread.Post(() => PickAsync(count ?? Settings.QuickPickCount, gender ?? Settings.QuickPickGender),
            DispatcherPriority.Normal);
    }

    // ---------- 抽取主流程 ----------

    /// <summary>
    /// 抽人主流程（须在 UI 线程调用）：筛选 → 抽取 → 记录历史 → 展示（提醒/结果窗口/语音）。
    /// </summary>
    public async void PickAsync(int count, GenderFilter gender = GenderFilter.All, string group = "")
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => PickAsync(count, gender, group), DispatcherPriority.Normal);
            return;
        }

        try
        {
            if (_draw == null || _rosters == null || _history == null)
            {
                return;
            }

            // 课间禁用
            if (!_draw.IsPickAllowed)
            {
                await CommonTaskDialogs.ShowDialog("摇人器",
                    _draw.PickBlockedReason ?? "当前时间段已禁用抽取。");
                return;
            }

            var roster = _rosters.ActiveRoster;
            if (roster == null || roster.Students.Count == 0)
            {
                await CommonTaskDialogs.ShowDialog("摇人器", "还没有可用名单，请先在设置中导入或创建名单。");
                return;
            }

            // 取消上一次未结束的展示
            _pickCts?.Cancel();
            _pickCts?.Dispose();
            _pickCts = new CancellationTokenSource();
            var cts = _pickCts;

            var options = new DrawOptions
            {
                Count = count,
                Gender = gender,
                Group = group,
                Mode = Settings.DrawMode,
                AvoidRecentPicks = Settings.AvoidRecentPicks
            };
            var result = _draw.Draw(roster.Students, options);
            if (result.BlockedReason != null || result.Picked.Count == 0)
            {
                await CommonTaskDialogs.ShowDialog("摇人器", result.BlockedReason ?? "抽取失败。");
                return;
            }

            // 记录历史
            _history.Add(new HistoryEntry
            {
                RosterName = roster.Name,
                SubjectName = _link?.CurrentSubjectName ?? "",
                Names = result.Picked.Select(p => p.Name).ToList(),
                Mode = options.Mode
            });

            // 展示
            var names = string.Join("、", result.Picked.Select(p => p.Name));
            var duration = Settings.ResultWindowDuration;

            if (Settings.SpeechEnabled && _speech != null)
            {
                _speech.EnqueueSpeechQueue(Settings.SpeechBeforeText + names + Settings.SpeechAfterText);
            }

            if (Settings.ShowResultWindow)
            {
                var subInfo = (_link?.CurrentSubjectName is { Length: > 0 } subject ? subject + " · " : "") +
                              (options.Mode == DrawMode.NoRepeatRound
                                  ? $"本轮不重复 · 本轮剩余 {result.RoundRemaining} 人"
                                      + (result.RoundWrapped ? " · 已开启新一轮" : "")
                                  : "加权公平");
                var rollPool = roster.Students
                    .Where(s => !s.IsExcluded && !string.IsNullOrWhiteSpace(s.Name))
                    .Select(s => s.Name)
                    .ToList();
                if (rollPool.Count == 0)
                {
                    rollPool = [names];
                }

                var window = new DrawWindow(names, roster.Name, duration, cts.Token, subInfo, rollPool);
                window.Show();
            }

            if (Settings.ShowNotification && _notificationProvider != null)
            {
                await _notificationProvider.ShowPickResultAsync(names, duration, cts.Token);
            }
        }
        catch (Exception ex)
        {
            var logger = IAppHost.TryGetService<ILogger<Plugin>>();
            logger?.LogError(ex, "摇人器抽取过程出现异常。");
        }
    }

    // ---------- 悬浮窗 ----------

    public void UpdateQuickPickWindow()
    {
        try
        {
            if (Dispatcher.UIThread.CheckAccess() == false)
            {
                Dispatcher.UIThread.Post(UpdateQuickPickWindow, DispatcherPriority.Background);
                return;
            }

            if (Settings.ShowQuickPick)
            {
                _quickPickWindow ??= new QuickPickWindow(this);
                _quickPickWindow.RestorePosition();
                _quickPickWindow.Show();
            }
            else
            {
                _quickPickWindow?.Close();
                _quickPickWindow = null;
            }
        }
        catch (Exception)
        {
            // 悬浮窗显示失败不影响主流程
        }
    }

    public void QuickPick()
    {
        PickAsync(Settings.QuickPickCount, Settings.QuickPickGender);
    }
}
