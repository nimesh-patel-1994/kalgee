using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Common;
using Kalgee.Application.Notifications;
using Kalgee.Domain.Notifications;
using Kalgee.Infrastructure.Email.Templates;
using Kalgee.Infrastructure.Jobs;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Subscriptions;

/// <summary>Notifications, email preferences and the reminder job (TS-009 steps 5 and 6, REQ-009, REQ-123).</summary>
[Trait("Batch", "WB-1.2.2")]
public sealed class NotificationTests : SubscriptionTestBase
{
    private const string Notifications = "/v1/notifications";
    private const string Preferences = "/v1/me/notification-preferences";

    /// <summary>A monthly period from this day ends in 3 days.</summary>
    private const string EndsInThreeDays = "2026-10-19";

    public NotificationTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-081")]
    public async Task SubscriptionEndingInThreeDays_RemindsTheAdminOnce_InAppAndByEmail()
    {
        await AssignAsync(CompanyA, EndsInThreeDays);

        await RunReminderJobAsync();
        await RunReminderJobAsync();

        var admin = await AsAsync(AshaId);
        var item = Assert.Single(await ItemsAsync(admin));
        Assert.Equal("subscription-expiring", Text(item, "type"));
        Assert.Equal("Your subscription ends in 3 days", Text(item, "title"));
        Assert.Contains("18 November 2026", Text(item, "body"), StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("readAt").ValueKind);
        var email = Assert.Single(Reminders());
        Assert.Equal((EmailA, Text(item, "title"), Text(item, "body")), (email.To, email.Subject, email.Text));
        var content = EmailTemplates.Render(email);
        Assert.Equal(Text(item, "title"), content.Subject);
        Assert.Contains(Text(item, "body"), content.Text, StringComparison.Ordinal);

        // The next reminder is the one a day before; the day between is silent.
        SetDay(1);
        await RunReminderJobAsync();
        Assert.Single(Reminders());
        SetDay(2);
        await RunReminderJobAsync();
        Assert.Equal(2, Reminders().Count);
        Assert.Equal(2, (await ItemsAsync(await AsAsync(AshaId))).Count);
    }

    [Fact]
    [Trait("Scenario", "BE-T-081")]
    public async Task EmailSwitchedOff_LeavesTheInAppNotificationOnly()
    {
        await AssignAsync(CompanyA, EndsInThreeDays);
        var admin = await AsAsync(AshaId);
        var saved = await ExpectAsync(
            admin.PutAsJsonAsync(Preferences, new { preferences = new[] { new { type = "subscription-expiring", email = false } } }),
            HttpStatusCode.OK);
        Assert.Equal(
            [("subscription-expiring", false), ("subscription-expired", true), ("payment-received", true), ("approval-requested", true), ("approval-decided", false), ("stock-alerts", true)],
            saved.GetProperty("preferences").EnumerateArray().Select(p => (Text(p, "type"), p.GetProperty("email").GetBoolean())));

        await RunReminderJobAsync();

        Assert.Single(await ItemsAsync(admin));
        Assert.Empty(Reminders());
    }

    [Fact]
    [Trait("Scenario", "BE-T-128")]
    public async Task OwnNotificationsAreRead_AndAnotherUsersAreNotFound()
    {
        await AssignAsync(CompanyA, EndsInThreeDays);
        await AssignAsync(CompanyB, EndsInThreeDays);
        await RunReminderJobAsync();
        var asha = await AsAsync(AshaId);
        var chitra = await AsAsync(ChitraId);
        var mine = Assert.Single(await ItemsAsync(asha)).GetProperty("id").GetGuid();
        var theirs = Assert.Single(await ItemsAsync(chitra)).GetProperty("id").GetGuid();
        Assert.Equal(1, await UnreadAsync(asha));

        await ExpectProblemAsync(asha.PostAsync($"{Notifications}/{theirs}/read", null), 404, "not-found");
        await ExpectAsync(asha.PostAsync($"{Notifications}/{mine}/read", null), HttpStatusCode.NoContent);
        await ExpectAsync(asha.PostAsync($"{Notifications}/{mine}/read", null), HttpStatusCode.NoContent);

        Assert.Equal(0, await UnreadAsync(asha));
        Assert.Empty(await ItemsAsync(asha, "?unreadOnly=true"));
        Assert.Equal(JsonValueKind.String, Assert.Single(await ItemsAsync(asha)).GetProperty("readAt").ValueKind);
        Assert.Equal(1, await UnreadAsync(chitra));
        await ExpectAsync(chitra.PostAsync($"{Notifications}/read-all", null), HttpStatusCode.NoContent);
        Assert.Equal(0, await UnreadAsync(chitra));
        await ExpectProblemAsync(asha.GetAsync($"{Notifications}?from=2024-01-01T00:00:00Z"), 400, "validation-failed");
        await ExpectProblemAsync(
            asha.PutAsJsonAsync(Preferences, new { preferences = new[] { new { type = "payment-received", email = false }, new { type = "payment-received", email = true } } }),
            400,
            "validation-failed");
    }

