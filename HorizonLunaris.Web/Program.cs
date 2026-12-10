using HorizonLunaris.Web.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using System;
using System.IO;

var builder = WebApplication.CreateBuilder(args);


var keyDirectory = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    ".horizonlunaris",
    "auth-keys");

Directory.CreateDirectory(keyDirectory);


builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/");
});
builder.Services.AddControllersWithViews();

builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<AuthenticationCookieHandler>();

var baseUrl = builder.Configuration["Api:BaseUrl"]
            ?? throw new InvalidOperationException("Api:BaseUrl is not configured.");

builder.Services
    .AddHttpClient<IHorizonApiClient, HorizonApiClient>(client =>
    {
        client.BaseAddress = new Uri(baseUrl);
    })
    .AddHttpMessageHandler<AuthenticationCookieHandler>();

//builder.Services.AddDistributedMemoryCache();
//builder.Services.AddSession();

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/Denied";
        options.Cookie.Name = "HorizonLunaris.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
    });

builder.Services.AddDataProtection()
    .SetApplicationName("HorizonLunaris.SharedAuth")
    .PersistKeysToFileSystem(new DirectoryInfo(keyDirectory));

builder.Services.AddAuthorization();

// The AccountController uses CreateClient("HorizonLunarisApi") for login.
builder.Services.AddHttpClient("HorizonLunarisApi", client =>
{
    client.BaseAddress = new Uri(baseUrl);
});

// Existing typed API client for Razor Pages.
builder.Services.AddHttpClient<IHorizonApiClient, HorizonApiClient>(client =>
{
    client.BaseAddress = new Uri(baseUrl);
});

var app = builder.Build();

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

//app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapRazorPages();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller}/{action}/{id?}");

app.Run();