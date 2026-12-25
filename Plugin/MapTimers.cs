using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Timers;
using CSSTimer = CounterStrikeSharp.API.Modules.Timers.Timer;

namespace FortniteEmotes;

public partial class Plugin
{
    // BasePlugin.AddTimer keeps expired handles until unload. Timer.Kill stops the native
    // timer, but the delegate passed to its constructor has a permanent FunctionReference.
    private readonly Dictionary<CSSTimer, int> _mapTimers = new();

    private CSSTimer? _roundEndStop;

    private CSSTimer AddMapTimer(float delay, Action callback, bool repeat = false)
    {
        CSSTimer? timer = null;
        void Invoke()
        {
            if (!repeat)
                ReleaseMapTimer(timer!);
            callback();
        }

        Action invoke = Invoke;
        int reference = FunctionReference.Create(invoke).Identifier;
        try
        {
            timer = new CSSTimer(delay, invoke, repeat ? TimerFlags.REPEAT : 0);
        }
        catch
        {
            FunctionReference.Remove(reference);
            throw;
        }

        _mapTimers.Add(timer, reference);
        return timer;
    }

    private void ReleaseMapTimer(CSSTimer timer)
    {
        if (_mapTimers.Remove(timer, out int reference))
            FunctionReference.Remove(reference);
    }

    private void CancelMapTimer(CSSTimer timer)
    {
        if (!_mapTimers.ContainsKey(timer))
            return;

        timer.Kill();
        ReleaseMapTimer(timer);
    }

    private void CancelRoundEndStop()
    {
        if (_roundEndStop == null)
            return;

        CancelMapTimer(_roundEndStop);
        _roundEndStop = null;
    }

    private void CancelMapTimers()
    {
        CancelRoundEndStop();
        foreach (var timer in _mapTimers.Keys.ToArray())
            CancelMapTimer(timer);
    }
}
