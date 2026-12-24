using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TestCRM.Web.Data;
using TestCRM.Web.Services;

namespace TestCRM.Tests;

public class OutboxTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    [Fact]
    public async Task Booking_survives_external_system_failure_and_webhook_is_retried()
    {
        var calendar = await database.CreateCalendarAsync(capacity: 1);
        var client = await database.CreateUserAsync();
        Assert.Equal(BookingResult.Booked, await database.BookAsync(calendar, TestTime.Tomorrow10, client));
        // Отказ в записи webhook не создаёт.
        await database.BookAsync(calendar, TestTime.Tomorrow10, await database.CreateUserAsync());

        var now = TestTime.Clock.UtcNow;
        await SendAsync(now, HttpStatusCode.ServiceUnavailable);

        var message = await GetSingleMessageAsync(calendar);
        Assert.Null(message.SentAt);
        Assert.Equal(1, message.Attempts);
        Assert.Equal(now.AddSeconds(5), message.NextAttemptAt);
        Assert.Single(await database.GetActiveBookingsAsync(calendar));

        // Раньше срока повтора нет, а в срок сообщение доставляется.
        Assert.Equal(0, await SendAsync(now.AddSeconds(4), HttpStatusCode.OK));
        Assert.Equal(1, await SendAsync(now.AddSeconds(5), HttpStatusCode.OK));

        message = await GetSingleMessageAsync(calendar);
        Assert.NotNull(message.SentAt);
        Assert.Null(message.LastError);

        // Доставленное больше не отправляется.
        Assert.Equal(0, await SendAsync(now.AddHours(1), HttpStatusCode.OK));
    }

    /// <summary>Возвращает число запросов, дошедших до внешней системы.</summary>
    private async Task<int> SendAsync(DateTime now, HttpStatusCode response)
    {
        await using var db = database.CreateContext();
        var externalSystem = new FakeExternalSystem(response);
        var sender = new OutboxSender(db, new HttpClient(externalSystem), TestTime.CreateClock(now),
            Options.Create(new WebhookOptions { Url = "http://external/webhook" }), NullLogger<OutboxSender>.Instance);
        await sender.SendDueAsync();
        return externalSystem.Requests;
    }

    private async Task<OutboxMessage> GetSingleMessageAsync(int calendar)
    {
        await using var db = database.CreateContext();
        return await db.OutboxMessages.SingleAsync(m => m.Booking.Slot.CalendarId == calendar);
    }

    private class FakeExternalSystem(HttpStatusCode response) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(response));
        }
    }
}
