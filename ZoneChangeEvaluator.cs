namespace BeaconBleWindows;

/// <summary>Same streak logic as findy-fe beaconLogic.evaluateZoneChange.</summary>
internal sealed class ZoneChangeEvaluator
{
    private const int DefaultRequiredStreak = 2;

    private readonly int _requiredStreak;
    private int? _lastSentGridId;
    private int? _pendingGridId;
    private int _streak;

    internal ZoneChangeEvaluator(int requiredStreak = DefaultRequiredStreak)
    {
        _requiredStreak = requiredStreak;
    }

    internal int? ConfirmedZone => _lastSentGridId;

    /// <summary>True when candidate zone was confirmed this call (equivalent to shouldSend).</summary>
    internal bool JustConfirmed { get; private set; }

    internal void Evaluate(int? candidateGridId)
    {
        JustConfirmed = false;

        int streakIn = _pendingGridId == candidateGridId ? _streak : 0;
        var (shouldSend, nextStreak) = EvaluateZoneChange(
            _lastSentGridId,
            candidateGridId,
            streakIn,
            _requiredStreak);

        _pendingGridId = candidateGridId;
        _streak = nextStreak;

        if (!shouldSend || candidateGridId is null)
        {
            return;
        }

        _lastSentGridId = candidateGridId;
        _pendingGridId = null;
        _streak = 0;
        JustConfirmed = true;
    }

    internal static (bool ShouldSend, int Streak) EvaluateZoneChange(
        int? lastSentGridId,
        int? candidateGridId,
        int streak,
        int requiredStreak)
    {
        if (candidateGridId is null)
        {
            return (false, 0);
        }

        if (lastSentGridId == candidateGridId)
        {
            return (false, 0);
        }

        int nextStreak = streak + 1;
        if (nextStreak < requiredStreak)
        {
            return (false, nextStreak);
        }

        return (true, 0);
    }
}
