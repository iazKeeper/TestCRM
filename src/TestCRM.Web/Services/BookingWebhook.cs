using System.Text.Encodings.Web;
using System.Text.Json;
using TestCRM.Web.Data;

namespace TestCRM.Web.Services;

/// <summary>Формат webhook о созданной записи.</summary>
public static class BookingWebhook
{
    public const string EventIdHeader = "X-Event-Id";

    // Кириллица в JSON остаётся читаемой, а не превращается в \u0418...
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true
    };

    public static OutboxMessage CreateMessage(Booking booking, DateTime startsAt, Calendar calendar, User client)
    {
        var eventId = Guid.CreateVersion7();
        var payload = new
        {
            eventId,
            type = "booking.created",
            createdAt = booking.CreatedAt,
            booking = new { id = booking.Id, startsAt, durationMinutes = 60 },
            calendar = new { slug = calendar.Slug, name = calendar.DisplayName },
            client = new { firstName = client.FirstName, lastName = client.LastName, phone = client.Phone }
        };

        return new OutboxMessage
        {
            Id = eventId,
            BookingId = booking.Id,
            Payload = JsonSerializer.Serialize(payload, JsonOptions),
            CreatedAt = booking.CreatedAt,
            NextAttemptAt = booking.CreatedAt
        };
    }
}
