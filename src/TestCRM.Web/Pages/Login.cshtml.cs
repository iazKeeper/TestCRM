using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TestCRM.Web.Services;

namespace TestCRM.Web.Pages;

public class LoginModel(AccountService accounts) : PageModel
{
    [BindProperty]
    public PhoneInput Input { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (Input.Verify(ModelState, nameof(Input)) is not { } phone)
            return Page();

        if (await accounts.FindByPhoneAsync(phone) is not { } user)
        {
            ModelState.AddModelError("",
                "Этот номер ещё не встречался. Клиенту достаточно записаться по ссылке, администратору — зарегистрироваться.");
            return Page();
        }

        await accounts.SignInAsync(user);
        if (Url.IsLocalUrl(ReturnUrl))
            return LocalRedirect(ReturnUrl);

        return RedirectToPage(await accounts.HasCalendarAsync(user) ? "/Admin/Index" : "/My");
    }
}
