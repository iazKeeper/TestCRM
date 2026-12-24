using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using TestCRM.Web.Data;
using TestCRM.Web.Services;

namespace TestCRM.Web.Pages.Admin;

public class WebhooksModel(AppDbContext db, AccountService accounts, ExternalSystemSwitch externalSystem) : PageModel
{
    public record Item(OutboxMessage Message, ReceivedWebhook? Received);

    public List<Item> Items { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        if (await accounts.GetOwnCalendarAsync() is not { } calendar)
            return RedirectToPage("/Register");

        // Только свой календарь: в теле webhook есть имена и телефоны клиентов.
        Items = await (
            from message in db.OutboxMessages.AsNoTracking()
            where message.Booking.Slot.CalendarId == calendar.Id
            join webhook in db.ReceivedWebhooks on message.Id equals webhook.EventId into webhooks
            from received in webhooks.DefaultIfEmpty()
            orderby message.CreatedAt descending
            select new Item(message, received)).Take(50).ToListAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostToggleAsync()
    {
        if (await accounts.GetOwnCalendarAsync() is null)
            return RedirectToPage("/Register");

        externalSystem.IsAvailable = !externalSystem.IsAvailable;
        return RedirectToPage();
    }
}
