using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MiniOrigin.Data;
using MiniOrigin.Endpoints;
using MiniOrigin.Models;
using MiniOrigin.Services;
using Serilog;
using VinaCore.Core.Auth;
using VinaCore.Core.Security;
using VinaCore.Core.Consent;
using VinaCore.Core.Copilot;

JwtSecurityTokenHandler.DefaultMapInboundClaims = false;
LowMemPdfWriter.EnsureFontResolver();
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
FleetObs.ConfigureLogger("miniorigin");

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();
builder.WebHost.UseUrls($"http://0.0.0.0:{Environment.GetEnvironmentVariable("PORT") ?? "8080"}");

var conn = Environment.GetEnvironmentVariable("CONNECTION_STRING")
    ?? builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=miniorigin.db";
var usePostgres = DbUtil.IsPostgres(conn);
builder.Services.AddDbContext<AppDbContext>(o =>
{
    if (usePostgres) o.UseNpgsql(DbUtil.ToNpgsql(conn));
    else o.UseSqlite(conn);
});
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddScoped<IOriginService, OriginService>();
builder.Services.AddScoped<IOriginExportService, OriginExportService>();
builder.Services.AddMiniOriginVinaPlatform(conn);
builder.Services.AddHttpClient();
var ssoAuthority = Environment.GetEnvironmentVariable("SSO_AUTHORITY")?.Trim().TrimEnd('/');
if (string.IsNullOrWhiteSpace(ssoAuthority))
{
    if (builder.Environment.IsProduction())
        throw new InvalidOperationException("SSO_AUTHORITY chưa được cấu hình (bắt buộc ở môi trường Production).");
    ssoAuthority = "https://minisso-pw2f.onrender.com"; // chỉ dùng cho Development
}
var ssoClientSecret = Environment.GetEnvironmentVariable("SSO_CLIENT_SECRET") ?? string.Empty;
if (string.IsNullOrEmpty(ssoClientSecret))
    Log.Warning("SSO_CLIENT_SECRET is not set; legacy password SSO flow is disabled.");

static bool IsPublicPath(PathString p) =>
    !p.StartsWithSegments("/api") ||
    p.StartsWithSegments("/api/auth") ||
    p.StartsWithSegments("/api/v1/auth") ||
    p.StartsWithSegments("/api/v1/consent") ||
    p.StartsWithSegments("/api/v1/copilot") ||
    p.StartsWithSegments("/api/verify") ||
    p.StartsWithSegments("/api/public") ||
    p.StartsWithSegments("/api/trace") ||
    p.StartsWithSegments("/api/v1/public") ||
    p.StartsWithSegments("/api/v1/trace");

static bool IsPublicRoute(PathString p) =>
    IsPublicPath(p) || p.StartsWithSegments("/health") || p.StartsWithSegments("/healthz");

var gatePolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
    .RequireAssertion(c =>
    {
        if (c.User.Identities.Any(i => i.IsAuthenticated)) return true;
        var http = c.Resource switch
        {
            HttpContext h => h,
            Microsoft.AspNetCore.Mvc.Filters.AuthorizationFilterContext f => f.HttpContext,
            _ => null
        };
        return http != null && IsPublicRoute(http.Request.Path);
    })
    .Build();

builder.Services.AddCors(o => o.AddPolicy("MiniOriginCors", p => p
    .SetIsOriginAllowed(origin =>
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var u)) return false;
        if (u.Host is "localhost" or "127.0.0.1") return !builder.Environment.IsProduction();
        var allowed = (Environment.GetEnvironmentVariable("CORS_ALLOWED_HOSTS") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return u.Scheme == "https" && allowed.Contains(u.Host, StringComparer.OrdinalIgnoreCase);
    })
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.Authority = ssoAuthority;
    o.RequireHttpsMetadata = ssoAuthority.StartsWith("https");
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = ssoAuthority,
        ValidateAudience = false,
        ValidateLifetime = true,
        NameClaimType = "name",
        RoleClaimType = "role"
    };
    o.Events = new JwtBearerEvents
    {
        OnMessageReceived = ctx =>
        {
            if (string.IsNullOrEmpty(ctx.Token) && ctx.Request.Cookies.TryGetValue("vc_access_token", out var cookieToken))
                ctx.Token = cookieToken;
            return Task.CompletedTask;
        }
    };
});
builder.Services.AddAuthorization(o =>
{
    o.DefaultPolicy = gatePolicy;
    o.FallbackPolicy = gatePolicy;
});
builder.Services.AddSingleton<StartupSeedState>();
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    o.KnownNetworks.Clear();
    o.KnownProxies.Clear();
});
builder.Services.AddFleetObs();
builder.Services.AddControllers(o => o.Filters.Add(new Microsoft.AspNetCore.Mvc.Authorization.AuthorizeFilter(gatePolicy)));

