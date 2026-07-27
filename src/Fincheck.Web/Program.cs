using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Fincheck.Application.DependencyInjection;
using Fincheck.Infrastructure;
using Fincheck.Infrastructure.Identity;
using Fincheck.Infrastructure.Persistence;
using Fincheck.Infrastructure.Seed;
using Fincheck.Web.Components;
using Fincheck.Web.Components.Account;
using Fincheck.Web.Endpoints;
using Fincheck.Web.Tenancy;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<IdentityUserAccessor>();
builder.Services.AddScoped<IdentityRedirectManager>();
builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

var authenticationBuilder = builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = IdentityConstants.ApplicationScheme;
        options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
    });
authenticationBuilder.AddIdentityCookies();
authenticationBuilder.AddFincheckApiKeyAuthentication();

builder.Services.AddAuthorization();
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Configuration["ContentRoot"] = builder.Environment.ContentRootPath;

// Only pin an absolute SQLite path when SQLite is actually in use.
var configuredCs = builder.Configuration.GetConnectionString("DefaultConnection") ?? string.Empty;
var useSqlite = builder.Configuration.GetValue("Database:UseSqlite", false)
                || configuredCs.Contains("Data Source=", StringComparison.OrdinalIgnoreCase)
                || configuredCs.Contains("DataSource=", StringComparison.OrdinalIgnoreCase)
                || configuredCs.Contains("Filename=", StringComparison.OrdinalIgnoreCase);

if (useSqlite)
{
    var dataDir = Path.Combine(builder.Environment.ContentRootPath, "Data");
    Directory.CreateDirectory(dataDir);
    var dbPath = Path.Combine(dataDir, "app.db");
    builder.Configuration["ConnectionStrings:DefaultConnection"] = $"Data Source={dbPath};Cache=Shared";
}

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = false; // demo-friendly
        options.Password.RequireNonAlphanumeric = false;
    })
    .AddEntityFrameworkStores<FincheckDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.AddScoped<IEmailSender<ApplicationUser>, IdentityEmailSenderBridge>();
builder.Services.AddScoped<Fincheck.Web.Tenancy.BlazorTenantInitializer>();
builder.Services.AddScoped<Fincheck.Application.Abstractions.ITenantResolver, Fincheck.Web.Tenancy.BlazorTenantResolver>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseAntiforgery();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TenantResolutionMiddleware>();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapAdditionalIdentityEndpoints();
app.MapFincheckApi();
app.MapPublicApi();

using (var scope = app.Services.CreateScope())
{
    var seeder = scope.ServiceProvider.GetRequiredService<DemoDataSeeder>();
    await seeder.SeedAsync();
}

app.Run();
