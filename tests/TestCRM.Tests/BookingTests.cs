using Microsoft.EntityFrameworkCore;
using TestCRM.Web.Services;

namespace TestCRM.Tests;

public class BookingTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static readonly DateTime Slot = TestTime.Tomorrow10;

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task Capacity_is_not_exceeded(int capacity)
    {
        var calendar = await database.CreateCalendarAsync(capacity);
        foreach (var client in await database.CreateUsersAsync(capacity))
            Assert.Equal(BookingResult.Booked, await database.BookAsync(calendar, Slot, client));

        var extraClient = await database.CreateUserAsync();

        Assert.Equal(BookingResult.SlotFull, await database.BookAsync(calendar, Slot, extraClient));
        Assert.Equal(capacity, (await database.GetActiveBookingsAsync(calendar)).Count);
    }

    /// <summary>
    /// Несколько слотов подряд: на первом открываются подключения к БД, и запросы идут вразнобой,
    /// на следующих подключения уже готовы, и запросы действительно сталкиваются.
    /// </summary>
    [Fact]
    public async Task Only_one_of_parallel_requests_gets_the_last_place()
    {
        var calendar = await database.CreateCalendarAsync(capacity: 3);
        var early = await database.CreateUsersAsync(2);
        var late = await database.CreateUsersAsync(20);

        foreach (var slot in TomorrowSlots())
        {
            foreach (var client in early)
                await database.BookAsync(calendar, slot, client);

            var results = await BookInParallelAsync(calendar, slot, late);

            Assert.Equal(1, results.Count(r => r == BookingResult.Booked));
            Assert.Equal(19, results.Count(r => r == BookingResult.SlotFull));
        }
    }

    /// <summary>Строки слота в БД ещё нет, блокировать поначалу нечего.</summary>
    [Fact]
    public async Task Parallel_requests_for_a_never_booked_slot_do_not_exceed_capacity()
    {
        var calendar = await database.CreateCalendarAsync(capacity: 3);
        var clients = await database.CreateUsersAsync(20);

        foreach (var slot in TomorrowSlots())
        {
            var results = await BookInParallelAsync(calendar, slot, clients);

            Assert.Equal(3, results.Count(r => r == BookingResult.Booked));
            Assert.Equal(17, results.Count(r => r == BookingResult.SlotFull));
        }
    }

    [Fact]
    public async Task Client_cannot_book_the_same_slot_twice_even_in_parallel()
    {
        var calendar = await database.CreateCalendarAsync(capacity: 10);
        var client = await database.CreateUserAsync();

        var results = await BookInParallelAsync(calendar, Slot, Enumerable.Repeat(client, 10));

        Assert.Equal(1, results.Count(r => r == BookingResult.Booked));
        Assert.Equal(9, results.Count(r => r == BookingResult.AlreadyBooked));
    }

    [Fact]
    public async Task Cancelled_place_can_be_booked_again()
    {
        var calendar = await database.CreateCalendarAsync(capacity: 1);
        var (first, second) = (await database.CreateUserAsync(), await database.CreateUserAsync());
        await database.BookAsync(calendar, Slot, first);
        Assert.Equal(BookingResult.SlotFull, await database.BookAsync(calendar, Slot, second));

        Assert.True(await database.CancelAsync((await database.GetActiveBookingsAsync(calendar)).Single().Id, first));
        Assert.Equal(BookingResult.Booked, await database.BookAsync(calendar, Slot, second));

        // И тот же клиент после своей отмены может вернуться.
        Assert.True(await database.CancelAsync((await database.GetActiveBookingsAsync(calendar)).Single().Id, second));
        Assert.Equal(BookingResult.Booked, await database.BookAsync(calendar, Slot, first));
    }

    [Fact]
    public async Task Client_cannot_cancel_someone_elses_booking()
    {
        var calendar = await database.CreateCalendarAsync(capacity: 1);
        var (owner, stranger) = (await database.CreateUserAsync(), await database.CreateUserAsync());
        await database.BookAsync(calendar, Slot, owner);
        var booking = (await database.GetActiveBookingsAsync(calendar)).Single();

        Assert.False(await database.CancelAsync(booking.Id, stranger));
        Assert.Single(await database.GetActiveBookingsAsync(calendar));
    }

    [Theory]
    [InlineData(12, 9)]  // сегодня, уже началось
    [InlineData(13, 18)] // рабочий день заканчивается в 18:00
    [InlineData(26, 10)] // за пределами 14 дней
    public async Task Time_outside_the_schedule_is_rejected_and_leaves_no_slot(int day, int hour)
    {
        var calendar = await database.CreateCalendarAsync(capacity: 1);

        var result = await database.BookAsync(
            calendar, TestTime.MoscowTime(day, hour), await database.CreateUserAsync());

        Assert.Equal(BookingResult.SlotUnavailable, result);
        await using var db = database.CreateContext();
        Assert.False(await db.Slots.AnyAsync(s => s.CalendarId == calendar));
    }

    [Fact]
    public async Task Lowering_capacity_keeps_bookings_but_accepts_no_new_ones()
    {
        var calendar = await database.CreateCalendarAsync(capacity: 3);
        foreach (var client in await database.CreateUsersAsync(2))
            await database.BookAsync(calendar, Slot, client);

        await using (var db = database.CreateContext())
            await db.Calendars.Where(c => c.Id == calendar)
                .ExecuteUpdateAsync(set => set.SetProperty(c => c.Capacity, 1));

        Assert.Equal(BookingResult.SlotFull,
            await database.BookAsync(calendar, Slot, await database.CreateUserAsync()));
        Assert.Equal(2, (await database.GetActiveBookingsAsync(calendar)).Count);
    }

    private async Task<BookingResult[]> BookInParallelAsync(int calendar, DateTime slot, IEnumerable<int> clients) =>
        await Task.WhenAll(clients.Select(client => Task.Run(() => database.BookAsync(calendar, slot, client))));

    private static IEnumerable<DateTime> TomorrowSlots() =>
        Enumerable.Range(9, 9).Select(hour => TestTime.MoscowTime(day: 13, hour));
}
