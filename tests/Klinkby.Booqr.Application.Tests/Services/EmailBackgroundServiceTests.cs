using System.Threading.Channels;
using Klinkby.Booqr.Application.Services;
using Klinkby.Booqr.Core;
using Klinkby.Booqr.Core.Exceptions;

namespace Klinkby.Booqr.Application.Tests.Services;

public class EmailBackgroundServiceTests
{
    [Theory]
    [AutoData]
    public async Task GIVEN_ChannelWithMessage_WHEN_Started_THEN_CallsMailClientSend(Message message)
    {
        // Arrange
        var channel = Channel.CreateUnbounded<Message>();
        var mailClientMock = new Mock<IMailClient>(MockBehavior.Strict);
        mailClientMock
            .Setup(m => m.Send(message, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        using var sut = new EmailBackgroundService(
            channel.Reader,
            mailClientMock.Object,
            NullLogger<EmailBackgroundService>.Instance);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        // Act
        await sut.StartAsync(cts.Token);
        await channel.Writer.WriteAsync(message, cts.Token);
        channel.Writer.Complete();

        // Assert
        await Task.Delay(100, cts.Token); // Allow background processing
        mailClientMock.Verify(m => m.Send(message, It.IsAny<CancellationToken>()), Times.Once);
        await sut.StopAsync(CancellationToken.None);
    }

    [Theory]
    [AutoData]
    public async Task GIVEN_MailClientThrows_WHEN_Processing_THEN_FailureIsSwallowedAndNextMessageSent(
        Message failing,
        Message next)
    {
        // Arrange
        var channel = Channel.CreateUnbounded<Message>();
        using var sent = new CountdownEvent(2);
        var mailClientMock = new Mock<IMailClient>(MockBehavior.Strict);
        mailClientMock
            .Setup(m => m.Send(failing, It.IsAny<CancellationToken>()))
            .Callback(() => sent.Signal())
            .ThrowsAsync(new MailClientException("smtp unavailable"));
        mailClientMock
            .Setup(m => m.Send(next, It.IsAny<CancellationToken>()))
            .Callback(() => sent.Signal())
            .Returns(Task.CompletedTask);

        using var sut = new EmailBackgroundService(
            channel.Reader,
            mailClientMock.Object,
            NullLogger<EmailBackgroundService>.Instance);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        // Act
        await sut.StartAsync(cts.Token);
        await channel.Writer.WriteAsync(failing, cts.Token);
        await channel.Writer.WriteAsync(next, cts.Token);
        channel.Writer.Complete();

        // Assert
        Assert.True(sent.Wait(TimeSpan.FromSeconds(5)), "Both messages should have been attempted.");
        await sut.StopAsync(CancellationToken.None);
        mailClientMock.Verify(m => m.Send(failing, It.IsAny<CancellationToken>()), Times.Once);
        mailClientMock.Verify(m => m.Send(next, It.IsAny<CancellationToken>()), Times.Once);
    }
}
