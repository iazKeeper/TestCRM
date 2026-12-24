using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TestCRM.Web.Services;

namespace TestCRM.Web.Pages;

public class RegisterModel(AccountService accounts) : PageModel
{
    [BindProperty]
    public PersonInput Input { get; set; } = new();

    [BindProperty]
    [Display(Name = "Название бизнеса (необязательно)")]
    [StringLength(200, ErrorMessage = "Не длиннее 200 символов")]
    public string? BusinessName { get; set; }

    public async Task OnGetAsync()
    {
        // Клиент, который решил завести свой календарь: имя и телефон уже известны.
        if (await accounts.GetCurrentUserAsync() is { } user)
            Input = new PersonInput { FirstName = user.FirstName, LastName = user.LastName, Phone = user.Phone };
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (Input.Verify(ModelState, nameof(Input)) is not { } phone)
            return Page();

        var user = await accounts.RegisterAdminAsync(
            phone, Input.FirstName!.Trim(), Input.LastName!.Trim(), BusinessName?.Trim());
        if (user is null)
        {
            ModelState.AddModelError("", "Календарь с этим номером уже есть. Войдите по номеру телефона.");
            return Page();
        }

        await accounts.SignInAsync(user);
        return RedirectToPage("/Admin/Schedule");
    }
}