var app = builder.Build();
app.UseForwardedHeaders();
// Dedicated existing Lot and CO list read routes; no old policy auto-init or API key fallback.
foreach(var strictRoute in OriginStrictRecordWorkspace.Routes(ssoAuthority,conn,app.Configuration))
    app.UseVinaStrictWorkspaceRead(strictRoute);
foreach(var strictRoute in OriginStrictEpcisWorkspace.Routes(ssoAuthority,conn,app.Configuration))
    app.UseVinaStrictWorkspaceRead(strictRoute);
app.Use(OriginStrictRecordWorkspace.HoldUnknownAsync);

var seedState = app.Services.GetRequiredService<StartupSeedState>();
if (usePostgres && !app.Environment.IsEnvironment("Testing"))
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        _ = Task.Run(async () =>
        {
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    await using var startupLock = await VinaCore.Core.Data.VinaSafeMigrator.LockStartupAsync(conn, "miniorigin");
                    using var scope = app.Services.CreateScope();
                    await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
                    seedState.MarkReady();
                    Log.Information("MiniOrigin PostgreSQL background seeding completed.");
                    break;
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "MiniOrigin PostgreSQL seeding attempt {Attempt} failed.", attempt);
                    if (attempt < 3) await Task.Delay(3000);
                    else seedState.MarkFailed(ex);
                }
            }
        });
    });
}
else
{
    await using var startupLock = await VinaCore.Core.Data.VinaSafeMigrator.LockStartupAsync(conn, "miniorigin");
    using var scope = app.Services.CreateScope();
    await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    seedState.MarkReady();
}

app.UseFleetObs();
FleetObs.ReportLicense(ssoAuthority, "miniorigin");
app.UseCors("MiniOriginCors");
app.UseVinaSsoSilentRefresh();
app.UseAuthentication();

app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api") && !ctx.Request.Path.StartsWithSegments("/api/auth"))
        await seedState.WaitReadyAsync(ctx.RequestAborted);
    await next();
});

// API key: header authenticates (must match an active Org); cookie only resolves tenant.
app.Use(async (ctx, next) =>
{
    var headerKey = ctx.Request.Headers["X-Api-Key"].FirstOrDefault();
    var key = headerKey;
    if (string.IsNullOrWhiteSpace(key)) ctx.Request.Cookies.TryGetValue(TenantContext.CookieName, out key);
    if (TenantContext.IsBlockedSampleKey(key, app.Environment.EnvironmentName)) key = null;
    if (!string.IsNullOrWhiteSpace(key))
    {
        using var lookup = app.Services.CreateScope();
        var ldb = lookup.ServiceProvider.GetRequiredService<AppDbContext>();
        var org = await ldb.Orgs.FirstOrDefaultAsync(o => o.ApiKey == key && o.IsActive);
        if (org != null)
        {
            ctx.RequestServices.GetRequiredService<ITenantContext>().OrgId = org.Id;
            if (!string.IsNullOrWhiteSpace(headerKey))
            {
                var apiKeyIdentity = new ClaimsIdentity(new[] { new Claim("org_id", org.Id.ToString()), new Claim("auth_method", "apikey") }, "ApiKey");
                if (ctx.User.Identity?.IsAuthenticated == true) ctx.User.AddIdentity(apiKeyIdentity);
                else ctx.User = new ClaimsPrincipal(apiKeyIdentity);
            }
        }
    }
    await next();
});

app.UseAuthorization();
app.Use(MiniOrigin.Services.AccessRules.Run);
app.Use(MiniOrigin.Services.SessionTenant.InvokeAsync);

// Lưu đụng nhau hoặc vướng khóa trong cơ sở dữ liệu: báo 409 dễ hiểu thay cho lỗi 500.
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (Microsoft.EntityFrameworkCore.DbUpdateException ex) when (!ctx.Response.HasStarted)
    {
        app.Logger.LogWarning(ex, "Không lưu được dữ liệu: {Path}", ctx.Request.Path);
        ctx.Response.StatusCode = StatusCodes.Status409Conflict;
        await ctx.Response.WriteAsJsonAsync(new { error = ex is Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException
            ? "Dữ liệu vừa được người khác thay đổi. Hãy tải lại rồi thử lại."
            : "Không lưu được: dữ liệu bị trùng mã, thiếu bản ghi liên quan hoặc đang được chứng từ khác sử dụng." });
    }
});

