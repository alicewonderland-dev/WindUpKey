using System;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using WindUpKey.Quest;

namespace WindUpKey.Services;

/// <summary>
/// The IPC other plugins call to reward the player with wind or spare springs (IPC.md is the contract). Off until the
/// player allows it (<see cref="Configuration.AllowPluginRewards"/>). It never exposes the doll's wind.
/// </summary>
public sealed class PluginIpcService : IDisposable
{
    /// <summary>Major: a breaking change. Minor: something added.</summary>
    private const int ApiMajor = 1;
    private const int ApiMinor = 0;

    private readonly Configuration _config;
    private readonly WindTimerService _timer;
    private readonly QuestBoardService _quests;
    private readonly IFramework _framework;
    private readonly IPluginLog _log;

    private readonly ICallGateProvider<(int Major, int Minor)> _apiVersion;
    private readonly ICallGateProvider<int> _windStatus;
    private readonly ICallGateProvider<int> _springStatus;
    private readonly ICallGateProvider<double, int> _addWind;
    private readonly ICallGateProvider<int, int> _addSprings;
    private readonly ICallGateProvider<object> _initialized;
    private readonly ICallGateProvider<object> _disposing;

    public PluginIpcService(
        IDalamudPluginInterface pluginInterface,
        Configuration config,
        WindTimerService timer,
        QuestBoardService quests,
        IFramework framework,
        IPluginLog log)
    {
        _config = config;
        _timer = timer;
        _quests = quests;
        _framework = framework;
        _log = log;

        _apiVersion = pluginInterface.GetIpcProvider<(int Major, int Minor)>("WindUpKey.ApiVersion");
        _windStatus = pluginInterface.GetIpcProvider<int>("WindUpKey.GetWindStatus");
        _springStatus = pluginInterface.GetIpcProvider<int>("WindUpKey.GetSpringStatus");
        _addWind = pluginInterface.GetIpcProvider<double, int>("WindUpKey.AddWind");
        _addSprings = pluginInterface.GetIpcProvider<int, int>("WindUpKey.AddSprings");
        _initialized = pluginInterface.GetIpcProvider<object>("WindUpKey.Initialized");
        _disposing = pluginInterface.GetIpcProvider<object>("WindUpKey.Disposing");

        _apiVersion.RegisterFunc(() => (ApiMajor, ApiMinor));
        _windStatus.RegisterFunc(() => Guarded(WindStatus));
        _springStatus.RegisterFunc(() => Guarded(SpringStatus));
        _addWind.RegisterFunc(hours => Guarded(() => AddWind(hours, Caller(_addWind.GetContext()))));
        _addSprings.RegisterFunc(springs => Guarded(() => AddSprings(springs, Caller(_addSprings.GetContext()))));
        Announce(_initialized);
    }

    public void Dispose()
    {
        Announce(_disposing);
        _apiVersion.UnregisterFunc();
        _windStatus.UnregisterFunc();
        _springStatus.UnregisterFunc();
        _addWind.UnregisterFunc();
        _addSprings.UnregisterFunc();
    }

    private PluginRewardResult AddWind(double hours, string source)
    {
        var status = WindStatus();
        if (status != PluginRewardResult.Ok)
            return status;

        var result = PluginRewardRules.TakeWind(_quests.Board.PluginRewards, hours, DateTimeOffset.UtcNow);
        if (result == PluginRewardResult.Ok)
        {
            // Saves the allowance too.
            _timer.AddPluginWind(hours, source);
            _log.Information("Plugin reward: wind from {Source}", source);
        }

        return result;
    }

    private PluginRewardResult AddSprings(int springs, string source)
    {
        var status = SpringStatus();
        if (status != PluginRewardResult.Ok)
            return status;

        var result = PluginRewardRules.TakeSprings(_quests.Board.PluginRewards, springs, DateTimeOffset.UtcNow);
        if (result == PluginRewardResult.Ok)
        {
            _quests.AddPluginSprings(springs, source);
            _log.Information("Plugin reward: {Springs} springs from {Source}", springs, source);
        }

        return result;
    }

    private PluginRewardResult WindStatus() =>
        CommonStatus() is var status && status != PluginRewardResult.Ok ? status
        : _config.IsDoll ? PluginRewardResult.Ok
        : PluginRewardResult.NotADoll;

    private PluginRewardResult SpringStatus() =>
        CommonStatus() is var status && status != PluginRewardResult.Ok ? status
        : _quests.CanGrantSprings?.Invoke() == true ? PluginRewardResult.Ok
        : PluginRewardResult.NotReady;

    private PluginRewardResult CommonStatus()
    {
        // The wind, the board and the config belong to the framework thread.
        if (!_framework.IsInFrameworkUpdateThread)
            return PluginRewardResult.WrongThread;
        if (!_config.AllowPluginRewards)
            return PluginRewardResult.Disabled;
        if (!_quests.IsActiveCharacterReady())
            return PluginRewardResult.NotReady;
        return _config.IsOnVacation ? PluginRewardResult.OnVacation : PluginRewardResult.Ok;
    }

    /// <summary>The calling plugin's name, from Dalamud rather than the caller, so the player sees who really gave it.</summary>
    private static string Caller(IpcContext? context) =>
        context?.SourcePlugin?.Name is { } name && !string.IsNullOrWhiteSpace(name) ? name.Trim() : "Another plugin";

    private int Guarded(Func<PluginRewardResult> call)
    {
        try
        {
            return (int)call();
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "Plugin reward IPC failed");
            return (int)PluginRewardResult.NotReady;
        }
    }

    /// <summary>A subscriber that throws must not stop this plugin loading or unloading.</summary>
    private void Announce(ICallGateProvider<object> gate)
    {
        try
        {
            gate.SendMessage();
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "A plugin failed on a Wind-Up Key IPC message");
        }
    }
}
