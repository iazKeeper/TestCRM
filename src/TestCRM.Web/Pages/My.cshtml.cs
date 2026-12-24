using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using TestCRM.Web.Data;
using TestCRM.Web.Services;

namespace TestCRM.Web.Pages;

public class MyModel(AppDbContext db, AccountService accounts, BookingService bookings, BusinessClock clock) : PageModel
{
    public List<Booking> Upcoming { get; private set; } = [];
    public List<Booking> Past { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        if (await accounts.GetCurrentUserAsync() is not { } user)
            return RedirectToPage("/Login");

        var all = await db.Bookings.AsNoTracking()
            .Include(b => b.Slot.Calendar.Owner)
            .Where(b => b.ClientId == user.Id)
            .OrderBy(b => b.Slot.StartsAt)
            .ToListAsync();

        var now = clock.UtcNow;
        Upcoming = all.Where(b => b.CancelledAt is null && b.Slot.StartsAt > now).ToList();
        Past = all.Except(Upcoming).Reverse().ToList();
        return Page();
    }

    public async Task<IActionResult> OnPostCancelAsync(Guid bookingId)
    {
        if (await accounts.GetCurrentUserAsync() is not { } user)
            return RedirectToPage("/Login");

        if (await bookings.CancelAsync(bookingId, user.Id))
            TempData["Success"] = "Запись отменена.";
        else
            TempData["Error"] = "Эту запись нельзя отменить: она уже отменена или началась.";
        return RedirectToPage();
    }
}
