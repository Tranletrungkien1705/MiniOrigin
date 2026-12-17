using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniOrigin.Controllers;
using MiniOrigin.Data;
using MiniOrigin.Endpoints;
using MiniOrigin.Models;
using MiniOrigin.Services;
using Xunit;

namespace MiniOrigin.Tests;

public sealed class DomainWorkflowE2ETests
{
    private sealed class E2EHost : IAsyncDisposable
    {
        private readonly string _dbPath;
        public WebApplication App { get; }
        public HttpClient GuestClient { get; }
        public HttpClient AuthedClient { get; }

        private E2EHost(string dbPath, WebApplication app, HttpClient guestClient, HttpClient authedClient)
        {
            _dbPath = dbPath;
            App = app;
            GuestClient = guestClient;
            AuthedClient = authedClient;
        }

        public static async Task<E2EHost> CreateAsync()
        {
            var dbPath = Path.Combine(Path.GetTempPath(), $"morigin_e2e_{Guid.NewGuid():N}.db");
            var connStr = $"Data Source={dbPath}";

            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(connStr));
            builder.Services.AddScoped<ITenantContext, TenantContext>();
            builder.Services.AddScoped<IOriginService, OriginService>();
            builder.Services.AddScoped<IOriginExportService, OriginExportService>();
            builder.Services.AddSingleton<ICache, TestCache>();

            var gatePolicy = new AuthorizationPolicyBuilder()
                .RequireAssertion(c => c.User.Identities.Any(i => i.IsAuthenticated))
                .Build();

            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
            builder.Services.AddAuthorization(o =>
            {
                o.DefaultPolicy = gatePolicy;
                o.FallbackPolicy = gatePolicy;
            });
            builder.Services.AddControllers(o => o.Filters.Add(new AuthorizeFilter(gatePolicy)))
                .AddApplicationPart(typeof(ApiV1Controller).Assembly);

            var app = builder.Build();
            string apiKey;
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await Seeder.SeedAsync(db);
                apiKey = (await db.Orgs.FirstAsync(o => o.IsActive)).ApiKey;
            }

