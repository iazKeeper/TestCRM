namespace TestCRM.Web.Data;

/// <summary>Человек, подтвердивший номер телефона. Один и тот же User может быть и администратором, и клиентом.</summary>
public class User
{
    public int Id { get; set; }
    public required string Phone { get; set; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }

    public string FullName => $"{FirstName} {LastName}";
}

/// <summary>Календарь администратора: у одного администратора он один.</summary>
public class Calendar
{
    public int Id { get; set; }
    public int OwnerId { get; set; }
    public User Owner { get; set; } = null!;
    public string? BusinessName { get; set; }

    /// <summary>Случайная часть публичной ссылки /c/{slug}.</summary>
    public required string Slug { get; set; }

    /// <summary>Сколько клиентов помещается в один слот. 1 — индивидуальный формат, больше — групповой.</summary>
    public int Capacity { get; set; } = 1;

    public List<WorkingDay> WorkingDays { get; set; } = [];

    public bool IsGroup => Capacity > 1;
    public string DisplayName => BusinessName ?? Owner.FullName;
}

/// <summary>Рабочие часы одного дня недели. Часы целые, поэтому сетка слотов никогда не сдвигается.</summary>
public class WorkingDay
{
    public int CalendarId { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public int StartHour { get; set; }

    /// <summary>Не включается в интервал: последний слот начинается в EndHour - 1.</summary>
    public int EndHour { get; set; }
}

/// <summary>
/// Слот, на который хотя бы раз записались. Сами слоты вычисляются из расписания,
/// а строка в БД нужна, чтобы было что блокировать при записи.
/// </summary>
public class Slot
{
    public int Id { get; set; }
    public int CalendarId { get; set; }
    public Calendar Calendar { get; set; } = null!;
    public DateTime StartsAt { get; set; }
    public List<Booking> Bookings { get; set; } = [];
}

public class Booking
{
    public Guid Id { get; set; }
    public int SlotId { get; set; }
    public Slot Slot { get; set; } = null!;
    public int ClientId { get; set; }
    public User Client { get; set; } = null!;
    public DateTime CreatedAt { get; set; }

    /// <summary>null — запись активна.</summary>
    public DateTime? CancelledAt { get; set; }
}

/// <summary>Webhook, который нужно доставить. Создаётся в одной транзакции с записью.</summary>
public class OutboxMessage
{
    /// <summary>Он же идентификатор события: по нему получатель отбрасывает повторы.</summary>
    public Guid Id { get; set; }
    public Guid BookingId { get; set; }
    public Booking Booking { get; set; } = null!;
    public required string Payload { get; set; }
    public DateTime CreatedAt { get; set; }
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public DateTime? SentAt { get; set; }
    public string? LastError { get; set; }
}

/// <summary>Хранилище имитации внешней системы. К самому сервису записи не относится.</summary>
public class ReceivedWebhook
{
    public Guid EventId { get; set; }
    public required string Body { get; set; }
    public DateTime ReceivedAt { get; set; }
}
