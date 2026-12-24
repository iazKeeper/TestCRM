using Microsoft.EntityFrameworkCore;

namespace TestCRM.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Calendar> Calendars => Set<Calendar>();
    public DbSet<Slot> Slots => Set<Slot>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<ReceivedWebhook> ReceivedWebhooks => Set<ReceivedWebhook>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<User>(user =>
        {
            user.Property(u => u.Phone).HasMaxLength(16);
            user.Property(u => u.FirstName).HasMaxLength(100);
            user.Property(u => u.LastName).HasMaxLength(100);
            user.HasIndex(u => u.Phone).IsUnique();
        });

        model.Entity<Calendar>(calendar =>
        {
            calendar.Property(c => c.BusinessName).HasMaxLength(200);
            calendar.Property(c => c.Slug).HasMaxLength(20);
            calendar.HasIndex(c => c.Slug).IsUnique();
            calendar.HasIndex(c => c.OwnerId).IsUnique();
            calendar.ToTable(t => t.HasCheckConstraint("CK_Calendars_Capacity", "\"Capacity\" >= 1"));
        });

        model.Entity<WorkingDay>(day =>
        {
            day.HasKey(d => new { d.CalendarId, d.DayOfWeek });
            day.ToTable("WorkingDays", t => t.HasCheckConstraint("CK_WorkingDays_Hours",
                "\"StartHour\" >= 0 AND \"StartHour\" < \"EndHour\" AND \"EndHour\" <= 24"));
        });

        // На этот индекс опирается BookingService: он не даёт двум запросам создать один слот дважды.
        model.Entity<Slot>().HasIndex(s => new { s.CalendarId, s.StartsAt }).IsUnique();

        // Один клиент — одна активная запись на слот. Отменённые не мешают записаться снова.
        model.Entity<Booking>()
            .HasIndex(b => new { b.SlotId, b.ClientId })
            .IsUnique()
            .HasFilter("\"CancelledAt\" IS NULL");

        model.Entity<OutboxMessage>().HasIndex(m => m.NextAttemptAt).HasFilter("\"SentAt\" IS NULL");

        model.Entity<ReceivedWebhook>().HasKey(w => w.EventId);
    }
}
