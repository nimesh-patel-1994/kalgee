using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

using DotNet.Testcontainers.Builders;

using Kalgee.Application.Common;
using Kalgee.Infrastructure.Email;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kalgee.IntegrationTests.Auth;

/// <summary>The SMTP sender against the Mailpit image the development setup uses.</summary>
public sealed class SmtpEmailTests
{
    [Fact]
    [Trait("Scenario", "BE-010")]
    public async Task Send_ResetEmail_ArrivesInMailpitWithTheLink()
    {
        await using var mailpit = new ContainerBuilder("axllent/mailpit:v1.33.1")
            .WithPortBinding(1025, true)
            .WithPortBinding(8025, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(8025).ForPath("/api/v1/messages")))
            .Build();
        await mailpit.StartAsync();
        using var sender = new SmtpEmailSender(
            Options.Create(new EmailOptions { Host = mailpit.Hostname, Port = mailpit.GetMappedPublicPort(1025) }),
            new SavedServer(null),
            NullLogger<SmtpEmailSender>.Instance);
        await sender.StartAsync(CancellationToken.None);
        var link = new Uri("http://admin.test/reset-password?token=dummy-link-value-123456");

        await sender.SendAsync(new EmailMessage("asha.admin@example.test", "Asha <b>Admin</b>", EmailTemplate.PasswordReset, link), CancellationToken.None);

        using var http = new HttpClient { BaseAddress = new Uri($"http://{mailpit.Hostname}:{mailpit.GetMappedPublicPort(8025)}") };
        var message = await FirstMessageAsync(http);
        await sender.StopAsync(CancellationToken.None);
        Assert.Equal("Reset your Kalagee password", message.GetProperty("Subject").GetString());
        Assert.Equal("asha.admin@example.test", message.GetProperty("To")[0].GetProperty("Address").GetString());
        Assert.Contains(link.AbsoluteUri, message.GetProperty("Text").GetString(), StringComparison.Ordinal);
        var html = message.GetProperty("HTML").GetString()!;
        Assert.Contains(link.AbsoluteUri, html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>Admin</b>", html, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Batch", "WB-1.2.3")]
    [Trait("Scenario", "BE-T-087")]
    public async Task Send_WithSavedEmailSettings_UsesThemInsteadOfTheConfiguredServer()
    {
        await using var mailpit = new ContainerBuilder("axllent/mailpit:v1.33.1")
            .WithPortBinding(1025, true)
            .WithPortBinding(8025, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(8025).ForPath("/api/v1/messages")))
            .Build();
        await mailpit.StartAsync();
        // The configured host is empty, so only the saved server can deliver.
        using var sender = new SmtpEmailSender(
            Options.Create(new EmailOptions { Host = string.Empty }),
            new SavedServer(new SmtpSettings(mailpit.Hostname, mailpit.GetMappedPublicPort(1025), "saved@example.test")),
            NullLogger<SmtpEmailSender>.Instance);
        await sender.StartAsync(CancellationToken.None);

        await sender.SendAsync(
            new EmailMessage("asha.admin@example.test", "Asha Admin", EmailTemplate.PasswordReset, new Uri("http://admin.test/")),
            CancellationToken.None);

        using var http = new HttpClient { BaseAddress = new Uri($"http://{mailpit.Hostname}:{mailpit.GetMappedPublicPort(8025)}") };
        var message = await FirstMessageAsync(http);
        await sender.StopAsync(CancellationToken.None);
        Assert.Equal("saved@example.test", message.GetProperty("From").GetProperty("Address").GetString());
    }

    [Fact]
    [Trait("Scenario", "SEC-014")]
    public async Task Send_ToAServerThatNeverAnswers_TimesOutAndTheNextMessageIsStillTried()
    {
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        var port = ((IPEndPoint)silent.LocalEndpoint).Port;
        var logger = new FailureLogger();
        using var sender = new SmtpEmailSender(
            Options.Create(new EmailOptions { Host = "127.0.0.1", Port = port, SendTimeout = TimeSpan.FromMilliseconds(300) }),
            new SavedServer(null),
            logger);
        await sender.StartAsync(CancellationToken.None);
        var message = new EmailMessage("asha.admin@example.test", "Asha Admin", EmailTemplate.PasswordReset, new Uri("http://admin.test/"));

        await sender.SendAsync(message, CancellationToken.None);
        await sender.SendAsync(message, CancellationToken.None);

        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (logger.Messages.Count < 2)
        {
            await Task.Delay(50, limit.Token);
        }

        await sender.StopAsync(CancellationToken.None);
        Assert.All(logger.Messages, m => Assert.Contains("TimeoutException", m, StringComparison.Ordinal));
    }

    private sealed class FailureLogger : ILogger<SmtpEmailSender>
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Enqueue(formatter(state, exception));
    }

    private sealed class SavedServer(SmtpSettings? settings) : ISavedSmtpSettings
    {
        public Task<SmtpSettings?> FindAsync(CancellationToken cancellationToken) => Task.FromResult(settings);
    }

    private static async Task<JsonElement> FirstMessageAsync(HttpClient http)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (true)
        {
            var list = JsonElement.Parse(await http.GetStringAsync("/api/v1/messages", timeout.Token));
            if (list.GetProperty("messages").GetArrayLength() > 0)
            {
                var id = list.GetProperty("messages")[0].GetProperty("ID").GetString();
                return JsonElement.Parse(await http.GetStringAsync($"/api/v1/message/{id}", timeout.Token));
            }

            await Task.Delay(200, timeout.Token);
        }
    }
}
