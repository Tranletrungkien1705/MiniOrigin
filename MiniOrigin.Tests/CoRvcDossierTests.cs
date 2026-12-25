using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MiniOrigin.Endpoints;
using Xunit;

namespace MiniOrigin.Tests;

public sealed class CoRvcDossierTests
{
    private sealed class CoRvcTestHost : IAsyncDisposable
    {
        private readonly string _dbPath;
        public WebApplication App { get; }
        public HttpClient Client { get; }

        private CoRvcTestHost(string dbPath, WebApplication app, HttpClient client)
        {
            _dbPath = dbPath;
            App = app;
            Client = client;
        }

        public static async Task<CoRvcTestHost> CreateAsync()
        {
            var dbPath = Path.Combine(Path.GetTempPath(), $"morigin_corvc_{Guid.NewGuid():N}.db");
            var connStr = $"Data Source={dbPath}";

            var builder = WebApplication.CreateBuilder();
            builder.Services.AddScoped<MiniOrigin.Data.ITenantContext, MiniOrigin.Data.TenantContext>();
            builder.WebHost.UseUrls("http://127.0.0.1:0");

            var app = builder.Build();
            app.MapCoRvcCalculatorEndpoints(connStr);
            await app.StartAsync();

            var addr = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            var client = new HttpClient { BaseAddress = new Uri(addr) };
            return new CoRvcTestHost(dbPath, app, client);
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.StopAsync();
            await App.DisposeAsync();
            SqliteConnection.ClearAllPools();
            if (File.Exists(_dbPath)) File.Delete(_dbPath);
        }
    }

    [Fact]
    public async Task SummaryAndDossiers_SeededAcrossAllFiveFtas_AndSupportsFiltering()
    {
        await using var host = await CoRvcTestHost.CreateAsync();

        var summaryRes = await host.Client.GetAsync("/api/v1/co-rvc/summary");
        Assert.Equal(HttpStatusCode.OK, summaryRes.StatusCode);
        var summary = await summaryRes.Content.ReadFromJsonAsync<JsonElement>();

        Assert.True(summary.GetProperty("totalDossiers").GetInt32() >= 10);
        Assert.True(summary.GetProperty("meetsRvcCount").GetInt32() > 0);
        Assert.True(summary.GetProperty("totalTariffSavingsUsd").GetDecimal() > 0m);
        Assert.True(summary.GetProperty("pendingIssueCount").GetInt32() > 0);

        var listRes = await host.Client.GetFromJsonAsync<JsonElement>("/api/v1/co-rvc/dossiers");
        var items = listRes.GetProperty("items").EnumerateArray().ToList();
        Assert.True(items.Count >= 10);

        var forms = items.Select(x => x.GetProperty("ftaForm").GetString()).ToHashSet();
        Assert.Contains("Form E (ACFTA)", forms);
        Assert.Contains("Form D (ATIGA)", forms);
        Assert.Contains("EUR.1 (EVFTA)", forms);
        Assert.Contains("CPTPP", forms);
        Assert.Contains("Form AK (AKFTA)", forms);

        // Filter by FTA form
        var evftaRes = await host.Client.GetFromJsonAsync<JsonElement>("/api/v1/co-rvc/dossiers?ftaForm=EUR.1%20(EVFTA)");
        var evftaItems = evftaRes.GetProperty("items").EnumerateArray().ToList();
        Assert.NotEmpty(evftaItems);
        Assert.All(evftaItems, x => Assert.Equal("EUR.1 (EVFTA)", x.GetProperty("ftaForm").GetString()));

        // Filter by status
        var lowRes = await host.Client.GetFromJsonAsync<JsonElement>("/api/v1/co-rvc/dossiers?status=Rejected_LowRvc");
        var lowItems = lowRes.GetProperty("items").EnumerateArray().ToList();
        Assert.NotEmpty(lowItems);
        Assert.All(lowItems, x => Assert.Equal("Rejected_LowRvc", x.GetProperty("status").GetString()));
    }

