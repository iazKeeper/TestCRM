using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using TestCRM.Web.Data;
using TestCRM.Web.Services;

namespace TestCRM.Web.Pages;

public class CalendarModel(AppDbContext db, ScheduleService schedule, BusinessClock clock) : PageModel
{
    public record SlotView(DateTime LocalStart, int FreePlaces);

    public Calendar Calendar { get; private set; } = null!;
    public List<DateOnly> Dates { get; private set; } = [];
    public DateOnly SelectedDate { get; private set; }
    public List<SlotView> Slots { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(string slug, DateOnly? date)
    {
        var calendar = await db.Calendars.AsNoTracking()
            .Include(c => c.Owner).Include(c => c.WorkingDays)
            .SingleOrDefaultAsync(c => c.Slug == slug);
        if (calendar is null)
            return NotFound();
        Calendar = calendar;

        var openSlots = schedule.GetOpenSlots(calendar).ToList();
        Dates = openSlots.Select(s => DateOnly.FromDateTime(clock.ToLocal(s))).Distinct().ToList();
        if (Dates.Count == 0)
            return Page();

        SelectedDate = date is { } d && Dates.Contains(d) ? d : Dates[0];

        // Показ свободных мест информационный. Решение о записи принимает BookingService под блокировкой.
        var booked = await db.Slots
            .Where(s => s.CalendarId == calendar.Id && openSlots.Contains(s.StartsAt))
            .Select(s => new { s.StartsAt, Count = s.Bookings.Count(b => b.CancelledAt == null) })
            .ToDictionaryAsync(s => s.StartsAt, s => s.Count);

        Slots = openSlots
            .Select(s => new SlotView(clock.ToLocal(s), calendar.Capacity - booked.GetValueOrDefault(s)))
            .Where(s => DateOnly.FromDateTime(s.LocalStart) == SelectedDate)
            .ToList();
        return Page();
    }
}
