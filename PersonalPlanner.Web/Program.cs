using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.AIProviders;
using PersonalPlanner.Infrastructure.Authentication;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.Identity;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;
var env = builder.Environment;
var config = builder.Configuration;
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 2_400_000);
services.AddControllersWithViews(x => x.Filters.Add<PlannerErrors>());
services.AddProblemDetails();
services.AddDbContext<PlannerDb>((sp, options) =>
{
    var connection = sp.GetRequiredService<IConfiguration>().GetConnectionString("DefaultConnection");
    if (string.IsNullOrWhiteSpace(connection))
        connection = sp.GetRequiredService<IHostEnvironment>().IsDevelopment() ? PlannerDesignFactory.LocalConnection :
            throw new InvalidOperationException("Configure ConnectionStrings:DefaultConnection.");
    options.UseSqlServer(connection);
});
services.AddSingleton(TimeProvider.System);
services.AddIdentity<PlannerUser, IdentityRole>(options =>
{
    options.Password.RequiredLength = 8;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireDigit = true;
    options.User.RequireUniqueEmail = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
}).AddEntityFrameworkStores<PlannerDb>().AddDefaultTokenProviders();
services.Configure<DataProtectionTokenProviderOptions>(x => x.TokenLifespan = TimeSpan.FromHours(2));
services.ConfigureApplicationCookie(x =>
{
    x.Cookie.Name = "__Host-Planner";
    x.Cookie.HttpOnly = true;
    x.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    x.Cookie.SameSite = SameSiteMode.Lax;
    x.LoginPath = "/account/login";
    x.AccessDeniedPath = "/account/denied";
    x.SlidingExpiration = true;
    x.ExpireTimeSpan = TimeSpan.FromHours(12);
    x.Events.OnValidatePrincipal = async context =>
    {
        await SecurityStampValidator.ValidatePrincipalAsync(context);
        if (context.Principal is null) return;
        var users = context.HttpContext.RequestServices.GetRequiredService<UserManager<PlannerUser>>();
        var user = await users.GetUserAsync(context.Principal);
        if (user is null || user.Disabled || await users.IsLockedOutAsync(user)) context.RejectPrincipal();
    };
});
services.Configure<SecurityStampValidatorOptions>(x =>
{
    x.ValidationInterval = TimeSpan.Zero;
    x.OnRefreshingPrincipal = context =>
    {
        if (context.CurrentPrincipal?.FindFirst("sid") is { } session &&
            context.NewPrincipal?.Identity is ClaimsIdentity identity)
            identity.AddClaim(session);
        return Task.CompletedTask;
    };
});
services.AddAntiforgery(x =>
{
    x.HeaderName = "X-CSRF-TOKEN";
    x.Cookie.Name = "__Host-PlannerCsrf";
    x.Cookie.SameSite = SameSiteMode.Strict;
    x.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});
services.AddOptions<JwtOptions>().BindConfiguration("Jwt").PostConfigure(x =>
{
    if (string.IsNullOrWhiteSpace(x.SigningKey) && env.IsDevelopment())
        x.SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
}).Validate(x => !string.IsNullOrWhiteSpace(x.Issuer) && !string.IsNullOrWhiteSpace(x.Audience)
    && x.AccessTokenExpirationMinutes is > 0 and <= 60 && x.RefreshTokenExpirationDays is > 0 and <= 30
    && x.RememberExpirationDays >= x.RefreshTokenExpirationDays && x.RememberExpirationDays <= 90
    && SecurityConfig.ValidKey(x.SigningKey), "Jwt signing key must be base64 with at least 32 random bytes.").ValidateOnStart();
