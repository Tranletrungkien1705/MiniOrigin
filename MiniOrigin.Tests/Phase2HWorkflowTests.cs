using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Controllers;
using MiniOrigin.Data;
using MiniOrigin.Models;
using MiniOrigin.Services;
using Xunit;

namespace MiniOrigin.Tests;

public class Phase2HWorkflowTests
{
    private static (AppDbContext db, OriginService svc, OriginExportService exp, SqliteConnection conn) NewHarness()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        db.Database.EnsureCreated();
        return (db, new OriginService(db), new OriginExportService(db, tenant), conn);
    }

    [Fact]
    public async Task CoWorkflow_RequiresVerifiedHs_And_RvcAtLeast40_BeforeApproveAndIssue()
    {
        var (db, svc, exp, conn) = NewHarness();
        using (conn)
        {
            await Seeder.SeedAsync(db);

            var (okCreate, _, coId) = await svc.CreateCoAsync(new CoCertificate
            {
                FormType = "Form E",
                FtaCode = "ACFTA",
                LotCode = "HUB-USBC-2604",
                ProductName = "Hub USB-C 8-in-1",
                HsCode = "8517.62.49",
                DestinationCountry = "CN",
                FobTotalValue = 10000m
            });
            Assert.True(okCreate);

            // Cannot approve straight from Draft
            var (okApproveEarly, _, _) = await svc.ApproveCoAsync(coId, "Tester");
            Assert.False(okApproveEarly);

            // Step 1: Verify HS Code
            var (okHs, _, c1) = await svc.VerifyCoHsCodeAsync(coId, "8517.62.49", "Kiem tra vien");
            Assert.True(okHs);
            Assert.Equal(CoCertStatus.HsCodeVerified, c1!.Status);

            // Step 2a: RVC below 40% (VNM = 6500 out of 10000 => 35%) MUST fail
            var (okLowRvc, msgLow, cLow) = await svc.CalculateCoRvcAsync(coId, 10000m, 6500m, 3500m, "RVC");
            Assert.False(okLowRvc);
            Assert.Contains("35.00%", msgLow);
            Assert.Equal(CoCertStatus.HsCodeVerified, cLow!.Status);

            // Step 2b: RVC >= 40% (VNM = 4000 => 60%) succeeds
            var (okRvc, _, c2) = await svc.CalculateCoRvcAsync(coId, 10000m, 4000m, 6000m, "RVC");
            Assert.True(okRvc);
            Assert.Equal(60m, c2!.CalculatedRvcPct);
            Assert.Equal(CoCertStatus.RvcCalculated, c2.Status);

            // Step 3: Approve
            var (okApp, _, c3) = await svc.ApproveCoAsync(coId, "Truong phong XNK");
            Assert.True(okApp);
            Assert.Equal(CoCertStatus.Approved, c3!.Status);

            // Step 4: Issue
            var (okIss, _, c4) = await svc.IssueCoAsync(coId, "Phong TM");
            Assert.True(okIss);
            Assert.Equal(CoCertStatus.Issued, c4!.Status);
            Assert.StartsWith("VN-FE-", c4.CoNumber);

            // Export C/O PDF
            var pdf = await exp.ExportCoCertificatePdfAsync(coId);
            Assert.NotNull(pdf);
            Assert.Equal((byte)'%', pdf![0]);
            Assert.Equal((byte)'P', pdf[1]);
            Assert.Equal((byte)'D', pdf[2]);
            Assert.Equal((byte)'F', pdf[3]);
        }
    }

    [Fact]
    public async Task LinkLot_PreventsOverAllocation_And_RecallCascadesToChildren()
    {
        var (db, svc, _, conn) = NewHarness();
        using (conn)
        {
            var (_, _, parentId) = await svc.CreateLotAsync("RAW-LOT-1", "Phôi nhôm", "kg", 100m, null);
            var (_, _, childId) = await svc.CreateLotAsync("FIN-LOT-1", "Khung đèn", "cái", 50m, null);

            // Over-allocation > remaining 100 must fail
            var (okOver, _) = await svc.LinkLotAsync(childId, "RAW-LOT-1", 150m);
            Assert.False(okOver);

            // Valid allocation <= 100 succeeds
            var (okValid, _) = await svc.LinkLotAsync(childId, "RAW-LOT-1", 80m);
            Assert.True(okValid);

            // Recalling parent cascades ParentRecallFlag to child
            var (okRec, _) = await svc.UpdateLotStatusAsync(parentId, LotStatus.Recalled);
            Assert.True(okRec);
            var child = await svc.GetLotAsync(childId);
            Assert.True(child!.ParentRecallFlag);
            Assert.Contains("RAW-LOT-1", child.RecallReason);
        }
    }

    [Fact]
    public async Task EpcisHashChain_OrgCrud_Pagination_And_BiReport_WorkEndToEnd()
    {
        var (db, svc, exp, conn) = NewHarness();
        using (conn)
        {
            await Seeder.SeedAsync(db);

            // Pagination check 15/25/50
            var lots = await svc.LotsAsync(null);
            var paged = OriginService.Paginate(lots, 1, 25);
            Assert.Equal(25, paged.PageSize);
            Assert.True(paged.TotalCount >= 13);

            // Check SHA-256 event hash chain
            var (_, _, lotId) = await svc.CreateLotAsync("CHAIN-1", "Test Chain", "kg", 10, null);
            var cteId = (await svc.CtesAsync()).First().Id;
            await svc.AddEventAsync(lotId, cteId, null, DateTime.UtcNow, "Op1", "Step1", new() { ["field"] = "F1" }, "Commissioning");
            await svc.AddEventAsync(lotId, cteId, null, DateTime.UtcNow.AddMinutes(5), "Op2", "Step2", new() { ["field"] = "F1" }, "Packing");
            var evs = (await svc.EpcisTimelineAsync(lotId, null, null)).OrderBy(e => e.Sequence).ToList();
            Assert.Equal(2, evs.Count);
            Assert.Equal("GENESIS", evs[0].PrevEventHash);
            Assert.False(string.IsNullOrWhiteSpace(evs[0].EventHash));
            Assert.Equal(evs[0].EventHash, evs[1].PrevEventHash);

            // Org CRUD
            var (okOrg, _, org) = await svc.CreateOrgAsync(new Org { Code = "ORG-B", Name = "Chi nhánh Miền Bắc", TaxCode = "0102030405" });
            Assert.True(okOrg);
            var (okRot, _, rotOrg) = await svc.RotateOrgKeyAsync(org!.Id);
            Assert.True(okRot);
            Assert.StartsWith("origin_", rotOrg!.ApiKey);
            var (okDel, _) = await svc.DeleteOrgAsync(org.Id);
            Assert.True(okDel);

            // BI exports
            var bi = await svc.OriginComplianceBiAsync();
            Assert.NotNull(bi);
            var biXlsx = await exp.ExportOriginBiExcelAsync();
            using var wb = new XLWorkbook(new MemoryStream(biXlsx));
            Assert.Equal(2, wb.Worksheets.Count);
            Assert.Equal("ThongKe_CO_RVC", wb.Worksheet(1).Name);
            var biPdf = await exp.ExportOriginBiPdfAsync();
            Assert.Equal((byte)'%', biPdf[0]);
        }
    }
}
