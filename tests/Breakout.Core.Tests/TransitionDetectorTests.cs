using Breakout.Core.Domain;
using Breakout.Core.Screening;

namespace Breakout.Core.Tests;

public class TransitionDetectorTests
{
    private static readonly Condition Cond = new() { Kind = ConditionKind.PeRatio, Operator = ComparisonOperator.LessThan, Threshold = 10 };

    private static EvaluationResult Result(bool matched, bool missing = false) =>
        new(matched, [new ConditionResult(Cond, matched, missing ? null : 5m, missing ? "P/E mangler" : null)]);

    [Theory]
    [InlineData(null, true, TransitionOutcome.NewMatch)]
    [InlineData(false, true, TransitionOutcome.NewMatch)]
    [InlineData(true, true, TransitionOutcome.Unchanged)]
    [InlineData(true, false, TransitionOutcome.Ended)]
    [InlineData(false, false, TransitionOutcome.Unchanged)]
    [InlineData(null, false, TransitionOutcome.Unchanged)]
    public void Detects_transitions(bool? previous, bool matched, TransitionOutcome expected) =>
        Assert.Equal(expected, TransitionDetector.Detect(previous, Result(matched)));

    [Fact]
    public void Missing_data_keeps_previous_state_so_gaps_do_not_cause_repeat_alerts()
    {
        Assert.Equal(TransitionOutcome.Skipped, TransitionDetector.Detect(true, Result(false, missing: true)));
    }

    [Fact]
    public void Repeated_runs_alert_once()
    {
        bool? state = null;
        var alerts = 0;
        foreach (var matched in new[] { true, true, true, false, true })
        {
            var outcome = TransitionDetector.Detect(state, Result(matched));
            if (outcome == TransitionOutcome.NewMatch) alerts++;
            state = matched;
        }
        Assert.Equal(2, alerts); // first match, and again after it stopped matching
    }
}
