using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NcsScheduler.Data;
using NcsScheduler.Services;

var builder = WebApplication.CreateBuilder(args);

// ── Database ──────────────────────────────────────────────────────────────────
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=ncsscheduler.db";

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));

// ── Identity ──────────────────────────────────────────────────────────────────
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.SignIn.RequireConfirmedEmail = false;
    options.Password.RequiredLength = 8;
    options.Password.RequireNonAlphanumeric = false;
    options.User.RequireUniqueEmail = true;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
});

// ── Authorization Policies ────────────────────────────────────────────────────
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("CanManageNets", p =>
        p.RequireRole("SuperAdmin", "BandCoordinator"));
    options.AddPolicy("SuperAdminOnly", p =>
        p.RequireRole("SuperAdmin"));
});

// ── App Services ──────────────────────────────────────────────────────────────
builder.Services.Configure<AppSettings>(builder.Configuration.GetSection("App"));
builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("Email"));
builder.Services.Configure<NotificationSettings>(builder.Configuration.GetSection("Notifications"));
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddScoped<IScheduleService, ScheduleService>();
builder.Services.AddScoped<IHolidayService, HolidayService>();
builder.Services.AddHostedService<SessionGeneratorService>();

// QRZ callsign lookup. Credentials go in user-secrets (dev) or Qrz__Username / Qrz__Password (prod).
builder.Services.Configure<QrzSettings>(builder.Configuration.GetSection("Qrz"));
builder.Services.AddHttpClient(QrzLookupService.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddSingleton<ICallsignLookupService, QrzLookupService>();

builder.Services.AddControllersWithViews();

var app = builder.Build();

// ── Migrate + Seed ────────────────────────────────────────────────────────────
await app.SeedDatabaseAsync();

// ── Middleware Pipeline ───────────────────────────────────────────────────────
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.UseStaticFiles();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
