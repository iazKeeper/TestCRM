using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Testcontainers.PostgreSql;
using TestCRM.Web.Data;
using TestCRM.Web.Services;

namespace TestCRM.Tests;

/// <summary>PostgreSQL в контейнере, один на все тесты. Каждый тест создаёт свои календари и клиентов.</summary>
public class TestDatabase : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private int _phoneCounter;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    public AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_container.GetConnectionString()).Options);

    public async Task<int> CreateUserAsync()
    {
        await using var db = CreateContext();
        var number = Interlocked.Increment(ref _phoneCounter);
        var user = new User { Phone = $"+7999{number:0000000}", FirstName = "Имя", LastName = $"Фамилия{number}" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    public async Task<int[]> CreateUsersAsync(int count)
    {
        var ids = new int[count];
        for (var i = 0; i < count; i++)
            ids[i] = await CreateUserAsync();
        return ids;
    }

    /// <summary>Календарь, который работает каждый день с 9 до 18.</summary>
    public async Task<int> CreateCalendarAsync(int capacity)
    {
        var ownerId = await CreateUserAsync();
        await using var db = CreateContext();
        var calendar = new Calendar
        {
            OwnerId = ownerId,
            Slug = Guid.NewGuid().ToString("N")[..10],
            Capacity = capacity,
            WorkingDays = Enum.GetValues<DayOfWeek>()
                .Select(day => new WorkingDay { DayOfWeek = day, StartHour = 9, EndHour = 18 })
                .ToList()
        };
        db.Calendars.Add(calendar);
        await db.SaveChangesAsync();
        return calendar.Id;
    }

    /// <summary>Каждый вызов идёт через своё подключение, как отдельный HTTP-запрос.</summary>
    public async Task<BookingResult> BookAsync(int calendarId, DateTime startsAt, int clientId)
    {
        await using var db = CreateContext();
        return await CreateBookingService(db).BookAsync(calendarId, startsAt, clientId);
    }

    public async Task<bool> CancelAsync(Guid bookingId, int clientId)
    {
        await using var db = CreateContext();
        return await CreateBookingService(db).CancelAsync(bookingId, clientId);
    }

    public async Task<List<Booking>> GetActiveBookingsAsync(int calendarId)
    {
        await using var db = CreateContext();
        return await db.Bookings.AsNoTracking()
            .Where(b => b.Slot.CalendarId == calendarId && b.CancelledAt == null)
            .ToListAsync();
    }

    private static BookingService CreateBookingService(AppDbContext db) =>
        new(db, new ScheduleService(TestTime.Clock), TestTime.Clock);
}

/// <summary>Остановленное время: понедельник 12 января 2026, 09:30 по Москве.</summary>
public static class TestTime
{
    public static readonly BusinessClock Clock = CreateClock(new DateTimeOffset(2026, 1, 12, 6, 30, 0, TimeSpan.Zero));

    public static readonly DateTime Tomorrow10 = MoscowTime(13, 10);

    /// <summary>Час по Москве в январе 2026 (UTC+3), переведённый в UTC.</summary>
    public static DateTime MoscowTime(int day, int hour) => new(2026, 1, day, hour - 3, 0, 0, DateTimeKind.Utc);

    public static BusinessClock CreateClock(DateTimeOffset now) =>
        new(new StoppedTime(now), Options.Create(new BookingOptions()));

    private class StoppedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
