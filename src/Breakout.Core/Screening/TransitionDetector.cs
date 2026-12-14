namespace Breakout.Core.Screening;

public enum TransitionOutcome
{
    /// <summary>Nothing to do: state unchanged.</summary>
    Unchanged,
    /// <summary>Went from not matching (or never seen) to matching. This is the "breakout" that triggers an alert.</summary>
    NewMatch,
    /// <summary>Stopped matching. Recorded so a later match alerts again, but no alert is sent.</summary>
    Ended,
    /// <summary>Data was missing. Keep the previous state so a data gap does not cause a repeat alert later.</summary>
    Skipped,
}

public static class TransitionDetector
{
    /// <param name="previous">Previous stored state, or null if the pair was never evaluated.</param>
    public static TransitionOutcome Detect(bool? previous, EvaluationResult current)
    {
        if (current.HasMissingData) return TransitionOutcome.Skipped;
        return (previous, current.Matched) switch
        {
            (true, true) => TransitionOutcome.Unchanged,
            (_, true) => TransitionOutcome.NewMatch,
            (true, false) => TransitionOutcome.Ended,
            _ => TransitionOutcome.Unchanged,
        };
    }
}
