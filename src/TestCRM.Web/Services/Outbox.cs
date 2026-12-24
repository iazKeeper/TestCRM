using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TestCRM.Web.Data;

namespace TestCRM.Web.Services;

public class WebhookOptions
{
    public string Url { get; set; } = "";
}

/// <summary>
/// Отправляет накопившиеся webhook. Доставка «не менее одного раза»: если процесс упадёт между ответом
/// внешней системы и сохранением SentAt, сообщение уйдёт повторно с тем же идентификатором события.
/// </summary>
public class OutboxSender(
    AppDbContext db, HttpClient http, BusinessClock clock, IOptions<WebhookOptions> options, ILogger<OutboxSender> logger)
{
    public async Task SendDueAsync(CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var messages = await db.OutboxMessages
            .Where(m => m.SentAt == null && m.NextAttemptAt <= now)
            .OrderBy(m => m.NextAttemptAt)
            .Take(20)
            .ToListAsync(ct);

        foreach (var message in messages)
        {
            message.Attempts++;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, options.Value.Url)
                {
                    Content = new StringContent(message.Payload, Encoding.UTF8, "application/json")
                };
                request.Headers.Add(BookingWebhook.EventIdHeader, message.Id.ToString());

                using var response = await http.SendAsync(request, ct);
                response.EnsureSuccessStatusCode();

                message.SentAt = clock.UtcNow;
                message.LastError = null;
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                message.LastError = e.Message;
                message.NextAttemptAt = clock.UtcNow + RetryDelay(message.Attempts);
                logger.LogWarning("Webhook {EventId}: попытка {Attempt} не удалась: {Error}",
                    message.Id, message.Attempts, e.Message);
            }

            await db.SaveChangesAsync(ct);
        }
    }

    /// <summary>5, 10, 20, 40… секунд, но не больше 5 минут.</summary>
    private static TimeSpan RetryDelay(int attempts) =>
        TimeSpan.FromSeconds(Math.Min(300, 5 * Math.Pow(2, attempts - 1)));
}

public class OutboxWorker(IServiceScopeFactory scopes, ILogger<OutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<OutboxSender>().SendDueAsync(stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                // Например, БД временно недоступна. Сообщения остались в таблице, попробуем на следующем тике.
                logger.LogError(e, "Ошибка обработки outbox");
            }
        }
    }
}
