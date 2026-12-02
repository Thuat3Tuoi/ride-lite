using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Payment.Infrastructure.Services.Email;
using Xunit;

namespace Payment.Integration.Tests.Infrastructure;

public sealed class SmtpEmailSenderTests
{
    [Fact]
    public async Task RejectedRecipient_LogsErrorTypeWithoutRecipientOrServerReply()
    {
        const string email = "smtp-test-recipient@example.test";
        const string token = "synthetic-bearer-test-marker";
        const string card = "4111111111111111";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var smtp = new TcpListener(IPAddress.Loopback, 0);
        smtp.Start();
        var reply = $"550 {email} {token} {card}";
        var server = RejectRecipientAsync(smtp, reply, timeout.Token);

        var logger = new CapturingLogger();
        var options = Options.Create(new SmtpOptions { Host = "127.0.0.1", Port = ((IPEndPoint)smtp.LocalEndpoint).Port });
        var sender = new SmtpEmailSender(options, logger);

        Assert.False(await sender.TrySendWelcomeEmailAsync(email, "Test rider", timeout.Token));
        var log = Assert.Single(logger.Errors);
        Assert.Contains("SmtpCommandException", log);
        Assert.DoesNotContain(email, log);
        Assert.DoesNotContain(token, log);
        Assert.DoesNotContain(card, log);
        await server;
    }

    private static async Task RejectRecipientAsync(TcpListener smtp, string reply, CancellationToken cancellationToken)
    {
        using var client = await smtp.AcceptTcpClientAsync(cancellationToken);
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream);
        using var writer = new StreamWriter(stream) { AutoFlush = true, NewLine = "\r\n" };

        await writer.WriteLineAsync("220 localhost");
        Assert.StartsWith("EHLO ", await reader.ReadLineAsync(cancellationToken));
        await writer.WriteLineAsync("250 localhost");
        Assert.StartsWith("MAIL FROM:", await reader.ReadLineAsync(cancellationToken));
        await writer.WriteLineAsync("250 OK");
        Assert.StartsWith("RCPT TO:", await reader.ReadLineAsync(cancellationToken));
        await writer.WriteLineAsync(reply);

        while (await reader.ReadLineAsync(cancellationToken) is { } command)
        {
            if (command == "QUIT")
            {
                await writer.WriteLineAsync("221 Bye");
                return;
            }

            await writer.WriteLineAsync("250 OK");
        }
    }

    private sealed class CapturingLogger : ILogger<SmtpEmailSender>
    {
        public List<string> Errors { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
            {
                Errors.Add(formatter(state, exception) + exception);
            }
        }
    }
}
