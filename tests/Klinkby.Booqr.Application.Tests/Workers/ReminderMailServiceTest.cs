using System.Collections.Concurrent;
using Klinkby.Booqr.Application.Util;
using Klinkby.Booqr.Application.Workers;
using Klinkby.Booqr.Core;
using Klinkby.Booqr.Core.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Klinkby.Booqr.Application.Tests.Workers;

public class ReminderMailServiceTest
{
    [Theory]
    [AutoData]
    public async Task GIVEN_BookingDetails_WHEN_CronTriggers_THEN_MailIsSent(BookingDetails[] bookingDetails)
    {
        // arrange
        TimerAwareTimeProvider timeProvider = new();
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        ServiceCollection services = CreateServiceCollection();
        using CountdownEvent cde = new(bookingDetails.Length);
        ConcurrentQueue<Message> sent = new();

        Mock<IMailClient> mailClientMock = new();
        mailClientMock
            .Setup(m => m.Send(It.IsAny<Message>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask)
            .Callback<Message, CancellationToken>((message, _) =>
            {
                sent.Enqueue(message);
                cde.Signal();
            })
            .Verifiable(Times.Exactly(bookingDetails.Length));
        services.AddSingleton(mailClientMock.Object);

        Mock<IBookingDetailsRepository> repoMock = new();
        repoMock
            .Setup(m => m.GetRange(It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                It.IsAny<IPageQuery>(), It.IsAny<CancellationToken>()))
            .Returns(() => bookingDetails.ToAsyncEnumerable())
            .Verifiable(Times.Once);
        services.AddSingleton(repoMock.Object);

        Dictionary<int, string> tenantNames = bookingDetails
            .Select(b => b.TenantId)
            .Distinct()
            .ToDictionary(id => id, id => $"Tenant {id}");
        Dictionary<int, TenantMailInfo> tenants = ToMailInfo(tenantNames);
        Mock<ITenantNameRepository> tenantNameMock = new();
        tenantNameMock
            .Setup(m => m.GetMailInfo(It.IsAny<CancellationToken>()))
            .ReturnsAsync(tenants);
        services.AddSingleton(tenantNameMock.Object);
        await using ServiceProvider serviceProvider = services.BuildServiceProvider();
        var settings = new ReminderMailSettings
        {
            // Give the background service ample time to start before the scheduled trigger
            // A larger offset improves stability on slower CI agents
            TimeOfDay = TimeZoneInfo.ConvertTimeFromUtc(now + TimeSpan.FromSeconds(5), MailTime.Copenhagen).TimeOfDay
        };

        // act
        using var sut = new ReminderMailService(
            timeProvider,
            serviceProvider,
            Options.Create(settings),
            TestHelpers.TenantLinks,
            NullLogger<ReminderMailService>.Instance);
        await sut.StartAsync(CancellationToken.None);
        Assert.True(timeProvider.WaitForTimer(TimeSpan.FromSeconds(5)), "The service never awaited its schedule.");
        timeProvider.Advance(TimeSpan.FromSeconds(5));
        cde.Wait(TimeSpan.FromSeconds(20));
        await sut.StopAsync(CancellationToken.None);

        // assert
        mailClientMock.Verify();
        repoMock.Verify();
        Assert.All(bookingDetails, booking =>
        {
            TenantMailInfo tenant = tenants[booking.TenantId];
            Assert.Contains(sent, m => string.Equals(m.To, booking.CustomerEmail, StringComparison.Ordinal)
                                       && m.Body.Contains(tenant.DisplayName, StringComparison.InvariantCulture)
                                       && m.Body.Contains($"https://{tenant.Slug}.{TestHelpers.BaseDomain}/", StringComparison.InvariantCulture));
        });
    }

    private static ServiceCollection CreateServiceCollection()
    {
        ServiceCollection services = new();
        services.AddSingleton<ILogger<GetBookingDetailsCommand>>(NullLogger<GetBookingDetailsCommand>.Instance);
        services.AddTransient<GetBookingDetailsCommand>();

        Mock<IJobClaim> jobClaimMock = new();
        jobClaimMock
            .Setup(m => m.TryClaimAsync(It.IsAny<string>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        services.AddSingleton(jobClaimMock.Object);
        services.AddScoped<IBatchScope, TestBatchScope>();

        return services;
    }

    [Theory]
    [InlineData(-1.0, 1.0)]
    [InlineData(0.0, 24.0)]
    [InlineData(1.0, 23.0)]
    public void GIVEN_GetNext_WHEN_Offset_THEN_NextDay(int offset, int expectedHours)
    {
        // arrange
        FakeTimeProvider timeProvider = TestHelpers.TimeProvider;
        timeProvider.Advance(TimeSpan.FromHours(12));
        // trigger time is Danish local time: use the current Danish time of day
        TimeSpan timeOfDay = TimeZoneInfo.ConvertTimeFromUtc(timeProvider.GetUtcNow().UtcDateTime, MailTime.Copenhagen).TimeOfDay;
        DateTime now = timeProvider.GetUtcNow().UtcDateTime.AddHours(offset);
        var settings = new ReminderMailSettings { TimeOfDay = timeOfDay };
        ServiceCollection services = CreateServiceCollection();
        using ServiceProvider serviceProvider = services.BuildServiceProvider();

        // act
        using var sut = new ReminderMailService(
            timeProvider,
            serviceProvider,
            Options.Create(settings),
            TestHelpers.TenantLinks,
            NullLogger<ReminderMailService>.Instance);


        DateTime next = sut.GetNext(now);

        // assert
        Assert.Equal(expectedHours, (next - now).TotalHours);
    }

    [Theory]
    [InlineData("2026-01-15T10:00:00", "2026-01-15T17:00:00")] // CET: 18:00 DK = 17:00 UTC
    [InlineData("2026-07-15T10:00:00", "2026-07-15T16:00:00")] // CEST: 18:00 DK = 16:00 UTC
    [InlineData("2026-07-15T16:00:00", "2026-07-16T16:00:00")] // exactly at trigger -> next day
    public void GIVEN_DefaultSettings_WHEN_GetNext_THEN_18DanishTimeInUtc(string nowStr, string expectedStr)
    {
        var now = DateTime.SpecifyKind(DateTime.Parse(nowStr, System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc);
        using ServiceProvider serviceProvider = CreateServiceCollection().BuildServiceProvider();
        using var sut = new ReminderMailService(
            TestHelpers.TimeProvider,
            serviceProvider,
            Options.Create(new ReminderMailSettings()),
            TestHelpers.TenantLinks,
            NullLogger<ReminderMailService>.Instance);

        Assert.Equal(DateTime.Parse(expectedStr, System.Globalization.CultureInfo.InvariantCulture), sut.GetNext(now));
    }

    [Fact]
    public async Task GIVEN_NoBookings_WHEN_CronTriggers_THEN_NoMailIsSent()
    {
        // arrange
        TaskCompletionSource fetched = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Mock<IBookingDetailsRepository> repoMock = CreateBookingRepository(
            () => YieldThenSignal(Array.Empty<BookingDetails>(), fetched));
        Mock<IMailClient> mailClientMock = new();
        await using ServiceProvider serviceProvider = CreateProvider(
            repoMock.Object, mailClientMock.Object, new Dictionary<int, string>());

        // act
        await RunScheduledOnceAsync(serviceProvider, fetched.Task, CancellationToken.None);

        // assert
        repoMock.Verify(m => m.GetRange(It.IsAny<DateTime>(), It.IsAny<DateTime>(),
            It.IsAny<IPageQuery>(), It.IsAny<CancellationToken>()), Times.Once);
        mailClientMock.Verify(m => m.Send(It.IsAny<Message>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [AutoData]
    public async Task GIVEN_CancellationRequestedAfterFirstMail_WHEN_CronTriggers_THEN_RemainingRemindersAreNotSent(
        BookingDetails first,
        BookingDetails second,
        string tenantName)
    {
        // arrange
        BookingDetails[] bookings = [first with { TenantId = 1 }, second with { TenantId = 1 }];
        using CancellationTokenSource cts = new();
        TaskCompletionSource sent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Mock<IBookingDetailsRepository> repoMock = CreateBookingRepository(() => bookings.ToAsyncEnumerable());
        Mock<IMailClient> mailClientMock = new();
        mailClientMock
            .Setup(m => m.Send(It.IsAny<Message>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask)
            .Callback<Message, CancellationToken>((_, _) =>
            {
                cts.Cancel();
                sent.TrySetResult();
            });
        await using ServiceProvider serviceProvider = CreateProvider(
            repoMock.Object, mailClientMock.Object, new Dictionary<int, string> { [1] = tenantName });

        // act
        await RunScheduledOnceAsync(serviceProvider, sent.Task, cts.Token);

        // assert
        mailClientMock.Verify(m => m.Send(It.IsAny<Message>(), It.IsAny<CancellationToken>()), Times.Once);
        mailClientMock.Verify(m => m.Send(It.Is<Message>(msg => msg.To == second.CustomerEmail),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [AutoData]
    public async Task GIVEN_BookingOfUnknownTenant_WHEN_CronTriggers_THEN_ReminderIsSkippedAndNextIsSent(
        BookingDetails orphan,
        BookingDetails known,
        string tenantName)
    {
        // arrange
        BookingDetails[] bookings = [orphan with { TenantId = 2 }, known with { TenantId = 1 }];
        TaskCompletionSource sent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Mock<IBookingDetailsRepository> repoMock = CreateBookingRepository(() => bookings.ToAsyncEnumerable());
        Mock<IMailClient> mailClientMock = new();
        mailClientMock
            .Setup(m => m.Send(It.Is<Message>(msg => msg.To == known.CustomerEmail), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask)
            .Callback<Message, CancellationToken>((_, _) => sent.TrySetResult());
        await using ServiceProvider serviceProvider = CreateProvider(
            repoMock.Object, mailClientMock.Object, new Dictionary<int, string> { [1] = tenantName });

        // act
        await RunScheduledOnceAsync(serviceProvider, sent.Task, CancellationToken.None);

        // assert
        mailClientMock.Verify(m => m.Send(It.Is<Message>(msg => msg.To == known.CustomerEmail),
            It.IsAny<CancellationToken>()), Times.Once);
        mailClientMock.Verify(m => m.Send(It.Is<Message>(msg => msg.To == orphan.CustomerEmail),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [AutoData]
    public async Task GIVEN_MailClientThrows_WHEN_CronTriggers_THEN_FailureIsSwallowedAndNextMailIsSent(
        BookingDetails failing,
        BookingDetails next,
        string tenantName)
    {
        // arrange
        BookingDetails[] bookings = [failing with { TenantId = 1 }, next with { TenantId = 1 }];
        TaskCompletionSource sent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Mock<IBookingDetailsRepository> repoMock = CreateBookingRepository(() => bookings.ToAsyncEnumerable());
        Mock<IMailClient> mailClientMock = new();
        mailClientMock
            .Setup(m => m.Send(It.Is<Message>(msg => msg.To == failing.CustomerEmail), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MailClientException("smtp unavailable"));
        mailClientMock
            .Setup(m => m.Send(It.Is<Message>(msg => msg.To == next.CustomerEmail), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask)
            .Callback<Message, CancellationToken>((_, _) => sent.TrySetResult());
        await using ServiceProvider serviceProvider = CreateProvider(
            repoMock.Object, mailClientMock.Object, new Dictionary<int, string> { [1] = tenantName });

        // act
        await RunScheduledOnceAsync(serviceProvider, sent.Task, CancellationToken.None);

        // assert
        mailClientMock.Verify(m => m.Send(It.Is<Message>(msg => msg.To == failing.CustomerEmail),
            It.IsAny<CancellationToken>()), Times.Once);
        mailClientMock.Verify(m => m.Send(It.Is<Message>(msg => msg.To == next.CustomerEmail),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    private static Mock<IBookingDetailsRepository> CreateBookingRepository(
        Func<IAsyncEnumerable<BookingDetails>> bookings)
    {
        Mock<IBookingDetailsRepository> repoMock = new();
        repoMock
            .Setup(m => m.GetRange(It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                It.IsAny<IPageQuery>(), It.IsAny<CancellationToken>()))
            .Returns(bookings);
        return repoMock;
    }

    private static Dictionary<int, TenantMailInfo> ToMailInfo(IReadOnlyDictionary<int, string> tenantNames) =>
        tenantNames.ToDictionary(
            pair => pair.Key,
            pair => new TenantMailInfo(pair.Key, pair.Value, $"tenant-{pair.Key}"));

    private static ServiceProvider CreateProvider(
        IBookingDetailsRepository bookingRepository,
        IMailClient mailClient,
        IReadOnlyDictionary<int, string> tenantNames)
    {
        Mock<ITenantNameRepository> tenantNameMock = new();
        tenantNameMock
            .Setup(m => m.GetMailInfo(It.IsAny<CancellationToken>()))
            .ReturnsAsync(ToMailInfo(tenantNames));

        ServiceCollection services = CreateServiceCollection();
        services.AddSingleton(bookingRepository);
        services.AddSingleton(mailClient);
        services.AddSingleton(tenantNameMock.Object);
        return services.BuildServiceProvider();
    }

    /// <summary>Starts the service, fires its one scheduled trigger, waits for <paramref name="processed"/>, then stops.</summary>
    private static async Task RunScheduledOnceAsync(ServiceProvider serviceProvider, Task processed,
        CancellationToken startToken)
    {
        TimerAwareTimeProvider timeProvider = new();
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        var settings = new ReminderMailSettings
        {
            TimeOfDay = TimeZoneInfo.ConvertTimeFromUtc(now + TimeSpan.FromSeconds(5), MailTime.Copenhagen).TimeOfDay
        };
        using var sut = new ReminderMailService(
            timeProvider,
            serviceProvider,
            Options.Create(settings),
            TestHelpers.TenantLinks,
            NullLogger<ReminderMailService>.Instance);

        await sut.StartAsync(startToken);
        Assert.True(timeProvider.WaitForTimer(TimeSpan.FromSeconds(5)), "The service never awaited its schedule.");
        timeProvider.Advance(TimeSpan.FromSeconds(5));
        await processed.WaitAsync(TimeSpan.FromSeconds(20), CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);
    }

    private static async IAsyncEnumerable<BookingDetails> YieldThenSignal(
        IEnumerable<BookingDetails> items,
        TaskCompletionSource signal)
    {
        foreach (BookingDetails item in items)
        {
            yield return item;
        }

        await Task.Yield();
        signal.TrySetResult();
    }
}
