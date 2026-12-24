using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using TestCRM.Web.Data;

namespace TestCRM.Web.Services;

/// <summary>Пользователи и вход. Вызывать только после проверки кода: телефон считается подтверждённым.</summary>
public class AccountService(AppDbContext db, IHttpContextAccessor http)
{
    public Task<User?> FindByPhoneAsync(string phone) => db.Users.SingleOrDefaultAsync(u => u.Phone == phone);

    public Task<bool> HasCalendarAsync(User user) => db.Calendars.AnyAsync(c => c.OwnerId == user.Id);

    /// <summary>
    /// Находит пользователя по телефону или создаёт. Имя обновляется на последнее указанное:
    /// владение номером подтверждено, значит, человек вправе его исправить.
    /// </summary>
    public async Task<User> GetOrCreateUserAsync(string phone, string firstName, string lastName) =>
        (await db.Users.FromSql($"""
            INSERT INTO "Users" ("Phone", "FirstName", "LastName") VALUES ({phone}, {firstName}, {lastName})
            ON CONFLICT ("Phone") DO UPDATE
                SET "FirstName" = EXCLUDED."FirstName", "LastName" = EXCLUDED."LastName"
            RETURNING *
            """).ToListAsync()).Single();

    /// <summary>Создаёт администратора с календарём Пн–Пт 9–18. null, если с этим телефоном календарь уже есть.</summary>
    public async Task<User?> RegisterAdminAsync(string phone, string firstName, string lastName, string? businessName)
    {
        // Upsert блокирует строку пользователя, поэтому две одновременные регистрации не создадут два календаря.
        await using var transaction = await db.Database.BeginTransactionAsync();

        var user = await GetOrCreateUserAsync(phone, firstName, lastName);
        if (await HasCalendarAsync(user))
            return null;

        db.Calendars.Add(new Calendar
        {
            OwnerId = user.Id,
            BusinessName = businessName,
            Slug = RandomNumberGenerator.GetString("abcdefghijkmnpqrstuvwxyz23456789", 10),
            WorkingDays = Enumerable.Range((int)DayOfWeek.Monday, 5)
                .Select(day => new WorkingDay { DayOfWeek = (DayOfWeek)day, StartHour = 9, EndHour = 18 })
                .ToList()
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return user;
    }

    public async Task SignInAsync(User user)
    {
        // В cookie только идентификатор. Права на данные каждый раз проверяются запросом к БД.
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString())],
            CookieAuthenticationDefaults.AuthenticationScheme);
        await http.HttpContext!.SignInAsync(new ClaimsPrincipal(identity));
    }

    /// <summary>Вошедший пользователь или null. null и тогда, когда cookie осталась от удалённой БД.</summary>
    public async Task<User?> GetCurrentUserAsync()
    {
        var id = http.HttpContext!.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return id is null ? null : await db.Users.FindAsync(int.Parse(id));
    }

    /// <summary>Календарь вошедшего администратора. Страницы /admin берут календарь только отсюда, а не из URL.</summary>
    public async Task<Calendar?> GetOwnCalendarAsync()
    {
        var user = await GetCurrentUserAsync();
        return user is null
            ? null
            : await db.Calendars.Include(c => c.Owner).Include(c => c.WorkingDays)
                .SingleOrDefaultAsync(c => c.OwnerId == user.Id);
    }
}
