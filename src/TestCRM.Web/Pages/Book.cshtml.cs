using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using TestCRM.Web.Data;
using TestCRM.Web.Services;

namespace TestCRM.Web.Pages;

public class BookModel(AppDbContext db, AccountService accounts, BookingService bookings, BusinessClock clock) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string Slug { get; set; } = "";

    [BindProperty(SupportsGet = true)]
    public DateOnly Date { get; set; }

    [BindProperty(SupportsGet = true)]
    public int Hour { get; set; }

    [BindProperty]
    public PersonInput Input { get; set; } = new();

    public Calendar Calendar { get; private set; } = null!;
    public DateTime StartsAt { get; private set; }
    public User? CurrentUser { get; private set; }

    public async Task<IActionResult> OnGetAsync() => await LoadAsync() ? Page() : NotFound();

    public async Task<IActionResult> OnPostAsync()
    {
        if (!await LoadAsync())
            return NotFound();

        var client = CurrentUser;
        if (client is null)
        {
            if (Input.Verify(ModelState, nameof(Input)) is not { } phone)
                return Page();

            client = await accounts.GetOrCreateUserAsync(phone, Input.FirstName!.Trim(), Input.LastName!.Trim());
            await accounts.SignInAsync(client);
        }

        switch (await bookings.BookAsync(Calendar.Id, StartsAt, client.Id))
        {
            case BookingResult.Booked:
                TempData["Success"] = $"Вы записаны: {Calendar.DisplayName}, {clock.ToLocal(StartsAt):d MMMM, HH:mm}.";
                return RedirectToPage("/My");
            case BookingResult.AlreadyBooked:
                TempData["Error"] = "Вы уже записаны на это время.";
                return RedirectToPage("/My");
            case BookingResult.SlotFull:
                TempData["Error"] = "Последнее место только что заняли. Выберите другое время.";
                break;
            default:
                TempData["Error"] = "На это время записаться нельзя. Выберите другое.";
                break;
        }
        return RedirectToPage("/Calendar", new { Slug, date = Date.ToString("yyyy-MM-dd") });
    }

    private async Task<bool> LoadAsync()
    {
        var calendar = await db.Calendars.AsNoTracking().Include(c => c.Owner).SingleOrDefaultAsync(c => c.Slug == Slug);
        if (calendar is null || clock.ToUtc(Date, Hour) is not { } startsAt)
            return false;

        Calendar = calendar;
        StartsAt = startsAt;
        CurrentUser = await accounts.GetCurrentUserAsync();
        return true;
    }
}
