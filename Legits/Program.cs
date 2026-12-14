using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Infrastructure;
using Legits.Models;
using Legits.Services;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' belum diatur.");

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure(maxRetryCount: 6, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null)));

builder.Services
    .AddIdentity<AppUser, IdentityRole>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 8;
        o.Password.RequireDigit = true;
        o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = true;
        o.Password.RequireNonAlphanumeric = true;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        o.SignIn.RequireConfirmedAccount = false;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders()
    .AddErrorDescriber<IndonesianIdentityErrorDescriber>();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/akun/masuk";
    o.LogoutPath = "/akun/keluar";
    o.AccessDeniedPath = "/akun/masuk";
    o.Cookie.Name = "legits.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.ExpireTimeSpan = TimeSpan.FromDays(14);
    o.SlidingExpiration = true;
});

builder.Services.AddAntiforgery(o =>
{
    o.Cookie.Name = "legits.af";
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});

builder.Services.AddControllersWithViews(o =>
{
    var m = o.ModelBindingMessageProvider;
    m.SetValueMustNotBeNullAccessor(_ => "Wajib diisi.");
    m.SetMissingBindRequiredValueAccessor(_ => "Wajib diisi.");
    m.SetAttemptedValueIsInvalidAccessor((v, _) => $"Nilai '{v}' tidak valid.");
    m.SetValueIsInvalidAccessor(v => $"Nilai '{v}' tidak valid.");
    m.SetValueMustBeANumberAccessor(_ => "Harus berupa angka.");
    m.SetUnknownValueIsInvalidAccessor(_ => "Nilai tidak valid.");
    m.SetNonPropertyAttemptedValueIsInvalidAccessor(v => $"Nilai '{v}' tidak valid.");
    m.SetNonPropertyUnknownValueIsInvalidAccessor(() => "Nilai tidak valid.");
    m.SetNonPropertyValueMustBeANumberAccessor(() => "Harus berupa angka.");
    m.SetMissingKeyOrValueAccessor(() => "Wajib diisi.");
    m.SetMissingRequestBodyRequiredValueAccessor(() => "Data tidak boleh kosong.");
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<BatchService>();
builder.Services.AddScoped<ImageService>();
builder.Services.AddScoped<ShopService>();
builder.Services.AddScoped<PicksService>();
builder.Services.AddScoped<ReviewService>();
builder.Services.AddSingleton<EmailSender>();
builder.Services.AddSingleton<DemoBatchRefresher>();

var app = builder.Build();

await DbInitializer.InitializeAsync(app.Services, app.Configuration, app.Logger);

var idCulture = new CultureInfo("id-ID");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(idCulture),
    SupportedCultures = [idCulture],
    SupportedUICultures = [idCulture]
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error");
    app.UseHsts();
}

// Ping "Always On" dari Azure dijawab langsung supaya tidak membangunkan database.
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Headers.UserAgent == "AlwaysOn") return;
    await next();
});

app.UseStatusCodePagesWithReExecute("/error/{0}");
app.UseHttpsRedirection();

app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "DENY";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

if (app.Configuration.GetValue("Database:SeedDemo", true))
{
    var demo = app.Services.GetRequiredService<DemoBatchRefresher>();
    app.Use(async (ctx, next) =>
    {
        // Hanya untuk alamat yang memang ada, bukan permintaan asal dari pemindai internet.
        if (ctx.GetEndpoint() is not null) await demo.RunIfDueAsync();
        await next();
    });
}

app.MapStaticAssets();
app.MapControllers().WithStaticAssets();

app.Run();

public partial class Program;