// Tạo, sửa, xóa, chuyển tổ chức và đổi khóa API chỉ dành cho quản trị viên.
app.Use(async (ctx, next) =>
{
    if (!HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method) && !HttpMethods.IsOptions(ctx.Request.Method)
        && (ctx.Request.Path.StartsWithSegments("/api/orgs") || ctx.Request.Path.StartsWithSegments("/api/v1/orgs"))
        && !ctx.User.Claims.Any(c => (c.Type is "role" or ClaimTypes.Role) && (c.Value.ToUpperInvariant() is "ADMIN" or "SUPERADMIN" or "SYSTEMTENANTADMIN")))
    {
        ctx.Response.StatusCode = ctx.User.Identities.Any(i => i.IsAuthenticated) ? StatusCodes.Status403Forbidden : StatusCodes.Status401Unauthorized;
        await ctx.Response.WriteAsJsonAsync(new { error = "Chỉ quản trị viên được quản lý tổ chức." });
        return;
    }
    await next();
});

app.MapGet("/api/whoami", (ClaimsPrincipal u) => Results.Ok(new
{
    app = "miniorigin",
    sub = u.FindFirst("sub")?.Value,
    name = u.Identity?.Name ?? u.FindFirst("name")?.Value,
    email = u.FindFirst("email")?.Value,
    tenant = u.FindFirst("tenant")?.Value,
    roles = u.FindAll("role").Select(c => c.Value)
})).RequireAuthorization();

