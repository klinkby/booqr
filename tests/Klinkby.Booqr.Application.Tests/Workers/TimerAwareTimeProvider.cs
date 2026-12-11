using Microsoft.Extensions.Time.Testing;

namespace Klinkby.Booqr.Application.Tests.Workers;

/// <summary>
///     A <see cref="FakeTimeProvider" /> that records when a timer is created, so a test can wait until a
///     background service is actually awaiting <c>Task.Delay(…, timeProvider)</c> before advancing time.
///     Advancing earlier (e.g. after a fixed real-time sleep) races the service: it then computes its delay
///     from the already-advanced clock and schedules the next day instead.
/// </summary>
internal sealed class TimerAwareTimeProvider : FakeTimeProvider
{
    private int _timersCreated;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ITimer timer = base.CreateTimer(callback, state, dueTime, period);
        Interlocked.Increment(ref _timersCreated);
        return timer;
    }

    /// <summary>Blocks until at least one timer has been created, or the timeout elapses.</summary>
    public bool WaitForTimer(TimeSpan timeout) =>
        SpinWait.SpinUntil(() => Volatile.Read(ref _timersCreated) > 0, timeout);
}
