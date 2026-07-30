using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Fincheck.Application.DependencyInjection;
using Fincheck.Infrastructure;
using Fincheck.Infrastructure.Identity;
using Fincheck.Infrastructure.Options;
using Fincheck.Infrastructure.Persistence;
using Fincheck.Infrastructure.Seed;
using Fincheck.Web.Components;
using Fincheck.Web.Components.Account;
using Fincheck.Web.Endpoints;
using Fincheck.Web.Tenancy;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.Configure<Microsoft.AspNetCore.Components.Server.CircuitOptions>(options =>
{
    options.DetailedErrors = builder.Environment.IsDevelopment();
    options.DisconnectedCircuitRetentionPeriod = TimeSpan.FromMinutes(3);
    options.JSInteropDefaultCallTimeout = TimeSpan.FromSeconds(60);
});

// Persist DP keys so auth cookies survive process restarts (avoids phantom "logged in" UI then Login?ReturnUrl=...).
var keysPath = Path.Combine(builder.Environment.ContentRootPath, "Data", "dp-keys");
Directory.CreateDirectory(keysPath);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
    .SetApplicationName("Fincheck.Web");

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

var keycloakOptions = builder.Configuration.GetSection(KeycloakOptions.SectionName).Get<KeycloakOptions>()
                      ?? new KeycloakOptions();
if (keycloakOptions.IsConfigured)
{
    authenticationBuilder.AddOpenIdConnect("Keycloak", keycloakOptions.DisplayName, options =>
    {
        options.Authority = keycloakOptions.Authority;
        options.ClientId = keycloakOptions.ClientId;
        options.ClientSecret = keycloakOptions.ClientSecret;
        options.ResponseType = OpenIdConnectResponseType.Code;
        options.SaveTokens = true;
        options.GetClaimsFromUserInfoEndpoint = true;
        options.CallbackPath = keycloakOptions.CallbackPath;
        options.SignedOutCallbackPath = keycloakOptions.SignedOutCallbackPath;
        options.RequireHttpsMetadata = keycloakOptions.RequireHttpsMetadata;
        options.MapInboundClaims = false;
        options.TokenValidationParameters.NameClaimType = "preferred_username";
        options.Scope.Add("openid");
        options.Scope.Add("profile");
        options.Scope.Add("email");

        if (!string.IsNullOrWhiteSpace(keycloakOptions.MetadataAddress))
        {
            var metadata = keycloakOptions.MetadataAddress.Trim();
            var metadataIsHttps = metadata.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            if (keycloakOptions.RequireHttpsMetadata && !metadataIsHttps)
            {
                // Evita crash OIDC: RequireHttpsMetadata=true com MetadataAddress http://...
                // Discovery cai no Authority HTTPS.
            }
            else
            {
                options.MetadataAddress = metadata;
            }
        }
    });
}

var allowInsecureHttp = builder.Environment.IsDevelopment()
    || builder.Configuration.GetValue("DisableHttpsRedirection", false);
var cookieSecurePolicy = allowInsecureHttp
    ? CookieSecurePolicy.SameAsRequest
    : CookieSecurePolicy.Always;

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.ReturnUrlParameter = "ReturnUrl";
    options.Cookie.Name = ".AspNetCore.Identity.Application";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = cookieSecurePolicy;
    options.ExpireTimeSpan = TimeSpan.FromHours(12);
    options.SlidingExpiration = true;
    options.Events.OnRedirectToLogin = context =>
    {
        // API callers get 401; browser navigations keep the Identity login redirect.
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
});

builder.Services.AddAuthorization();
builder.Services.AddAntiforgery(options =>
{
    // SameAsRequest when DisableHttpsRedirection (Docker HTTP local); Always behind real HTTPS.
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = cookieSecurePolicy;
});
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
    if (!app.Configuration.GetValue("DisableHttpsRedirection", false))
        app.UseHttpsRedirection();
}

// Auth must run before antiforgery so Identity cookies are available to Blazor/components.
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.UseMiddleware<TenantResolutionMiddleware>();

// Canonicalize bare host URLs (http://host:port → http://host:port/) so <base href="/"> and
// root-relative navigation resolve the same way in all browsers.
app.Use(async (context, next) =>
{
    if (HttpMethods.IsGet(context.Request.Method)
        && context.Request.Path == PathString.Empty)
    {
        var qs = context.Request.QueryString.HasValue ? context.Request.QueryString.Value : string.Empty;
        context.Response.Redirect(context.Request.PathBase + "/" + qs, permanent: false);
        return;
    }

    await next();
});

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
