using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using TestCRM.Web.Data;
using TestCRM.Web.Services;

namespace TestCRM.Web.Pages.Admin;

public class ScheduleModel(AppDbContext db, AccountService accounts) : PageModel
{
    public class DayInput
    {
        public DayOfWeek DayOfWeek { get; set; }
        public bool IsWorking { get; set; }
        public int StartHour { get; set; } = 9;
        public int EndHour { get; set; } = 18;
    }

    [BindProperty]
    public List<DayInput> Days { get; set; } = [];

    [BindProperty]
    public bool IsGroup { get; set; }

    [BindProperty]
    [Display(Name = "Максимум участников для группового формата")]
    public int? MaxParticipants { get; set; }

    public IEnumerable<SelectListItem> StartHours => HourItems(0, 23);
    public IEnumerable<SelectListItem> EndHours => HourItems(1, 24);

    public string DayName(DayOfWeek day) => CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(day);

    public async Task<IActionResult> OnGetAsync()
    {
        if (await accounts.GetOwnCalendarAsync() is not { } calendar)
            return RedirectToPage("/Register");

        // Неделя с понедельника: 1…6, затем 0 (воскресенье).
        Days = Enumerable.Range(1, 7).Select(i => (DayOfWeek)(i % 7)).Select(dayOfWeek =>
        {
            var day = calendar.WorkingDays.SingleOrDefault(d => d.DayOfWeek == dayOfWeek);
            return day is null
                ? new DayInput { DayOfWeek = dayOfWeek }
                : new DayInput { DayOfWeek = dayOfWeek, IsWorking = true, StartHour = day.StartHour, EndHour = day.EndHour };
        }).ToList();
        IsGroup = calendar.IsGroup;
        MaxParticipants = calendar.IsGroup ? calendar.Capacity : 10;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (await accounts.GetOwnCalendarAsync() is not { } calendar)
            return RedirectToPage("/Register");

        Validate();
        if (!ModelState.IsValid)
            return Page();

        calendar.Capacity = IsGroup ? MaxParticipants!.Value : 1;
        foreach (var input in Days)
        {
            var day = calendar.WorkingDays.SingleOrDefault(d => d.DayOfWeek == input.DayOfWeek);
            if (!input.IsWorking)
            {
                if (day is not null)
                    calendar.WorkingDays.Remove(day);
                continue;
            }

            if (day is null)
                calendar.WorkingDays.Add(day = new WorkingDay { DayOfWeek = input.DayOfWeek });
            day.StartHour = input.StartHour;
            day.EndHour = input.EndHour;
        }

        await db.SaveChangesAsync();
        TempData["Success"] = "Расписание сохранено. Отправьте клиентам ссылку.";
        return RedirectToPage("/Admin/Index");
    }

    private void Validate()
    {
        foreach (var day in Days.Where(d => d.IsWorking))
        {
            if (day.StartHour < 0 || day.EndHour > 24 || day.StartHour >= day.EndHour)
                ModelState.AddModelError("", $"{DayName(day.DayOfWeek)}: конец рабочего дня должен быть позже начала.");
        }

        if (IsGroup && MaxParticipants is not (>= 2 and <= 1000))
            ModelState.AddModelError("", "Для группового формата укажите от 2 до 1000 участников.");
    }

    private static IEnumerable<SelectListItem> HourItems(int from, int to) =>
        Enumerable.Range(from, to - from + 1).Select(h => new SelectListItem($"{h:00}:00", h.ToString()));
}