app.MapVinaSsoAuthEndpoints(o =>
{
    o.Authority = ssoAuthority;
    o.LegacyPasswordClientSecret = ssoClientSecret;
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/healthz", () => Results.Ok(new { status = "ok", seeded = seedState.IsReady })).AllowAnonymous();
app.MapGet("/api/summary", async (IOriginService svc) =>
{
    var d = await svc.DashboardAsync();
    return Results.Ok(new { lots = d.Lots, events = d.Events, ctes = d.Ctes, glns = d.Glns });
}).RequireAuthorization();

app.MapGet("/api/trace/{code}", async (string code, IOriginService svc) =>
{
    var t = await svc.TraceByCodeAsync(code);
    if (t == null) return Results.NotFound(new { error = "Không tìm thấy mã lô." });
    object Map(LotTrace x) => new
    {
        code = x.Lot.Code, product = x.Lot.ProductName, origin = x.Lot.OriginGln?.Name,
        events = x.Events.Select(e => new { e.Ev.CteName, e.Ev.BizStep, when = e.Ev.EventTime, at = e.Ev.GlnName, e.Ev.Operator, kde = e.Kdes.Select(k => new { k.Label, k.Value, k.Unit }) }),
        parents = x.Parents.Select(Map)
    };
    return Results.Ok(Map(t));
}).AllowAnonymous();

app.MapPost("/api/orgs/register", async (RegisterOrgDto dto, AppDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(dto.Name)) return Results.BadRequest(new { error = "Cần Name." });
    var org = new Org { Code = "ORG-" + Guid.NewGuid().ToString("N")[..4].ToUpperInvariant(), Name = dto.Name.Trim(), ApiKey = "origin_" + Guid.NewGuid().ToString("N") };
    db.Orgs.Add(org); await db.SaveChangesAsync();
    return Results.Ok(new { orgId = org.Id, apiKey = org.ApiKey });
}).RequireAuthorization(p => p.RequireRole("Admin", "SuperAdmin"));

app.MapPost("/api/import/glns", async (List<ImportGlnDto> rows, AppDbContext db, ITenantContext tc) =>
{
    if (rows == null || rows.Count == 0) return Results.BadRequest(new { error = "Không có dữ liệu." });
    int added = 0, skipped = 0;
    var orgId = tc.OrgId;
    var existCodes = db.Glns.Where(g => g.OrgId == orgId).Select(g => g.Code).ToHashSet();
    foreach (var row in rows)
    {
        if (string.IsNullOrWhiteSpace(row.Code)) { skipped++; continue; }
        if (existCodes.Contains(row.Code.Trim())) { skipped++; continue; }
        db.Glns.Add(new Gln { OrgId = orgId, Code = row.Code.Trim(), Name = row.Name?.Trim() ?? row.Code.Trim(), Type = GlnType.Store, Address = row.Address });
        existCodes.Add(row.Code.Trim()); added++;
    }
    await db.SaveChangesAsync();
    return Results.Ok(new { added, skipped, total = added + skipped });
}).RequireAuthorization();

app.MapPost("/api/import/products", async (List<ImportOriginProdDto> rows, AppDbContext db, ITenantContext tc) =>
{
    if (rows == null || rows.Count == 0) return Results.BadRequest(new { error = "Không có dữ liệu." });
    int added = 0, skipped = 0;
    var orgId = tc.OrgId;
    var existCodes = db.Products.Where(p => p.OrgId == orgId).Select(p => p.Code).ToHashSet();
    foreach (var row in rows)
    {
        if (string.IsNullOrWhiteSpace(row.Code)) { skipped++; continue; }
        if (existCodes.Contains(row.Code.Trim())) { skipped++; continue; }
        db.Products.Add(new Product { OrgId = orgId, Code = row.Code.Trim(), Name = row.Name?.Trim() ?? row.Code.Trim(), Unit = row.Unit });
        existCodes.Add(row.Code.Trim()); added++;
    }
    await db.SaveChangesAsync();
    return Results.Ok(new { added, skipped, total = added + skipped });
}).RequireAuthorization();

app.MapPost("/api/import/lots", async (List<ImportLotDto> rows, AppDbContext db, ITenantContext tc) =>
{
    if (rows == null || rows.Count == 0) return Results.BadRequest(new { error = "Không có dữ liệu." });
    int added = 0, skipped = 0;
    var orgId = tc.OrgId;
    var existCodes = db.Lots.Where(l => l.OrgId == orgId).Select(l => l.Code).ToHashSet();
    foreach (var row in rows)
    {
        if (string.IsNullOrWhiteSpace(row.Code)) { skipped++; continue; }
        var code = row.Code.Trim();
        if (existCodes.Contains(code)) { skipped++; continue; }
        int? prodId = null; string prodName = row.ProductName ?? code;
        if (!string.IsNullOrWhiteSpace(row.ProductCode))
        {
            var prod = db.Products.FirstOrDefault(p => p.OrgId == orgId && p.Code == row.ProductCode.Trim());
            if (prod != null) { prodId = prod.Id; prodName = prod.Name; }
        }
        int? glnId = null;
        if (!string.IsNullOrWhiteSpace(row.GlnCode))
        {
            var gln = db.Glns.FirstOrDefault(g => g.OrgId == orgId && g.Code == row.GlnCode.Trim());
            glnId = gln?.Id;
        }
        db.Lots.Add(new Lot { OrgId = orgId, Code = code, ProductId = prodId, ProductName = prodName, OriginGlnId = glnId, Quantity = 1, Unit = "chiếc", Status = LotStatus.Shipped });
        existCodes.Add(code); added++;
    }
    await db.SaveChangesAsync();
    return Results.Ok(new { added, skipped, total = added + skipped });
}).RequireAuthorization();

app.MapPost("/api/v1/auth/workspace-session", (
    OriginWorkspaceReq req,
    HttpContext http,
    IDataProtectionProvider dp) =>
{
    // Ngoài Development không cho tự khai vai trò: chỉ trả vai trò thật của phiên SSO.
    if (!app.Environment.IsDevelopment())
    {
        var actor = OriginActorAuth.ResolveActor(http);
        return Results.Ok(new { ok = true, userId = actor.UserId, fullName = actor.FullName, roles = actor.Roles });
    }
    var role = string.IsNullOrWhiteSpace(req.Role) ? "Xuất nhập khẩu" : req.Role.Trim();
    var userId = string.IsNullOrWhiteSpace(req.UserId) ? $"origin-{role.ToLowerInvariant().Replace(" ", "-")}" : req.UserId.Trim();
    var fullName = string.IsNullOrWhiteSpace(req.FullName) ? $"Chuyên viên {role}" : req.FullName.Trim();
    var token = OriginActorAuth.ProtectSessionCookie(dp, userId, req.Email, fullName, role);
    http.Response.Cookies.Append(OriginActorAuth.SessionCookieName, token, new CookieOptions
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        Secure = http.Request.IsHttps,
        Path = "/",
        Expires = DateTimeOffset.UtcNow.AddHours(12)
    });
    return Results.Ok(new { ok = true, userId, fullName, role, roles = OriginActorAuth.MapRole(role) });
});

app.MapControllers();
app.MapCoRvcCalculatorEndpoints(conn);
app.MapVinaConsentEndpoints();
app.MapVinaCopilotEndpoints("/api/v1/copilot", OriginActorAuth.ResolveActor);
app.MapFallbackToFile("index.html").AllowAnonymous();
app.Run();

record RegisterOrgDto(string Name);
record ImportGlnDto(string? Code, string? Name, string? Address);
record ImportOriginProdDto(string? Code, string? Name, string? Unit);
record ImportLotDto(string? Code, string? ProductCode, string? ProductName, string? GlnCode);
record OriginWorkspaceReq(string? UserId, string? Email, string? FullName, string? Role);

sealed class StartupSeedState
{
    private readonly TaskCompletionSource _tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool IsReady { get; private set; }
    public void MarkReady() { IsReady = true; _tcs.TrySetResult(); }
    public void MarkFailed(Exception ex) { _tcs.TrySetException(ex); }
    public async Task WaitReadyAsync(CancellationToken ct)
    {
        if (IsReady) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(20));
        await _tcs.Task.WaitAsync(cts.Token);
    }
}
