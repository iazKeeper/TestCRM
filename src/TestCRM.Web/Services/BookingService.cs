using System.Data;
using Microsoft.EntityFrameworkCore;
using TestCRM.Web.Data;

namespace TestCRM.Web.Services;

public enum BookingResult
{
    Booked,
    SlotUnavailable,
    SlotFull,
    AlreadyBooked
}

public class BookingService(AppDbContext db, ScheduleService schedule, BusinessClock clock)
{
    /// <summary>
    /// Записывает клиента на слот. Все записи на один слот идут строго по очереди: каждая транзакция
    /// блокирует строку слота и держит её до COMMIT, поэтому между подсчётом мест и вставкой никто не вклинится.
    /// Уровень изоляции — READ COMMITTED: после ожидания блокировки подсчёт видит записи, зафиксированные соседями.
    /// Выход без COMMIT откатывает всё, включая созданную строку слота.
    /// </summary>
    public async Task<BookingResult> BookAsync(
        int calendarId, DateTime startsAt, int clientId, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // 1. Строки слота может ещё не быть. Если её одновременно вставляют двое, второй ждёт первого
        //    на уникальном индексе и затем ничего не вставляет.
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Slots" ("CalendarId", "StartsAt") VALUES ({calendarId}, {startsAt})
            ON CONFLICT ("CalendarId", "StartsAt") DO NOTHING
            """, ct);

        // 2. Теперь строка точно есть — блокируем её.
        var slotId = (await db.Database.SqlQuery<int>($"""
            SELECT "Id" FROM "Slots"
            WHERE "CalendarId" = {calendarId} AND "StartsAt" = {startsAt}
            FOR UPDATE
            """).ToListAsync(ct)).Single();

        // 3. Проверки — только под блокировкой, чтобы взять свежие расписание, лимит и записи.
        var calendar = await db.Calendars.AsNoTracking()
            .Include(c => c.Owner)
            .Include(c => c.WorkingDays)
            .SingleAsync(c => c.Id == calendarId, ct);

        if (!schedule.IsOpen(calendar, startsAt))
            return BookingResult.SlotUnavailable;

        var activeClientIds = await db.Bookings
            .Where(b => b.SlotId == slotId && b.CancelledAt == null)
            .Select(b => b.ClientId)
            .ToListAsync(ct);

        if (activeClientIds.Contains(clientId))
            return BookingResult.AlreadyBooked;

        if (activeClientIds.Count >= calendar.Capacity)
            return BookingResult.SlotFull;

        // 4. Запись и webhook фиксируются вместе: либо есть оба, либо ни одного.
        var client = await db.Users.AsNoTracking().SingleAsync(u => u.Id == clientId, ct);
        var booking = new Booking
        {
            Id = Guid.CreateVersion7(),
            SlotId = slotId,
            ClientId = clientId,
            CreatedAt = clock.UtcNow
        };
        db.Bookings.Add(booking);
        db.OutboxMessages.Add(BookingWebhook.CreateMessage(booking, startsAt, calendar, client));

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return BookingResult.Booked;
    }

    /// <summary>
    /// Отменяет предстоящую запись клиента. Чужую запись отменить нельзя: клиент входит в условие запроса.
    /// Место освобождается сразу, потому что считаются только записи с CancelledAt = null.
    /// </summary>
    public async Task<bool> CancelAsync(Guid bookingId, int clientId, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var updated = await db.Bookings
            .Where(b => b.Id == bookingId && b.ClientId == clientId
                        && b.CancelledAt == null && b.Slot.StartsAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(b => b.CancelledAt, now), ct);

        return updated == 1;
    }
}