services.AddAuthentication().AddJwtBearer();
services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme).Configure<IOptions<JwtOptions>>((options, jwt) =>
{
    options.MapInboundClaims = false;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = jwt.Value.Issuer, ValidateAudience = true, ValidAudience = jwt.Value.Audience,
        ValidateIssuerSigningKey = true, IssuerSigningKey = jwt.Value.Key, ValidateLifetime = true, RequireExpirationTime = true,
        RequireSignedTokens = true, ValidAlgorithms = [SecurityAlgorithms.HmacSha256], ClockSkew = TimeSpan.Zero,
        NameClaimType = "sub", RoleClaimType = "role"
    };
    options.Events = new JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            var manager = context.HttpContext.RequestServices.GetRequiredService<UserManager<PlannerUser>>();
            var id = context.Principal?.FindFirstValue("sub");
            var user = id is null ? null : await manager.FindByIdAsync(id);
            if (user is null || user.Disabled || await manager.IsLockedOutAsync(user)
                || context.Principal?.FindFirstValue("sst") != user.SecurityStamp) context.Fail("Inactive session");
        }
    };
});
services.AddAuthorization(x =>
{
    x.AddPolicy("Api", p => p.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme).RequireAuthenticatedUser());
    x.AddPolicy("ManageSystem", p => p.RequireRole("Admin"));
});
services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.OnRejected = async (ctx, token) =>
    {
        await Results.Problem("Hãy thử lại sau.", statusCode: 429, title: "Quá nhiều yêu cầu").ExecuteAsync(ctx.HttpContext);
    };
    options.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy("ai", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.FindFirstValue("sub") ?? ctx.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy("planning", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));
});
services.AddOptions<AiOptions>().BindConfiguration("Ai").Validate(x => x.Provider is "Mock" or "OpenAI" or "Gemini"
    && x.TimeoutSeconds is >= 5 and <= 180 && x.MaxOutputTokens is >= 500 and <= 25000
    && x.MaxRequestsPerUserPerDay is >= 1 and <= 100 && x.HistoryRetentionDays is >= 7 and <= 365).ValidateOnStart();
services.Configure<MailOptions>(config.GetSection("Mail"));
services.AddHttpClient("OpenAI", (sp, client) =>
{
    client.BaseAddress = new Uri("https://api.openai.com/");
    client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<AiOptions>>().Value.TimeoutSeconds);
    client.MaxResponseContentBufferSize = 1_000_000;
});
services.AddScoped<OpenAiProvider>();
services.AddHttpClient("Gemini", (sp, client) =>
{
    client.BaseAddress = new Uri("https://generativelanguage.googleapis.com/");
    client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<AiOptions>>().Value.TimeoutSeconds);
    client.MaxResponseContentBufferSize = 1_000_000;
})
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
    .RedactLoggedHeaders(["x-goog-api-key"]);
services.AddScoped<GeminiProvider>();
services.AddScoped<MockAiProvider>();
services.AddScoped<IAiProvider>(sp => sp.GetRequiredService<IOptions<AiOptions>>().Value.Provider switch
{
    "OpenAI" => sp.GetRequiredService<OpenAiProvider>(),
    "Gemini" => sp.GetRequiredService<GeminiProvider>(),
    _ => sp.GetRequiredService<MockAiProvider>()
});
services.AddScoped<AiSchedules>();
services.AddScoped<PlanningAssistant>();
services.AddScoped<PlanningContext>();
services.AddScoped<PlannerSchedules>();
services.AddScoped<Accounts>();
services.AddScoped<JwtSessions>();
services.AddScoped<CurrentUser>();
services.AddScoped<AccountMail>();
services.AddScoped<Productivity>();
services.AddScoped<StudyContent>();
services.AddSingleton<ReportFiles>();
services.AddHostedService<PlannerRetention>();
services.AddOpenApi(x =>
{
    x.AddDocumentTransformer((doc, context, ct) =>
    {
        doc.Info.Title = "Personal Planner API";
        doc.Components ??= new OpenApiComponents();
        doc.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        doc.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT" };
        return Task.CompletedTask;
    });
    x.AddOperationTransformer((operation, context, ct) =>
    {
        if (context.Description.ActionDescriptor.EndpointMetadata.OfType<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()
            .Any(x => x.Policy == "Api"))
            operation.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer")] = [] }];
        return Task.CompletedTask;
    });
});

var app = builder.Build();
if (!env.IsDevelopment()) app.UseHsts();
app.UseExceptionHandler("/error");
app.UseStatusCodePages(async context =>
{
    var http = context.HttpContext;
    if (http.Request.Path.StartsWithSegments("/api"))
        await Results.Problem(statusCode: http.Response.StatusCode).ExecuteAsync(http);
});
app.UseHttpsRedirection();
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["Referrer-Policy"] = "no-referrer";
    headers["X-Frame-Options"] = "DENY";
    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    headers["Content-Security-Policy"] = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'self'; object-src 'none'";
    await next();
});
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
app.MapControllerRoute("areas", "{area:exists}/{controller=Overview}/{action=Index}/{id?}");
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
if (env.IsDevelopment() || config.GetValue<bool>("Database:EnableApiDocs"))
{
    app.MapOpenApi();
    app.MapGet("/api-docs", () => Results.Redirect("/api-docs.html"));
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
    if (config.GetValue<bool>("Database:MigrateOnStartup", env.IsDevelopment()))
        await db.Database.MigrateAsync();
    await BootstrapRoles.RunAsync(scope.ServiceProvider, config);
}
app.Run();

public partial class Program;