    [Fact]
    public async Task CalculateEndpoint_ComputesExactBuildDown_BuildUp_AndCtcChecks()
    {
        await using var host = await CoRvcTestHost.CreateAsync();

        // Build-Down: (100000 - 52000) / 100000 * 100 = 48.00%
        // Build-Up: (24000 + 8000 + 5000 + 6000) / 100000 * 100 = 43.00%
        var res = await host.Client.PostAsJsonAsync("/api/v1/co-rvc/calculate", new
        {
            fobUsd = 100000m,
            vnmUsd = 52000m,
            vomUsd = 24000m,
            directLaborUsd = 8000m,
            overheadUsd = 5000m,
            profitUsd = 6000m,
            ftaForm = "Form E (ACFTA)",
            method = "BuildDown",
            finishedHsCode = "940542",
            nonOriginatingHsCodes = "854141, 850440",
            ctcRule = "CTH",
            mfnRatePct = 12m,
            ftaRatePct = 0m
        });

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(48.00m, json.GetProperty("rvcBuildDownPct").GetDecimal());
        Assert.Equal(43.00m, json.GetProperty("rvcBuildUpPct").GetDecimal());
        Assert.Equal(48.00m, json.GetProperty("effectiveRvcPct").GetDecimal());
        Assert.True(json.GetProperty("meetsRvcThreshold").GetBoolean());
        Assert.Equal(12000m, json.GetProperty("tariffSavingsUsd").GetDecimal());

        var ctc = json.GetProperty("ctcCheck");
        Assert.True(ctc.GetProperty("evaluated").GetBoolean());
        Assert.True(ctc.GetProperty("passed").GetBoolean());
        Assert.Equal("CTH", ctc.GetProperty("rule").GetString());
        Assert.Equal(5, json.GetProperty("ftaComparisons").GetArrayLength());

        // CTC conflict test: same 4-digit heading 7306 fails CTH
        var conflictRes = await host.Client.PostAsJsonAsync("/api/v1/co-rvc/calculate", new
        {
            fobUsd = 50000m,
            vnmUsd = 35000m,
            vomUsd = 8000m,
            directLaborUsd = 3000m,
            overheadUsd = 2000m,
            profitUsd = 1000m,
            ftaForm = "CPTPP",
            method = "BuildUp",
            finishedHsCode = "730630",
            nonOriginatingHsCodes = "730619",
            ctcRule = "CTH"
        });

        Assert.Equal(HttpStatusCode.OK, conflictRes.StatusCode);
        var cJson = await conflictRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(30.00m, cJson.GetProperty("rvcBuildDownPct").GetDecimal());
        Assert.Equal(28.00m, cJson.GetProperty("rvcBuildUpPct").GetDecimal());
        Assert.Equal(28.00m, cJson.GetProperty("effectiveRvcPct").GetDecimal());
        Assert.False(cJson.GetProperty("meetsRvcThreshold").GetBoolean());
        Assert.False(cJson.GetProperty("ctcCheck").GetProperty("passed").GetBoolean());
        Assert.False(cJson.GetProperty("qualifiedOverall").GetBoolean());
    }

