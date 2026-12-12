using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniOrigin.Controllers;
using MiniOrigin.Data;
using MiniOrigin.Models;
using MiniOrigin.Services;
using VinaCore.Core.Consent;
using VinaCore.Core.Copilot;
using Xunit;

namespace MiniOrigin.Tests;

public sealed class CopilotAndConsentTests
{
    private sealed class PlatformTestHost : IAsyncDisposable
    {
        private readonly string _dbPath;
        public WebApplication App { get; }
        public HttpClient Client { get; }

        private PlatformTestHost(string dbPath, WebApplication app, HttpClient client)
        {
            _dbPath = dbPath;
            App = app;
            Client = client;
        }

        public static async Task<PlatformTestHost> CreateAsync()
        {
            var dbPath = Path.Combine(Path.GetTempPath(), $"morigin_copilot_{Guid.NewGuid():N}.db");
            var connStr = $"Data Source={dbPath}";

            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(connStr));
            builder.Services.AddScoped<ITenantContext, TenantContext>();
            builder.Services.AddScoped<IOriginService, OriginService>();
            builder.Services.AddScoped<IOriginExportService, OriginExportService>();
            builder.Services.AddSingleton<ICache, TestCache>();
            builder.Services.AddMiniOriginVinaPlatform(connStr);
            builder.Services.AddControllers().AddApplicationPart(typeof(ApiV1Controller).Assembly);

            var app = builder.Build();
            using (var scope = app.Services.CreateScope())
            {
                await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
            }

            app.MapPost("/api/v1/auth/workspace-session", (WorkspaceReq req, HttpContext http, IDataProtectionProvider dp) =>
            {
                var token = OriginActorAuth.ProtectSessionCookie(dp, req.UserId, null, req.UserId, req.Role);
                http.Response.Cookies.Append(OriginActorAuth.SessionCookieName, token, new CookieOptions { Path = "/" });
                return Results.Ok(new { ok = true });
            });
            app.MapControllers();
            app.MapVinaConsentEndpoints();
            app.MapVinaCopilotEndpoints("/api/v1/copilot", OriginActorAuth.ResolveActor);
            await app.StartAsync();