            app.UseAuthentication();
            app.Use(async (ctx, next) =>
            {
                var key = ctx.Request.Headers["X-Api-Key"].FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(key))
                {
                    using var lookup = app.Services.CreateScope();
                    var ldb = lookup.ServiceProvider.GetRequiredService<AppDbContext>();
                    var org = await ldb.Orgs.FirstOrDefaultAsync(o => o.ApiKey == key && o.IsActive);
                    if (org != null)
                    {
                        ctx.RequestServices.GetRequiredService<ITenantContext>().OrgId = org.Id;
                        var apiKeyIdentity = new ClaimsIdentity(new[] { new Claim("org_id", org.Id.ToString()), new Claim("auth_method", "apikey") }, "ApiKey");
                        if (ctx.User.Identity?.IsAuthenticated == true) ctx.User.AddIdentity(apiKeyIdentity);
                        else ctx.User = new ClaimsPrincipal(apiKeyIdentity);
                    }
                }
                await next();
            });
            app.UseAuthorization();
            app.MapControllers();
            app.MapCoRvcCalculatorEndpoints(connStr);
            await app.StartAsync();

            var addr = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            var guestClient = new HttpClient { BaseAddress = new Uri(addr) };
            var authedClient = new HttpClient { BaseAddress = new Uri(addr) };
            authedClient.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
            return new E2EHost(dbPath, app, guestClient, authedClient);
        }

        public async ValueTask DisposeAsync()
        {
            GuestClient.Dispose();
            AuthedClient.Dispose();
            await App.StopAsync();
            await App.DisposeAsync();
            SqliteConnection.ClearAllPools();
            if (File.Exists(_dbPath)) File.Delete(_dbPath);
        }
    }

    private sealed class TestCache : ICache
    {
        public bool Enabled => false;
        public Task<T?> GetAsync<T>(string key) => Task.FromResult<T?>(default);
        public Task SetAsync<T>(string key, T value, TimeSpan ttl) => Task.CompletedTask;
        public Task RemoveByPrefixAsync(string prefix) => Task.CompletedTask;
    }

    [Fact]
    public async Task Guest_UnauthenticatedRequests_Return401Unauthorized()
    {
        await using var host = await E2EHost.CreateAsync();

        var getCos = await host.GuestClient.GetAsync("/api/v1/co-certificates");
        Assert.Equal(HttpStatusCode.Unauthorized, getCos.StatusCode);

        var postCo = await host.GuestClient.PostAsJsonAsync("/api/v1/co-certificates", new { formType = "Form E", ftaCode = "ACFTA", productName = "Test", hsCode = "9405.21.90", fobTotalValue = 1000m });
        Assert.Equal(HttpStatusCode.Unauthorized, postCo.StatusCode);

        var verifyHs = await host.GuestClient.PostAsJsonAsync("/api/v1/co-certificates/1/verify-hs", new { hsCode = "9405.21.90" });
        Assert.Equal(HttpStatusCode.Unauthorized, verifyHs.StatusCode);

        var issueCo = await host.GuestClient.PostAsJsonAsync("/api/v1/co-certificates/1/issue", new { actor = "Guest" });
        Assert.Equal(HttpStatusCode.Unauthorized, issueCo.StatusCode);

        var rejectCo = await host.GuestClient.PostAsJsonAsync("/api/v1/co-certificates/1/reject", new { reason = "Test" });
        Assert.Equal(HttpStatusCode.Unauthorized, rejectCo.StatusCode);

        var exportXlsx = await host.GuestClient.GetAsync("/api/v1/export/origin.xlsx");
        Assert.Equal(HttpStatusCode.Unauthorized, exportXlsx.StatusCode);

        var exportPdf = await host.GuestClient.GetAsync("/api/v1/export/origin.pdf");
        Assert.Equal(HttpStatusCode.Unauthorized, exportPdf.StatusCode);

        var coRvcCalc = await host.GuestClient.PostAsJsonAsync("/api/v1/co-rvc/calculate", new { fobUsd = 10000m, vnmUsd = 4000m });
        Assert.Equal(HttpStatusCode.Unauthorized, coRvcCalc.StatusCode);
    }

    [Fact]
    public async Task OriginBusinessWorkflow_CoDossier_HsCodeRulesCheck_IssueRevoke_And_PdfExcelExports()
    {
        await using var host = await E2EHost.CreateAsync();

        // 1. Create C/O Dossier
        var createRes = await host.AuthedClient.PostAsJsonAsync("/api/v1/co-certificates", new
        {
            formType = "Form E",
            ftaCode = "ACFTA",
            lotCode = "E2E-LOT-LED-26",
            productName = "Đèn bàn LED xuất khẩu E2E",
            hsCode = "9405.21.90",
            destinationCountry = "CN",
            fobTotalValue = 20000m,
            notes = "E2E C/O Workflow"
        });
        Assert.Equal(HttpStatusCode.OK, createRes.StatusCode);
        var createJson = await createRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(createJson.GetProperty("ok").GetBoolean());
        var coId = createJson.GetProperty("id").GetInt32();
        Assert.True(coId > 0);

        // Update C/O dossier checklist (6/6 items)
        var dossierRes = await host.AuthedClient.PostAsJsonAsync($"/api/v1/co-certificates/{coId}/dossier", new
        {
            commercialInvoice = true,
            packingList = true,
            billOfLading = true,
            bomRvcTable = true,
            supplierDeclaration = true,
            processFlowchart = true
        });
        Assert.Equal(HttpStatusCode.OK, dossierRes.StatusCode);

        // 2. HS Code Rules Check + Verify HS + RVC Calculation
        var lookupRes = await host.AuthedClient.GetAsync("/api/v1/hs-codes/lookup?q=9405&ftaCode=ACFTA&fobValue=20000");
        Assert.Equal(HttpStatusCode.OK, lookupRes.StatusCode);
        var lookupJson = await lookupRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Array, lookupJson.ValueKind);
        Assert.True(lookupJson.GetArrayLength() > 0);

        var verifyHsRes = await host.AuthedClient.PostAsJsonAsync($"/api/v1/co-certificates/{coId}/verify-hs", new
        {
            hsCode = "9405.21.90",
            actor = "Kiểm tra viên E2E"
        });
        Assert.Equal(HttpStatusCode.OK, verifyHsRes.StatusCode);
        var hsCert = (await verifyHsRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("cert");
        Assert.Equal((int)CoCertStatus.HsCodeVerified, hsCert.GetProperty("status").GetInt32());

        var rvcRes = await host.AuthedClient.PostAsJsonAsync($"/api/v1/co-certificates/{coId}/calculate-rvc", new
        {
            fobTotalValue = 20000m,
            vnmTotalValue = 6000m,
            vomTotalValue = 14000m,
            criterion = "RVC"
        });
        Assert.Equal(HttpStatusCode.OK, rvcRes.StatusCode);
        var rvcCert = (await rvcRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("cert");
        Assert.Equal(70m, rvcCert.GetProperty("calculatedRvcPct").GetDecimal());
        Assert.Equal((int)CoCertStatus.RvcCalculated, rvcCert.GetProperty("status").GetInt32());

        // 3. Approve -> Issue C/O
        var approveRes = await host.AuthedClient.PostAsJsonAsync($"/api/v1/co-certificates/{coId}/approve", new { actor = "Trưởng phòng XNK" });
        Assert.Equal(HttpStatusCode.OK, approveRes.StatusCode);
        Assert.Equal((int)CoCertStatus.Approved, (await approveRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("cert").GetProperty("status").GetInt32());

        var issueRes = await host.AuthedClient.PostAsJsonAsync($"/api/v1/co-certificates/{coId}/issue", new { actor = "Phòng Thương mại" });
        Assert.Equal(HttpStatusCode.OK, issueRes.StatusCode);
        var issuedCert = (await issueRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("cert");
        Assert.Equal((int)CoCertStatus.Issued, issuedCert.GetProperty("status").GetInt32());
        Assert.StartsWith("VN-FE-", issuedCert.GetProperty("coNumber").GetString());

        // 4. PDF & Excel Export checks (valid magic bytes %PDF- and PK)
        var coPdfRes = await host.AuthedClient.GetAsync($"/api/v1/export/co/{coId}/certificate.pdf");
        Assert.Equal(HttpStatusCode.OK, coPdfRes.StatusCode);
        var coPdfBytes = await coPdfRes.Content.ReadAsByteArrayAsync();
        Assert.True(coPdfBytes.Length > 100);
        Assert.Equal((byte)'%', coPdfBytes[0]);
        Assert.Equal((byte)'P', coPdfBytes[1]);
        Assert.Equal((byte)'D', coPdfBytes[2]);
        Assert.Equal((byte)'F', coPdfBytes[3]);

        var dossierPdfRes = await host.AuthedClient.GetAsync($"/api/v1/export/co/{coId}/dossier.pdf");
        Assert.Equal(HttpStatusCode.OK, dossierPdfRes.StatusCode);
        var dossierPdfBytes = await dossierPdfRes.Content.ReadAsByteArrayAsync();
        Assert.Equal((byte)'%', dossierPdfBytes[0]);
        Assert.Equal((byte)'P', dossierPdfBytes[1]);

        var originXlsxRes = await host.AuthedClient.GetAsync("/api/v1/export/origin.xlsx");
        Assert.Equal(HttpStatusCode.OK, originXlsxRes.StatusCode);
        var xlsxBytes = await originXlsxRes.Content.ReadAsByteArrayAsync();
        Assert.True(xlsxBytes.Length > 100);
        Assert.Equal((byte)'P', xlsxBytes[0]);
        Assert.Equal((byte)'K', xlsxBytes[1]);

        var originPdfRes = await host.AuthedClient.GetAsync("/api/v1/export/origin.pdf");
        Assert.Equal(HttpStatusCode.OK, originPdfRes.StatusCode);
        var originPdfBytes = await originPdfRes.Content.ReadAsByteArrayAsync();
        Assert.Equal((byte)'%', originPdfBytes[0]);
        Assert.Equal((byte)'P', originPdfBytes[1]);

        // 5. Revoke Issued C/O
        var revokeRes = await host.AuthedClient.PostAsJsonAsync($"/api/v1/co-certificates/{coId}/reject", new { reason = "Thu hồi kiểm tra E2E" });
        Assert.Equal(HttpStatusCode.OK, revokeRes.StatusCode);
        var revokedCert = (await revokeRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("cert");
        Assert.Equal((int)CoCertStatus.Revoked, revokedCert.GetProperty("status").GetInt32());

        var getAfterRevoke = await host.AuthedClient.GetFromJsonAsync<JsonElement>($"/api/v1/co-certificates/{coId}");
        Assert.Equal((int)CoCertStatus.Revoked, getAfterRevoke.GetProperty("status").GetInt32());
    }
}
