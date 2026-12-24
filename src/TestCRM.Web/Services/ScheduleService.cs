using TestCRM.Web.Data;

namespace TestCRM.Web.Services;

/// <summary>Вычисляет часовые слоты из рабочих дней календаря. В БД не ходит.</summary>
public class ScheduleService(BusinessClock clock)
{
    /// <summary>Начала слотов (UTC), на которые сейчас можно записываться, без учёта занятости.</summary>
    public IEnumerable<DateTime> GetOpenSlots(Calendar calendar)
    {
        var now = clock.UtcNow;
        var today = clock.Today;

        for (var i = 0; i < clock.HorizonDays; i++)
        {
            var date = today.AddDays(i);
            var day = calendar.WorkingDays.FirstOrDefault(d => d.DayOfWeek == date.DayOfWeek);
            if (day is null)
                continue;

            for (var hour = day.StartHour; hour < day.EndHour; hour++)
            {
                if (clock.ToUtc(date, hour) is { } startsAt && startsAt > now)
                    yield return startsAt;
            }
        }
    }

    public bool IsOpen(Calendar calendar, DateTime startsAt) => GetOpenSlots(calendar).Contains(startsAt);

    /// <summary>Попадает ли время в рабочие часы. Нужно, чтобы пометить записи, оставшиеся после смены расписания.</summary>
    public bool IsWithinWorkingHours(Calendar calendar, DateTime startsAt)
    {
        var local = clock.ToLocal(startsAt);
        return calendar.WorkingDays.Any(d =>
            d.DayOfWeek == local.DayOfWeek && d.StartHour <= local.Hour && local.Hour < d.EndHour);
    }
}
