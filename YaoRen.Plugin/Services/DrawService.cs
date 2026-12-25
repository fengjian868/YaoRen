using System.Security.Cryptography;
using YaoRen.Plugin.Models;

namespace YaoRen.Plugin.Services;

public class DrawOptions
{
    public int Count { get; set; } = 1;

    public GenderFilter Gender { get; set; } = GenderFilter.All;

    /// <summary>为空字符串时不过滤分组。</summary>
    public string Group { get; set; } = "";

    public DrawMode Mode { get; set; } = DrawMode.WeightedFair;

    public bool AvoidRecentPicks { get; set; } = true;
}

public class DrawResult
{
    public List<Student> Picked { get; init; } = new();

    /// <summary>本次抽取前满足过滤条件的候选人数。</summary>
    public int CandidatesCount { get; init; }

    /// <summary>抽取后本轮剩余人数（仅 NoRepeatRound 模式有意义）。</summary>
    public int RoundRemaining { get; init; }

    /// <summary>本轮抽完自动开新一轮。</summary>
    public bool RoundWrapped { get; init; }

    /// <summary>非 null 表示本次抽取被阻止，值为面向用户的原因说明。</summary>
    public string? BlockedReason { get; init; }
}

/// <summary>
/// 抽取引擎。
/// 权重 = 手动权重 × 最近抽中降权系数；随机数取自操作系统熵源（RandomNumberGenerator）。
/// 最近降权系数参考 RandomPicker 的方案：最近 1 人 ×0，往前 ×0.5 / ×0.25 / ×0.125。
/// </summary>
public class DrawService
{
    private const int RecentWindow = 4;

    private readonly object _lock = new();
    private readonly Queue<Guid> _recent = new();
    private readonly HashSet<Guid> _roundPicked = new();

    public bool IsPickAllowed { get; set; } = true;

    public string? PickBlockedReason { get; set; }

    public int RoundRemaining { get; private set; }

    /// <summary>最近抽中的学生 Id（新 -> 旧），仅用于内部状态展示。</summary>
    public List<Guid> RecentIds { get; private set; } = new();

    public void ResetRound()
    {
        lock (_lock)
        {
            _roundPicked.Clear();
            RoundRemaining = 0;
        }
    }

    public void ResetRecent()
    {
        lock (_lock)
        {
            _recent.Clear();
            RecentIds = new List<Guid>();
        }
    }

    /// <summary>由课程联动或名单切换调用：标记当前是否允许抽取（课间禁用）。</summary>
    public void SetGate(bool allowed, string? reason = null)
    {
        IsPickAllowed = allowed;
        PickBlockedReason = reason;
    }

    public DrawResult Draw(List<Student> roster, DrawOptions options)
    {
        lock (_lock)
        {
            var pool = roster
                .Where(s => !s.IsExcluded && s.Weight > 0 && !string.IsNullOrWhiteSpace(s.Name))
                .ToList();

            if (options.Group.Length > 0)
            {
                pool = pool.Where(s => s.Group == options.Group).ToList();
            }

            if (options.Gender != GenderFilter.All)
            {
                pool = pool.Where(s => (int)s.Gender == (int)options.Gender).ToList();
            }

            if (pool.Count == 0)
            {
                return new DrawResult { BlockedReason = "没有满足条件的候选人（名单为空、已被排除或筛选条件过严）。" };
            }

            if (pool.Count < options.Count)
            {
                return new DrawResult { BlockedReason = $"满足条件的候选人（{pool.Count}）少于要抽取的人数（{options.Count}）。" };
            }

            var candidates = options.Mode == DrawMode.NoRepeatRound
                ? pool.Where(s => !_roundPicked.Contains(s.Id)).ToList()
                : pool.ToList();

            var wrapped = false;
            if (options.Mode == DrawMode.NoRepeatRound && candidates.Count == 0)
            {
                // 本轮抽完，自动开新一轮
                ResetRound();
                wrapped = true;
                candidates = pool.ToList();
            }

            var picked = new List<Student>();
            for (var i = 0; i < options.Count; i++)
            {
                if (options.Mode == DrawMode.NoRepeatRound && candidates.Count == 0)
                {
                    ResetRound();
                    wrapped = true;
                    candidates = pool.ToList();
                    if (candidates.Count == 0)
                    {
                        break;
                    }
                }

                var pick = SampleOne(candidates, options);
                if (pick == null)
                {
                    break;
                }

                picked.Add(pick);
                candidates.Remove(pick);
                _roundPicked.Add(pick.Id);
                _recent.Enqueue(pick.Id);
                while (_recent.Count > RecentWindow)
                {
                    _recent.Dequeue();
                }
            }

            RoundRemaining = options.Mode == DrawMode.NoRepeatRound ? candidates.Count : 0;
            RecentIds = _recent.Reverse().ToList();

            return new DrawResult
            {
                Picked = picked,
                CandidatesCount = pool.Count,
                RoundRemaining = RoundRemaining,
                RoundWrapped = wrapped,
                BlockedReason = picked.Count == 0 ? "抽取失败，没有可用的候选人。" : null
            };
        }
    }

    private Student? SampleOne(List<Student> candidates, DrawOptions options)
    {
        if (candidates.Count == 0)
        {
            return null;
        }

        var weights = new double[candidates.Count];
        var total = 0.0;
        for (var i = 0; i < candidates.Count; i++)
        {
            var w = candidates[i].Weight;
            if (options.AvoidRecentPicks)
            {
                w *= GetRecentFactor(candidates[i].Id);
            }
            if (w < 0)
            {
                w = 0;
            }
            weights[i] = w;
            total += w;
        }

        // 所有人都被降权清零（如全班只剩刚抽过的人）时，退回等概率抽取
        if (total <= 0)
        {
            total = candidates.Count;
            for (var i = 0; i < candidates.Count; i++)
            {
                weights[i] = 1;
            }
        }

        var r = RandomNumberGenerator.GetInt32(0, 1_000_000_000) / 1_000_000_000.0 * total;
        var cumulative = 0.0;
        for (var i = 0; i < candidates.Count; i++)
        {
            cumulative += weights[i];
            if (r < cumulative)
            {
                return candidates[i];
            }
        }

        return candidates[^1];
    }

    private double GetRecentFactor(Guid id)
    {
        // 队列顺序为「旧 -> 新」，需从队尾（最近一次抽中）开始匹配
        var list = _recent.ToList();
        for (var i = list.Count - 1; i >= 0; i--)
        {
            if (list[i] == id)
            {
                var recentIndex = list.Count - 1 - i;
                // 0 号位（最近一次抽中）完全不参与，之后按 0.5 / 0.25 / 0.125 衰减
                return recentIndex == 0 ? 0 : Math.Pow(0.5, recentIndex);
            }
        }
        return 1;
    }
}
