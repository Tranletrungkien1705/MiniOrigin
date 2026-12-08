using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Controllers;
using MiniOrigin.Data;
using MiniOrigin.Models;
using MiniOrigin.Services;
using Xunit;

namespace MiniOrigin.Tests;

public class Wave23OriginTests
{
    private static async Task<(AppDbContext db, OriginService svc, OriginExportService exp, ApiV1Controller api, ExportController expCtrl, SqliteConnection conn)> NewEnvAsync()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        await Seeder.SeedAsync(db);

        var svc = new OriginService(db);
        var exp = new OriginExportService(db, tenant);
        var api = new ApiV1Controller(svc, new TestCache(), tenant) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        var expCtrl = new ExportController(exp) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        return (db, svc, exp, api, expCtrl, conn);
    }

    [Fact]
    public async Task MultiFtaRvcEngine_EvaluatesAtigaAcftaAkftaEvfta_WithBuildUpAndCth()
    {
        var (db, svc, _, _, _, conn) = await NewEnvAsync();
        using (conn)
        {
            var prod = await db.Products.FirstAsync(p => p.Code == "SP-DEN-01");
            var res = await svc.EvaluateMultiFtaRvcAsync(new EvaluateMultiFtaRvcReq(
                ProductId: prod.Id,
                LotId: null,
                HsCode: prod.HsCode,
                FobTotal: 1850m,
                VnmTotal: null,
                VomTotal: null,
                LaborOverheadProfitUsd: 250m,
                ImportCostShockPct: 0m,
                ApplyCumulation: true));

            var json = JsonDocument.Parse(JsonSerializer.Serialize(res)).RootElement;
            var evals = json.GetProperty("evaluations").EnumerateArray().ToList();
            var codes = evals.Select(e => e.GetProperty("ftaCode").GetString()).ToHashSet();

            Assert.Contains("ATIGA", codes);
            Assert.Contains("ACFTA", codes);
            Assert.Contains("AKFTA", codes);
            Assert.Contains("EVFTA", codes);

            var acfta = evals.First(e => e.GetProperty("ftaCode").GetString() == "ACFTA");
            Assert.True(acfta.GetProperty("qualified").GetBoolean());
            Assert.True(acfta.GetProperty("rvcBuildDownPct").GetDecimal() > acfta.GetProperty("thresholdPct").GetDecimal());
            Assert.True(acfta.GetProperty("dutySavedUsd").GetDecimal() > 0m);
        }
    }

    [Fact]
    public async Task BomCumulationSimulator_FlipsMemberVnmToVom_AndAppliesCostShock()
    {
        var (db, svc, _, _, _, conn) = await NewEnvAsync();
        using (conn)
        {
            var prod = await db.Products.FirstAsync(p => p.Code == "SP-PT-04");
            var res = await svc.SimulateBomCumulationAsync(new CumulationSimReq(
                ProductId: prod.Id,
                FtaCode: "AKFTA",
                FobUnitOverride: 34m,
                ImportCostShockPct: 10m,
                LaborOverheadProfitUsd: 3m,
                ApplyCumulation: true));

            var json = JsonDocument.Parse(JsonSerializer.Serialize(res)).RootElement;
            var baseRvc = json.GetProperty("baseResult").GetProperty("rvcBuildDownPct").GetDecimal();
            var simRvc = json.GetProperty("simulatedResult").GetProperty("rvcBuildDownPct").GetDecimal();
            Assert.True(simRvc > baseRvc);

            var flipped = json.GetProperty("components").EnumerateArray().Any(c => c.GetProperty("flippedByCumulation").GetBoolean());
            Assert.True(flipped);
        }
    }

    [Fact]
    public async Task HsTariffLookup_CoDossierChecklist_DossierPdf_And_EcosysXml_Work()
    {
        var (db, svc, exp, _, expCtrl, conn) = await NewEnvAsync();
        using (conn)
        {
            var lookup = await svc.LookupHsTariffAsync("7326", "EVFTA", 20000m);
            Assert.NotEmpty(lookup);
            var hJson = JsonDocument.Parse(JsonSerializer.Serialize(lookup[0])).RootElement;
            Assert.True(hJson.GetProperty("HasTariffQuota").GetBoolean());
            Assert.True(hJson.GetProperty("dutySavedUsd").GetDecimal() > 0m);

            var co = await db.CoCertificates.FirstAsync();
            var (okDos, _, updated) = await svc.UpdateCoDossierAsync(co.Id, new DossierUpdateReq(true, true, true, true, true, true));
            Assert.True(okDos);
            Assert.False(string.IsNullOrWhiteSpace(updated!.VerificationHash));

            var dossierPdf = await exp.ExportCoDossierPdfAsync(co.Id);
            Assert.NotNull(dossierPdf);
            Assert.Equal((byte)'%', dossierPdf![0]);
            Assert.Equal((byte)'P', dossierPdf[1]);
            Assert.Equal((byte)'D', dossierPdf[2]);
            Assert.Equal((byte)'F', dossierPdf[3]);

            var xmlResult = Assert.IsType<ContentResult>(await expCtrl.ExportCoEcosysXml(co.Id));
            Assert.Contains("<?xml version=\"1.0\"", xmlResult.Content);
            Assert.Contains("<CoEcosysDossier", xmlResult.Content);
            Assert.Contains(co.CoNumber, xmlResult.Content);
        }
    }

    [Fact]
    public async Task CustomsDeclarations_CoDebtClear_And_EnrichedBiExports_Work()
    {
        var (_, svc, exp, _, _, conn) = await NewEnvAsync();
        using (conn)
        {
            var (okAdd, _, declId) = await svc.UpsertCustomsDeclarationAsync(null, new CustomsDeclaration
            {
                DeclNo = "106999888777",
                PortName = "Cảng Hải Phòng",
                ChannelColor = "Yellow",
                HsCode = "9405.21.90",
                ProductSummary = "Đèn LED Desk Lamp",
                FobValueUsd = 10000m,
                MfnDutyUsd = 1500m,
                FtaDutyUsd = 0m,
                CoDebtStatus = "PendingCO"
            });
            Assert.True(okAdd);

            var (okClear, _, cleared) = await svc.ClearCustomsCoDebtAsync(declId, "VN-FE-2026-9999", null);
            Assert.True(okClear);
            Assert.Equal("Cleared", cleared!.CoDebtStatus);
            Assert.Equal(1500m, cleared.DutySavedUsd);

            var bi = await svc.OriginComplianceBiAsync();
            var biJson = JsonDocument.Parse(JsonSerializer.Serialize(bi)).RootElement;
            Assert.True(biJson.GetProperty("customsSummary").GetProperty("totalDeclarations").GetInt32() >= 7);

            var biXlsx = await exp.ExportOriginBiExcelAsync();
            using var wbBi = new XLWorkbook(new MemoryStream(biXlsx));
            Assert.Equal(2, wbBi.Worksheets.Count);

            var customsXlsx = await exp.ExportCustomsExcelAsync();
            using var wbCustoms = new XLWorkbook(new MemoryStream(customsXlsx));
            Assert.Equal("ThongQuan_HaiQuan", wbCustoms.Worksheet(1).Name);

            var biPdf = await exp.ExportOriginBiPdfAsync();
            Assert.Equal((byte)'%', biPdf[0]);
            Assert.Equal((byte)'P', biPdf[1]);
        }
    }

    private sealed class TestCache : ICache
    {
        public bool Enabled => false;
        public Task<T?> GetAsync<T>(string key) => Task.FromResult<T?>(default);
        public Task SetAsync<T>(string key, T value, TimeSpan ttl) => Task.CompletedTask;
        public Task RemoveByPrefixAsync(string prefix) => Task.CompletedTask;
    }
}
