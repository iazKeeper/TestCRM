using Microsoft.Extensions.Options;

namespace TestCRM.Web.Services;

public class BookingOptions
{
    public string TimeZone { get; set; } = "Europe/Moscow";
    public string TimeZoneLabel { get; set; } = "Москва (UTC+3)";

    /// <summary>На сколько дней вперёд открыта запись, включая сегодня.</summary>
    public int HorizonDays { get; set; } = 14;
}

/// <summary>Единственное место перевода между UTC (в БД) и местным временем (в расписании и на экране).</summary>
public class BusinessClock(TimeProvider time, IOptions<BookingOptions> options)
{
    private readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZone);

    public string ZoneLabel => options.Value.TimeZoneLabel;
    public int HorizonDays => options.Value.HorizonDays;
    public DateTime UtcNow => time.GetUtcNow().UtcDateTime;
    public DateOnly Today => DateOnly.FromDateTime(ToLocal(UtcNow));

    public DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, _zone);

    /// <summary>null, если такого часа нет: неверное значение или перевод часов на летнее время.</summary>
    public DateTime? ToUtc(DateOnly date, int hour)
    {
        if (hour is < 0 or > 23)
            return null;

        var local = date.ToDateTime(new TimeOnly(hour, 0));
        return _zone.IsInvalidTime(local) ? null : TimeZoneInfo.ConvertTimeToUtc(local, _zone);
    }
}