    [Fact]
    public async Task LowRvcDossier_BlockedOnIssueWith400_UntilCtcOverrideVerified()
    {
        await using var host = await CoRvcTestHost.CreateAsync();

        // Create low-RVC dossier: (50000 - 36000) / 50000 = 28% (< 40%) without CTC verified
        var createRes = await host.Client.PostAsJsonAsync("/api/v1/co-rvc/dossiers", new
        {
            ftaForm = "Form E (ACFTA)",
            productName = "Phôi ống thép mạ kẽm thử nghiệm",
            hsCode = "730630",
            nonOriginatingHsCodes = "730619",
            fobUsd = 50000m,
            vnmUsd = 36000m,
            method = "BuildDown",
            ctcRule = "CTH",
            ctcVerified = false
        });
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var created = await createRes.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetInt32();
        Assert.Equal(28.00m, created.GetProperty("rvcPct").GetDecimal());
        Assert.False(created.GetProperty("meetsThreshold").GetBoolean());

        // Attempt to issue e-C/O -> MUST be blocked with HTTP 400
        var blocked = await host.Client.PostAsJsonAsync($"/api/v1/co-rvc/dossiers/{id}/issue-eco", new { });
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        var blockedJson = await blocked.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("RVC_BELOW_THRESHOLD", blockedJson.GetProperty("code").GetString());

        // Verify CTC override -> then issue e-C/O succeeds with SHA-256 + audit diff
        var ctcOk = await host.Client.PostAsJsonAsync($"/api/v1/co-rvc/dossiers/{id}/verify-ctc", new
        {
            verified = true,
            ctcRule = "CC",
            note = "Đã xác minh chuyển đổi Chương hợp lệ"
        });
        Assert.Equal(HttpStatusCode.OK, ctcOk.StatusCode);

        var issued = await host.Client.PostAsJsonAsync($"/api/v1/co-rvc/dossiers/{id}/issue-eco", new { });
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        var issuedJson = await issued.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrWhiteSpace(issuedJson.GetProperty("ecoNumber").GetString()));
        Assert.Equal(64, issuedJson.GetProperty("sha256Hash").GetString()!.Length);
        Assert.Equal("Issued_eCO", issuedJson.GetProperty("dossier").GetProperty("status").GetString());
    }

    [Fact]
    public async Task ValidDossier_IssueEco_ReturnsSha256AndAuditDiff_AndBatchIssueSkipsLowRvc()
    {
        await using var host = await CoRvcTestHost.CreateAsync();

        // Create 2 valid dossiers (>= 40%) and 1 low-RVC dossier (< 40%)
        var valid1 = await (await host.Client.PostAsJsonAsync("/api/v1/co-rvc/dossiers", new
        {
            ftaForm = "EUR.1 (EVFTA)",
            productName = "Cà phê rang xay đặc sản xuất EU",
            hsCode = "090121",
            nonOriginatingHsCodes = "760720",
            fobUsd = 80000m,
            vnmUsd = 20000m, // RVC = 75%
            method = "BuildDown",
            ctcRule = "CTSH",
            autoVerify = true
        })).Content.ReadFromJsonAsync<JsonElement>();

        var valid2 = await (await host.Client.PostAsJsonAsync("/api/v1/co-rvc/dossiers", new
        {
            ftaForm = "Form D (ATIGA)",
            productName = "Hạt điều rang muối xuất Thái Lan",
            hsCode = "080132",
            nonOriginatingHsCodes = "731021",
            fobUsd = 60000m,
            vnmUsd = 18000m, // RVC = 70%
            method = "BuildDown",
            ctcRule = "CTH",
            autoVerify = true
        })).Content.ReadFromJsonAsync<JsonElement>();

        var invalidLow = await (await host.Client.PostAsJsonAsync("/api/v1/co-rvc/dossiers", new
        {
            ftaForm = "Form AK (AKFTA)",
            productName = "Bo mạch nhập linh kiện 75%",
            hsCode = "853400",
            nonOriginatingHsCodes = "853400",
            fobUsd = 40000m,
            vnmUsd = 30000m, // RVC = 25%
            method = "BuildDown",
            ctcRule = "CTH",
            ctcVerified = false
        })).Content.ReadFromJsonAsync<JsonElement>();

        var valid1Id = valid1.GetProperty("id").GetInt32();
        var valid2Id = valid2.GetProperty("id").GetInt32();
        var invalidLowId = invalidLow.GetProperty("id").GetInt32();

        // Single issue valid1 -> check ecoNumber, SHA-256 hash & before/after auditDiff
        var issueRes = await host.Client.PostAsJsonAsync($"/api/v1/co-rvc/dossiers/{valid1Id}/issue-eco", new
        {
            actor = "Nguyễn Văn Kiểm",
            note = "Cấp e-C/O EUR.1 hợp lệ"
        });
        Assert.Equal(HttpStatusCode.OK, issueRes.StatusCode);
        var issueJson = await issueRes.Content.ReadFromJsonAsync<JsonElement>();

        var ecoNo = issueJson.GetProperty("ecoNumber").GetString()!;
        var sha256 = issueJson.GetProperty("sha256Hash").GetString()!;
        Assert.StartsWith("VN-EUR1-", ecoNo);
        Assert.Equal(64, sha256.Length);

        var diff = issueJson.GetProperty("auditDiff");
        Assert.Equal("Verified", diff.GetProperty("before").GetProperty("status").GetString());
        Assert.Equal("Issued_eCO", diff.GetProperty("after").GetProperty("status").GetString());
        Assert.Equal(ecoNo, diff.GetProperty("after").GetProperty("ecoNumber").GetString());
        Assert.Equal(sha256, diff.GetProperty("after").GetProperty("sha256Hash").GetString());

        // Batch issue across [valid1 (already issued), valid2 (eligible), invalidLow (blocked)]
        var batchRes = await host.Client.PostAsJsonAsync("/api/v1/co-rvc/dossiers/batch-issue", new
        {
            ids = new[] { valid1Id, valid2Id, invalidLowId },
            actor = "Trưởng phòng XNK"
        });
        Assert.Equal(HttpStatusCode.OK, batchRes.StatusCode);
        var batchJson = await batchRes.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(3, batchJson.GetProperty("totalRequested").GetInt32());
        Assert.Equal(1, batchJson.GetProperty("issuedCount").GetInt32());
        Assert.Equal(2, batchJson.GetProperty("skippedCount").GetInt32());

        var issuedArr = batchJson.GetProperty("issued").EnumerateArray().ToList();
        Assert.Single(issuedArr);
        Assert.Equal(valid2Id, issuedArr[0].GetProperty("id").GetInt32());
        Assert.StartsWith("VN-FD-", issuedArr[0].GetProperty("ecoNumber").GetString()!);

        // Confirm persistence on valid2 and non-issuance on invalidLow
        var v2Check = await host.Client.GetFromJsonAsync<JsonElement>($"/api/v1/co-rvc/dossiers/{valid2Id}");
        Assert.Equal("Issued_eCO", v2Check.GetProperty("status").GetString());
        Assert.False(string.IsNullOrWhiteSpace(v2Check.GetProperty("sha256Hash").GetString()));

        var lowCheck = await host.Client.GetFromJsonAsync<JsonElement>($"/api/v1/co-rvc/dossiers/{invalidLowId}");
        Assert.NotEqual("Issued_eCO", lowCheck.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, lowCheck.GetProperty("ecoNumber").ValueKind);
    }
}
