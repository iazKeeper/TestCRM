using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using TestCRM.Web.Data;
using TestCRM.Web.Services;

namespace TestCRM.Web.Pages.Admin;

public class IndexModel(AppDbContext db, AccountService accounts, ScheduleService schedule, BusinessClock clock) : PageModel
{
    public Calendar Calendar { get; private set; } = null!;
    public string PublicUrl { get; private set; } = "";
    public List<Slot> Slots { get; private set; } = [];

    public bool IsWithinWorkingHours(Slot slot) => schedule.IsWithinWorkingHours(Calendar, slot.StartsAt);

    public async Task<IActionResult> OnGetAsync()
    {
        if (await accounts.GetOwnCalendarAsync() is not { } calendar)
            return RedirectToPage("/Register");

        Calendar = calendar;
        PublicUrl = Url.PageLink("/Calendar", values: new { slug = calendar.Slug })!;

        var now = clock.UtcNow;
        Slots = await db.Slots.AsNoTracking()
            .Include(s => s.Bookings.Where(b => b.CancelledAt == null)).ThenInclude(b => b.Client)
            .Where(s => s.CalendarId == calendar.Id && s.StartsAt > now && s.Bookings.Any(b => b.CancelledAt == null))
            .OrderBy(s => s.StartsAt)
            .ToListAsync();
        return Page();
    }
}
