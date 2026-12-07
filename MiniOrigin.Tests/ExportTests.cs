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

public class ExportTests
{
    private static (AppDbContext db, OriginExportService svc, ExportController ctrl, SqliteConnection conn) CreateHarness()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        db.Database.EnsureCreated();

        db.Orgs.Add(new Org { Id = TenantContext.DefaultOrgId, Name = "Test Origin Org", ApiKey = "test-origin" });
        var gln = new Gln { OrgId = TenantContext.DefaultOrgId, Code = "8930000000001", Name = "Nông trại Sóc Trăng", Type = GlnType.Farm, Address = "Sóc Trăng" };
        db.Glns.Add(gln);
        db.SaveChanges();

        var lot = new Lot
        {
            OrgId = TenantContext.DefaultOrgId,
            Code = "GAO-ST25-TEST",
            ProductName = "Gạo hữu cơ ST25",
            OriginGlnId = gln.Id,
            Quantity = 500,
            Unit = "kg",
            Status = LotStatus.Shipped,
            Events = new List<TraceEvent>
            {
                new()
                {
                    OrgId = TenantContext.DefaultOrgId,
                    CteId = 1,
                    CteName = "Thu hoạch",
                    GlnId = gln.Id,
                    GlnName = gln.Name,
                    Operator = "KCS 01",
                    KdeJson = "{\"humidity\":\"14%\"}",
                    Sequence = 1
                }
            }
        };
        db.Lots.Add(lot);
        db.SaveChanges();

        var svc = new OriginExportService(db, tenant);
        var ctrl = new ExportController(svc);
        return (db, svc, ctrl, conn);
    }

    private static void AssertValidPdf(byte[] bytes)
    {
        Assert.NotNull(bytes);
        Assert.True(bytes.Length > 100);
        Assert.Equal((byte)'%', bytes[0]);
        Assert.Equal((byte)'P', bytes[1]);
        Assert.Equal((byte)'D', bytes[2]);
        Assert.Equal((byte)'F', bytes[3]);
        Assert.Equal((byte)'-', bytes[4]);
    }

    private static XLWorkbook AssertValidXlsx(byte[] bytes)
    {
        Assert.NotNull(bytes);
        Assert.True(bytes.Length > 100);
        Assert.Equal((byte)'P', bytes[0]);
        Assert.Equal((byte)'K', bytes[1]);
        Assert.Equal(0x03, bytes[2]);
        Assert.Equal(0x04, bytes[3]);
        return new XLWorkbook(new MemoryStream(bytes));
    }

    [Fact]
    public async Task ExportOriginExcel_ReturnsValidWorkbook()
    {
        var (_, svc, _, conn) = CreateHarness();
        using (conn)
        {
            var bytes = await svc.ExportOriginExcelAsync();
            using var wb = AssertValidXlsx(bytes);
            Assert.Equal(3, wb.Worksheets.Count);
            Assert.Equal("GAO-ST25-TEST", wb.Worksheet(1).Cell(2, 1).GetString());
        }
    }

    [Fact]
    public async Task ExportOriginPdf_ReturnsValidPdf()
    {
        var (_, svc, _, conn) = CreateHarness();
        using (conn)
        {
            var bytes = await svc.ExportOriginPdfAsync();
            AssertValidPdf(bytes);
        }
    }

    [Fact]
    public async Task ExportLotCertificatePdf_ReturnsValidPdf_And404WhenMissing()
    {
        var (db, _, ctrl, conn) = CreateHarness();
        using (conn)
        {
            var id = db.Lots.First().Id;
            var okRes = await ctrl.ExportLotCertificatePdf(id);
            var file = Assert.IsType<FileContentResult>(okRes);
            AssertValidPdf(file.FileContents);

            var nfRes = await ctrl.ExportLotCertificatePdf(999999);
            Assert.IsType<NotFoundObjectResult>(nfRes);
        }
    }

    [Fact]
    public void ExportUniversalTable_ReturnsValidXlsxAndPdf()
    {
        var (_, _, ctrl, conn) = CreateHarness();
        using (conn)
        {
            var req = new TableExportRequest(
                "Bảng GLN",
                "Danh sách địa điểm",
                "gln-export",
                new List<string> { "Mã GLN", "Tên địa điểm" },
                new List<List<object?>> { new() { "8930000000001", "Nông trại" } },
                null);

            var xlsxRes = Assert.IsType<FileContentResult>(ctrl.ExportTableExcel(req));
            using var wb = AssertValidXlsx(xlsxRes.FileContents);
            Assert.Equal("8930000000001", wb.Worksheet(1).Cell(2, 1).GetString());

            var pdfRes = Assert.IsType<FileContentResult>(ctrl.ExportTablePdf(req));
            AssertValidPdf(pdfRes.FileContents);
        }
    }
}
