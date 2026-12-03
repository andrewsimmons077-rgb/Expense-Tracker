using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;
using ExpenseTracker.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
// Requests are small JSON documents; refuse anything over 1 MB instead of buffering it.
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 1024 * 1024);

// The desktop app passes its process id; otherwise this is the hosted website (or local development).
var desktopParentPid = int.TryParse(builder.Configuration["Desktop:ParentPid"], out var pid) ? pid : (int?)null;
var hosted = desktopParentPid is null && !builder.Environment.IsDevelopment();

// PostgreSQL for the hosted / dev setup; SQLite (a single file) for the desktop app.
var useSqlite = string.Equals(builder.Configuration["Database:Provider"], "Sqlite", StringComparison.OrdinalIgnoreCase);
// Controllers depend on AppDbContext; each provider has its own subclass with its own migrations.
if (useSqlite)
    builder.Services.AddDbContext<AppDbContext, SqliteAppDbContext>(o => o.UseSqlite(builder.Configuration.GetConnectionString("Sqlite")));
else
    builder.Services.AddDbContext<AppDbContext, PostgresAppDbContext>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("Default")));

var jwtSection = builder.Configuration.GetSection("Jwt");
builder.Services.Configure<JwtOptions>(jwtSection);
var jwt = jwtSection.Get<JwtOptions>()!;
if (Encoding.UTF8.GetByteCount(jwt.Key) < 32)
    throw new InvalidOperationException("Jwt:Key must be at least 32 bytes.");
// The key in appsettings.json is public (it's in the repository), so a hosted site must set its own.
if (hosted && jwt.Key.StartsWith("CHANGE-ME", StringComparison.Ordinal))
    throw new InvalidOperationException("Set a secret Jwt:Key (app setting Jwt__Key) before running in production.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        o.Events = new JwtBearerEvents { OnTokenValidated = SessionValidator.ValidateAsync };
    });
builder.Services.AddAuthorization();

builder.Services.AddSingleton<TokenService>();
builder.Services.AddScoped<IncomeService>();
builder.Services.AddScoped<BalanceLedger>();
// Set by the desktop app so the API exits along with it.
if (desktopParentPid is { } parentPid)
    builder.Services.AddHostedService(sp => ActivatorUtilities.CreateInstance<ParentProcessWatcher>(sp, parentPid));
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();

// Slows down password guessing: each IP address gets 10 sign-in / sign-up / password-change attempts a minute.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = (ctx, _) => new ValueTask(Results.Problem(
        title: "Too many attempts. Please wait a minute and try again.",
        statusCode: StatusCodes.Status429TooManyRequests).ExecuteAsync(ctx.HttpContext));
    o.AddPolicy("auth", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

// Azure App Service terminates HTTPS and forwards requests; trust its headers for the real client IP and scheme.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

// Creates the database on first run and applies new migrations after an update (keeping existing data).
using (var scope = app.Services.CreateScope())
{
    DatabaseMigrator.Migrate(
        scope.ServiceProvider.GetRequiredService<AppDbContext>(),
        scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Database"));
}

if (desktopParentPid is null) app.UseForwardedHeaders();
// Bad requests (e.g. a body over the size limit) keep their own status code instead of becoming a 500.
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError
});
if (hosted) app.UseHsts();
app.Use(async (ctx, next) =>
{
    var headers = ctx.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "DENY";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    // Only this site's own scripts may run, so injected script can't read the sign-in token.
    // Styles allow 'unsafe-inline' because Angular adds component styles at runtime.
    // GitHub's API is used by the download page to find the latest installer.
    headers.ContentSecurityPolicy = ContentSecurityPolicy;
    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
    headers["Cross-Origin-Opener-Policy"] = "same-origin";
    await next();
});
// In the desktop build the Angular app is published into wwwroot and served from the same origin as the API.
var serveClient = app.Environment.WebRootPath is { } webRoot && File.Exists(Path.Combine(webRoot, "index.html"));
if (serveClient)
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
if (serveClient) app.MapFallbackToFile("index.html");

app.Run();

public partial class Program
{
    private const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; " +
        "font-src 'self'; connect-src 'self' https://api.github.com; object-src 'none'; base-uri 'self'; " +
        "form-action 'self'; frame-ancestors 'none'";
}
