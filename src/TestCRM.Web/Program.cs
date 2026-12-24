using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.WebEncoders;
using TestCRM.Web.Data;
using TestCRM.Web.Services;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.DefaultThreadCurrentCulture;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

services.AddDbContext<AppDbContext>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("Default")));

services.Configure<BookingOptions>(builder.Configuration.GetSection("Booking"));
services.AddSingleton(TimeProvider.System);
services.AddSingleton<BusinessClock>();
services.AddSingleton<ScheduleService>();
services.AddScoped<BookingService>();

services.Configure<WebhookOptions>(builder.Configuration.GetSection("Webhook"));
services.AddHttpClient<OutboxSender>(http => http.Timeout = TimeSpan.FromSeconds(5));
services.AddHostedService<OutboxWorker>();
services.AddSingleton<ExternalSystemSwitch>();

services.AddHttpContextAccessor();
services.AddScoped<AccountService>();
services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/login";
        o.ExpireTimeSpan = TimeSpan.FromDays(30);
    });

services.AddRazorPages(o =>
{
    o.Conventions.AuthorizeFolder("/Admin");
    o.Conventions.AuthorizePage("/My");
});
services.AddRouting(o => o.LowercaseUrls = true);
services.Configure<WebEncoderOptions>(o => o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/error");
app.UseStatusCodePagesWithReExecute("/error", "?code={0}");

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();
app.MapExternalSystem();

app.Run();
