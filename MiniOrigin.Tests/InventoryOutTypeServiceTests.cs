using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;
using MiniOrigin.Services;
using Xunit;

namespace MiniOrigin.Tests;

/// <summary>Test loại xuất kho (port từ Mst_InventoryOutType):
/// mã bắt buộc + duy nhất theo tenant, tên bắt buộc, mặc định khi tạo (FlagActive=Active, FlagStatistic=Active),
/// CRUD + toggle + xoá, lọc theo trạng thái/từ khoá.</summary>
public class InventoryOutTypeServiceTests
{
    private static (AppDbContext db, IInventoryOutTypeService svc, SqliteConnection conn) NewSvc()
    {
        var conn = new SqliteConnection("DataSource=:memory:"); conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        db.Database.EnsureCreated();
        return (db, new InventoryOutTypeService(db), conn);
    }

    [Fact]
    public async Task Create_RequiresCodeAndName()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            Assert.False((await svc.CreateAsync("", "Xuất bán", true, true)).ok);
            Assert.False((await svc.CreateAsync("XUATBAN", "", true, true)).ok);
            var (ok, _, id) = await svc.CreateAsync("XUATBAN", "Xuất bán", true, true);
            Assert.True(ok);
            var t = await svc.GetAsync(id);
            Assert.Equal("XUATBAN", t!.Code);
            Assert.Equal("Xuất bán", t.Name);
        }
    }

    [Fact]
    public async Task Create_NormalizesCodeToUpper()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, id) = await svc.CreateAsync("  xuatban ", "Xuất bán", true, true);
            Assert.Equal("XUATBAN", (await svc.GetAsync(id))!.Code);
        }
    }

    [Fact]
    public async Task Create_RejectsDuplicateCode()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            await svc.CreateAsync("XUATBAN", "Xuất bán", true, true);
            var (ok, msg, _) = await svc.CreateAsync("XUATBAN", "Xuất bán khác", true, true);
            Assert.False(ok);
            Assert.Contains("đã tồn tại", msg);
        }
    }

    [Fact]
    public async Task Create_AppliesFlags()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, id) = await svc.CreateAsync("XUATCHUYENKHO", "Xuất chuyển kho", false, false);
            var t = await svc.GetAsync(id);
            Assert.False(t!.Statistic);
            Assert.False(t.Active);
        }
    }

    [Fact]
    public async Task Update_ChangesNameStatisticActive()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, id) = await svc.CreateAsync("XUATBAN", "Xuất bán", true, true);
            Assert.False((await svc.UpdateAsync(id, "", true, true)).ok);
            var (ok, _) = await svc.UpdateAsync(id, "Xuất bán lẻ", false, true);
            Assert.True(ok);
            var t = await svc.GetAsync(id);
            Assert.Equal("Xuất bán lẻ", t!.Name);
            Assert.False(t.Statistic);
        }
    }

    [Fact]
    public async Task Toggle_And_Delete()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, id) = await svc.CreateAsync("XUATBAN", "Xuất bán", true, true);
            Assert.True((await svc.SetActiveAsync(id, false)).ok);
            Assert.False((await svc.GetAsync(id))!.Active);
            Assert.True((await svc.DeleteAsync(id)).ok);
            Assert.Null(await svc.GetAsync(id));
        }
    }

    [Fact]
    public async Task List_FiltersByActiveAndQuery()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            await svc.CreateAsync("XUATBAN", "Xuất bán", true, true);
            await svc.CreateAsync("XUATTRANNCC", "Xuất trả nhà cung cấp", true, false);
            Assert.Equal(2, (await svc.ListAsync(null, null)).Count);
            Assert.Single(await svc.ListAsync(null, true));
            Assert.Single(await svc.ListAsync("trả", null));
        }
    }
}