    [Fact]
    [Trait("Scenario", "BE-T-128")]
    public async Task SuperAdminHasNone_AndALoginAsTokenChangesNothing()
    {
        await AssignAsync(CompanyA, EndsInThreeDays);
        await RunReminderJobAsync();
        var id = Assert.Single(await ItemsAsync(await AsAsync(AshaId))).GetProperty("id").GetGuid();
        var platform = await AsAsync(SuperAdminId);
        var (impersonating, _) = await LoginAsAsync(platform, CompanyA);
        using var actingAs = impersonating;

        foreach (var client in new[] { platform, actingAs })
        {
            Assert.Empty(await ItemsAsync(client));
            Assert.Equal(0, await UnreadAsync(client));
        }

        await ExpectProblemAsync(actingAs.PostAsync($"{Notifications}/{id}/read", null), 403, "forbidden");
        await ExpectProblemAsync(actingAs.PostAsync($"{Notifications}/read-all", null), 403, "forbidden");
        await ExpectProblemAsync(actingAs.GetAsync(Preferences), 403, "forbidden");
        await ExpectProblemAsync(platform.PostAsync($"{Notifications}/{id}/read", null), 404, "not-found");
        await ExpectProblemAsync(platform.PutAsJsonAsync(Preferences, new { preferences = Array.Empty<object>() }), 403, "forbidden");
        Assert.Equal(1, await UnreadAsync(await AsAsync(AshaId)));
    }

    [Fact]
    [Trait("Scenario", "BE-T-081")]
    public async Task ExpiryNotifiesTheAdmin_AndPaymentReceivedJoinsTheCallersSave()
    {
        var platform = await AsAsync(SuperAdminId);
        await ApplyAsync(platform, CompanyA, "assign", await CreatePlanAsync(platform, "Starter", Cycle(graceDays: 0)), startDate: "2026-10-16");
        SetDay(1);

        await RunExpiryJobAsync();

        Assert.Equal(NotificationType.SubscriptionExpired, Assert.Single(await RowsAsync(CompanyA)).Type);
        Assert.Single(Factory.Emails.Sent, m => m.Template == EmailTemplate.Notification && m.To == EmailA);

        var payment = Guid.NewGuid();
        for (var i = 0; i < 2; i++)
        {
            await InScopeAsync(async services =>
            {
                var notifications = services.GetRequiredService<INotificationService>();
                var emails = await notifications.NotifyAsync(
                    await notifications.CompanyAdminsAsync(CompanyA, CancellationToken.None),
                    NotificationTemplates.PaymentReceived(payment, 499, "KLG/26-27/0001"),
                    CancellationToken.None);
                await services.GetRequiredService<TestDbContext>().SaveChangesAsync();
                await notifications.SendEmailsAsync(emails, CancellationToken.None);
                return emails.Count;
            });
        }

        Assert.Equal(2, (await RowsAsync(CompanyA)).Count);
        Assert.Single(Factory.Emails.Sent, m => m.Text == "We received INR 499.00 for invoice KLG/26-27/0001.");
    }

    private async Task AssignAsync(Guid companyId, string startDate)
    {
        var platform = await AsAsync(SuperAdminId);
        await ApplyAsync(platform, companyId, "assign", await CreatePlanAsync(platform, $"Plan {companyId:N}"), startDate: startDate);
    }

    private async Task RunReminderJobAsync()
    {
        Assert.True(await Factory.Services.GetRequiredService<JobRunner>().RunAsync(SubscriptionReminderJob.JobName, CancellationToken.None));
        Assert.True((await JobRunsAsync())[^1].Succeeded);
    }

    private List<EmailMessage> Reminders() => [.. Factory.Emails.Sent.Where(m => m.Template == EmailTemplate.Notification && m.To == EmailA)];

    private static async Task<List<JsonElement>> ItemsAsync(HttpClient client, string query = "") =>
        [.. (await ExpectAsync(client.GetAsync(Notifications + query), HttpStatusCode.OK)).GetProperty("items").EnumerateArray()];

    private static async Task<int> UnreadAsync(HttpClient client) =>
        (await ExpectAsync(client.GetAsync($"{Notifications}/unread-count"), HttpStatusCode.OK)).GetProperty("unread").GetInt32();

    private Task<List<Notification>> RowsAsync(Guid companyId) => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().Notifications.IgnoreQueryFilters().AsNoTracking()
            .Where(n => n.CompanyId == companyId).ToListAsync());
}
