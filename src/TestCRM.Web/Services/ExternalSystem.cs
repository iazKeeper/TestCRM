using Microsoft.EntityFrameworkCore;
using TestCRM.Web.Data;

namespace TestCRM.Web.Services;

/// <summary>Переключатель «внешняя система доступна», чтобы показать повторы на демонстрации.</summary>
public class ExternalSystemSwitch
{
    public volatile bool IsAvailable = true;
}

/// <summary>Локальная имитация внешней системы. Сервис записи обращается к ней только по HTTP.</summary>
public static class ExternalSystem
{
    public static void MapExternalSystem(this IEndpointRouteBuilder app) =>
        app.MapPost("/external/webhook", async (
            HttpRequest request, AppDbContext db, ExternalSystemSwitch state, BusinessClock clock, CancellationToken ct) =>
        {
            if (!state.IsAvailable)
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            if (!Guid.TryParse(request.Headers[BookingWebhook.EventIdHeader], out var eventId))
                return Results.BadRequest();

            using var reader = new StreamReader(request.Body);
            var body = await reader.ReadToEndAsync(ct);

            // Повтор с тем же идентификатором события принимаем, но второй раз не сохраняем.
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO "ReceivedWebhooks" ("EventId", "Body", "ReceivedAt")
                VALUES ({eventId}, {body}, {clock.UtcNow})
                ON CONFLICT ("EventId") DO NOTHING
                """, ct);
            return Results.Ok();
        });
}
