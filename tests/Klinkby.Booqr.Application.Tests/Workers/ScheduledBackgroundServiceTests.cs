using Klinkby.Booqr.Application.Util;
using Klinkby.Booqr.Application.Workers;
using Klinkby.Booqr.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Klinkby.Booqr.Application.Tests.Workers;

public class ScheduledBackgroundServiceTests
{
    /// <summary>Concrete test double that records whether <see cref="ExecuteScheduledTaskAsync"/> was called.</summary>
    private sealed class TestScheduledService(
        TimeProvider timeProvider,
        IServiceProvider serviceProvider,
        CountdownEvent executed)
        : ScheduledBackgroundService(timeProvider, serviceProvider, NullLogger.Instance)
    {
        protected override TimeSpan TriggerTimeOfDay => TimeSpan.Zero;
        protected override string JobName => "test-job";

        protected override Task ExecuteScheduledTaskAsync(CancellationToken cancellation)
        {
            executed.Signal();
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task GIVEN_JobClaimed_WHEN_ScheduledTimeReached_THEN_TaskExecutes()
    {
        // arrange
        TimerAwareTimeProvider timeProvider = new();
        timeProvider.SetUtcNow(new DateTimeOffset(
            DateTime.UtcNow.Date.AddHours(23).AddMinutes(59).AddSeconds(55), TimeSpan.Zero));

        ServiceCollection services = new();
        Mock<IJobClaim> jobClaimMock = new();
        jobClaimMock
            .Setup(m => m.TryClaimAsync("test-job", It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true)
            .Verifiable(Times.Once);
        services.AddSingleton(jobClaimMock.Object);
        services.AddScoped<IBatchScope, TestBatchScope>();
        await using ServiceProvider serviceProvider = services.BuildServiceProvider();

        using CountdownEvent executed = new(1);
        using var sut = new TestScheduledService(timeProvider, serviceProvider, executed);

        // act
        await sut.StartAsync(CancellationToken.None);
        Assert.True(timeProvider.WaitForTimer(TimeSpan.FromSeconds(5)), "The service never awaited its schedule.");
        timeProvider.Advance(TimeSpan.FromSeconds(10));

        bool signaled = executed.Wait(TimeSpan.FromSeconds(5));
        await sut.StopAsync(CancellationToken.None);

        // assert
        Assert.True(signaled, "ExecuteScheduledTaskAsync should have been called when claim succeeds");
        jobClaimMock.Verify();
    }

    [Fact]
    public async Task GIVEN_JobAlreadyClaimed_WHEN_ScheduledTimeReached_THEN_TaskIsSkipped()
    {
        // arrange
        TimerAwareTimeProvider timeProvider = new();
        timeProvider.SetUtcNow(new DateTimeOffset(
            DateTime.UtcNow.Date.AddHours(23).AddMinutes(59).AddSeconds(55), TimeSpan.Zero));

        ServiceCollection services = new();
        Mock<IJobClaim> jobClaimMock = new();
        using CountdownEvent claimAttempted = new(1);
        jobClaimMock
            .Setup(m => m.TryClaimAsync("test-job", It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false)
            .Callback(() => claimAttempted.Signal())
            .Verifiable(Times.Once);
        services.AddSingleton(jobClaimMock.Object);
        services.AddScoped<IBatchScope, TestBatchScope>();
        await using ServiceProvider serviceProvider = services.BuildServiceProvider();

        using CountdownEvent executed = new(1);
        using var sut = new TestScheduledService(timeProvider, serviceProvider, executed);

        // act
        await sut.StartAsync(CancellationToken.None);
        Assert.True(timeProvider.WaitForTimer(TimeSpan.FromSeconds(5)), "The service never awaited its schedule.");
        timeProvider.Advance(TimeSpan.FromSeconds(10));

        bool claimed = claimAttempted.Wait(TimeSpan.FromSeconds(5));
        await sut.StopAsync(CancellationToken.None);

        // assert
        Assert.True(claimed, "TryClaimAsync should have been called");
        Assert.Equal(1, executed.CurrentCount); // countdown was never signaled
        jobClaimMock.Verify();
    }

    /// <summary>Concrete test double that runs on a Copenhagen-local schedule with the given time of day.</summary>
    private sealed class CopenhagenScheduledService(TimeProvider timeProvider, IServiceProvider serviceProvider, TimeSpan timeOfDay)
        : ScheduledBackgroundService(timeProvider, serviceProvider, NullLogger.Instance)
    {
        protected override TimeSpan TriggerTimeOfDay => timeOfDay;
        protected override TimeZoneInfo TriggerTimeZone => MailTime.Copenhagen;
        protected override string JobName => "test-job";

        protected override Task ExecuteScheduledTaskAsync(CancellationToken cancellation) => Task.CompletedTask;
    }

    [Fact]
    public void GIVEN_TriggerTimeInSpringForwardGap_WHEN_GetNext_THEN_ShiftedToFirstValidLocalTime()
    {
        // arrange: 2026-03-29 02:00 CET jumps to 03:00 CEST, so 02:30 local does not exist that day
        var now = new DateTime(2026, 3, 28, 12, 0, 0, DateTimeKind.Utc);
        using ServiceProvider serviceProvider = new ServiceCollection().BuildServiceProvider();
        using var sut = new CopenhagenScheduledService(new FakeTimeProvider(), serviceProvider, new TimeSpan(2, 30, 0));

        // act
        DateTime next = sut.GetNext(now);

        // assert: 03:30 CEST == 01:30 UTC
        Assert.Equal(new DateTime(2026, 3, 29, 1, 30, 0, DateTimeKind.Utc), next);
    }
}