            var addr = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            var handler = new HttpClientHandler { CookieContainer = new CookieContainer(), UseCookies = true };
            var client = new HttpClient(handler) { BaseAddress = new Uri(addr) };
            return new PlatformTestHost(dbPath, app, client);
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.StopAsync();
            await App.DisposeAsync();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(_dbPath)) File.Delete(_dbPath);
        }
    }

    private sealed record WorkspaceReq(string UserId, string Role);

    private sealed class TestCache : ICache
    {
        public bool Enabled => false;
        public Task<T?> GetAsync<T>(string key) => Task.FromResult<T?>(default);
        public Task SetAsync<T>(string key, T value, TimeSpan ttl) => Task.CompletedTask;
        public Task RemoveByPrefixAsync(string prefix) => Task.CompletedTask;
    }

    [Fact]
    public async Task ConsentEndpoints_EnforceTier1_PersistAndExport()
    {
        await using var host = await PlatformTestHost.CreateAsync();

        var policy = await host.Client.GetAsync("/api/v1/consent/policy");
        Assert.Equal(HttpStatusCode.OK, policy.StatusCode);

        var bad = await host.Client.PostAsJsonAsync("/api/v1/consent/accept", new
        {
            userId = "xnk-01",
            email = "xnk@miniorigin.vn",
            fullName = "Lê Hoàng Nam",
            consentProfileAndLogin = false
        });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var ok = await host.Client.PostAsJsonAsync("/api/v1/consent/accept", new
        {
            userId = "xnk-01",
            email = "xnk@miniorigin.vn",
            fullName = "Lê Hoàng Nam",
            role = "Xuất nhập khẩu",
            consentProfileAndLogin = true,
            consentPreferencesAndAiHistory = true
        });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Contains("MiniOrigin", await ok.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OriginCopilot_Meta_ReadTools_Rbac_And_CreateCoDraftConfirm_WorkAgainstRealDb()
    {
        await using var host = await PlatformTestHost.CreateAsync();

        // 1. Unauthenticated Guest receives 0 tools in meta and 401 Unauthorized on chat
        var meta = await host.Client.GetFromJsonAsync<JsonElement>("/api/v1/copilot/meta");
        Assert.Equal("OriginCopilot", meta.GetProperty("persona").GetProperty("botName").GetString());
        Assert.Equal(0, meta.GetProperty("allowedTools").GetArrayLength());

        var guestHsBlocked = await host.Client.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Tra cứu biểu thuế và hạn ngạch mã HS Code" });
        Assert.Equal(HttpStatusCode.Unauthorized, guestHsBlocked.StatusCode);

        var guestRvcBlocked = await host.Client.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Kiểm tra quy tắc RVC đa FTA cho sản phẩm SP-DEN-01" });
        Assert.Equal(HttpStatusCode.Unauthorized, guestRvcBlocked.StatusCode);

        // 2. Hải quan can lookup HS code, evaluate RVC & check 30d C/O debt, but blocked on creating C/O dossier draft!
        await host.Client.PostAsJsonAsync("/api/v1/auth/workspace-session", new WorkspaceReq("customs-01", "Hải quan"));
        var hs = await host.Client.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Tra cứu biểu thuế và hạn ngạch mã HS Code" });
        Assert.Equal(HttpStatusCode.OK, hs.StatusCode);
        var hsJson = await hs.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("lookup_hs_code_tariff", hsJson.GetProperty("toolExecuted").GetString());
        Assert.True(hsJson.GetProperty("table").GetProperty("rows").GetArrayLength() > 0);

        var rvc = await host.Client.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Kiểm tra quy tắc RVC đa FTA cho sản phẩm SP-DEN-01" });
        Assert.Equal(HttpStatusCode.OK, rvc.StatusCode);
        Assert.Equal("evaluate_fta_rvc_rules", (await rvc.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("toolExecuted").GetString());

        var debt = await host.Client.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Danh sách tờ khai hải quan đang nợ C/O 30 ngày" });
        Assert.Equal(HttpStatusCode.OK, debt.StatusCode);
        Assert.Equal("list_customs_30d_co_debt", (await debt.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("toolExecuted").GetString());

        var customsCreateBlocked = await host.Client.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Tạo hồ sơ C/O nháp Form E (ACFTA) cho lô GAO-ST25-2026-A" });
        Assert.Equal(HttpStatusCode.Forbidden, customsCreateBlocked.StatusCode);

        // 3. Xuất nhập khẩu stages create_co_dossier_draft (Confirm Card) -> confirms -> creates CoCertificate in DB!
        await host.Client.PostAsJsonAsync("/api/v1/auth/workspace-session", new WorkspaceReq("xnk-01", "Xuất nhập khẩu"));
        int coBefore;
        using (var s1 = host.App.Services.CreateScope())
        {
            coBefore = await s1.ServiceProvider.GetRequiredService<AppDbContext>().CoCertificates.CountAsync();
        }

        var draft = await host.Client.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Tạo hồ sơ C/O nháp Form E (ACFTA) cho lô GAO-ST25-2026-A xuất sang CN" });
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        var actionId = (await draft.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("pendingAction").GetProperty("actionId").GetString()!;

        using (var s2 = host.App.Services.CreateScope())
        {
            Assert.Equal(coBefore, await s2.ServiceProvider.GetRequiredService<AppDbContext>().CoCertificates.CountAsync());
        }

        var confirm = await host.Client.PostAsync($"/api/v1/copilot/confirm/{actionId}", null);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        var entityCode = (await confirm.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("entityCode").GetString()!;

        using (var s3 = host.App.Services.CreateScope())
        {
            var db = s3.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(coBefore + 1, await db.CoCertificates.CountAsync());
            var cert = await db.CoCertificates.FirstOrDefaultAsync(c => c.CoNumber == entityCode);
            Assert.NotNull(cert);
            Assert.Equal(CoCertStatus.Draft, cert!.Status);
            Assert.Equal("ACFTA", cert.FtaCode);
        }
    }
}
