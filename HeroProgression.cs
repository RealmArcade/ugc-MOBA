namespace Realm.Maps;

using Realm.MapAPI;

public sealed class HeroProgression
{
    private readonly HeroProgressionConfig _config;
    private readonly UnitId _hero;
    private readonly HashSet<int> _rewardedDeaths = [];
    private IGameAPI? _api;
    private const float PublishIntervalSeconds = 0.25f;

    private float _trackedXp;
    private float _trackedGold;
    private float _publishTimer;
    private bool _attached;

    public HeroProgression(UnitId hero, HeroProgressionConfig config)
    {
        _hero = hero;
        _config = config;
    }

    public void Attach(IGameAPI api)
    {
        if (_attached)
            return;

        _attached = true;
        _api = api;
        _trackedGold = MathF.Max(api.GetPlayer(_config.PlayerIndex).Gold, _config.MinStartingGold);
        api.SetPlayerGold(_config.PlayerIndex, _trackedGold);
        try
        {
            api.SetLeaderboardBoard(_config.LeaderboardId, "Hero", true);
            PublishBoard(api, 1);
        }
        catch (Exception ex)
        {
            api.BroadcastMessage($"HeroProgression leaderboard setup failed: {ex.Message}");
        }

        api.SendMessageToPlayer(_config.PlayerIndex, $"Starting gold: {(int)_trackedGold}");
        api.OnUnitDied += HandleUnitDied;
    }

    public void Update(IGameAPI api, float delta)
    {
        _trackedGold = api.GetPlayer(_config.PlayerIndex).Gold;

        // Rebuilding the board costs a handful of presentation events, so it is refreshed a few times a second rather
        // than on every tick.
        _publishTimer -= delta;
        if (_publishTimer > 0f)
            return;

        _publishTimer = PublishIntervalSeconds;
        PublishBoard(api, CurrentLevel(api));
    }

    /// <summary>States the hero's gold and level on its own board, rebuilt because a row can only be appended.</summary>
    private void PublishBoard(IGameAPI api, int level)
    {
        api.ClearLeaderboardBoard(_config.LeaderboardId);
        api.AddLeaderboardBoardRow(_config.LeaderboardId, -1, string.Empty, "Gold", $"{(int)_trackedGold}");
        api.AddLeaderboardBoardRow(_config.LeaderboardId, -1, string.Empty, "Level", $"{level}");
    }

    private int CurrentLevel(IGameAPI api)
    {
        if (_hero.IsValid && !_hero.IsDead)
            return _hero.Level;

        return 1 + (int)(_trackedXp / _config.XpPerLevel);
    }

    private void HandleUnitDied(UnitId dead, UnitId killer)
    {
        if (_api == null || !_hero.IsValid || dead.Player == _hero.Player || _hero.IsDead)
            return;
        if (!_rewardedDeaths.Add(dead.UniqueId))
            return;

        _ = killer.UniqueId;
        var reward = HeroKillReward.AfterKill(_config, _trackedGold, _trackedXp);
        _trackedGold = reward.Gold;
        _trackedXp = reward.Xp;
        _api.SetPlayerGold(_config.PlayerIndex, _trackedGold);
        _api.SetUnitLevel(_hero, reward.Level);
        PublishBoard(_api, reward.Level);
        _api.SendMessageToPlayer(
            _config.PlayerIndex,
            $"+{(int)_config.KillGold} gold (total {(int)_trackedGold}) | Level {reward.Level}");
    }
}
