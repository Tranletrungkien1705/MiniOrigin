using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;
using MiniOrigin.Services;
using Xunit;

namespace MiniOrigin.Tests;

/// <summary>Test loại nhập kho (port từ Mst_InvInType):
/// mã bắt buộc + duy nhất theo tenant, tên bắt buộc, mặc định khi tạo (FlagActive=Active),
/// CRUD + toggle + xoá, lọc theo trạng thái/từ khoá.</summary>
public class InventoryInTypeServiceTests
{
    private static (AppDbContext db, IInventoryInTypeService svc, SqliteConnection conn) NewSvc()
    {
        var conn = new SqliteConnection("DataSource=:memory:"); conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        db.Database.EnsureCreated();
        return (db, new InventoryInTypeService(db), conn);
    }

    [Fact]
    public async Task Create_RequiresCodeAndName()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            Assert.False((await svc.CreateAsync("", "Nhập thành phẩm", true)).ok);
            Assert.False((await svc.CreateAsync("NHAPTP", "", true)).ok);
            var (ok, _, id) = await svc.CreateAsync("NHAPTP", "Nhập thành phẩm", true);
            Assert.True(ok);
            var t = await svc.GetAsync(id);
            Assert.Equal("NHAPTP", t!.Code);
            Assert.Equal("Nhập thành phẩm", t.Name);
        }
    }

    [Fact]
    public async Task Create_NormalizesCodeToUpper()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, id) = await svc.CreateAsync("  nhaptp ", "Nhập thành phẩm", true);
            Assert.Equal("NHAPTP", (await svc.GetAsync(id))!.Code);
        }
    }

    [Fact]
    public async Task Create_RejectsDuplicateCode()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            await svc.CreateAsync("NHAPTP", "Nhập thành phẩm", true);
            var (ok, msg, _) = await svc.CreateAsync("NHAPTP", "Nhập thành phẩm khác", true);
            Assert.False(ok);
            Assert.Contains("đã tồn tại", msg);
        }
    }

    [Fact]
    public async Task Create_AppliesActiveFlag()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, id) = await svc.CreateAsync("NHAPCHUYENKHO", "Nhập chuyển kho", false);
            Assert.False((await svc.GetAsync(id))!.Active);
        }
    }

    [Fact]
    public async Task Update_ChangesNameAndActive()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, id) = await svc.CreateAsync("NHAPTP", "Nhập thành phẩm", true);
            Assert.False((await svc.UpdateAsync(id, "", true)).ok);
            var (ok, _) = await svc.UpdateAsync(id, "Nhập thành phẩm loại A", false);
            Assert.True(ok);
            var t = await svc.GetAsync(id);
            Assert.Equal("Nhập thành phẩm loại A", t!.Name);
            Assert.False(t.Active);
        }
    }

    [Fact]
    public async Task Toggle_And_Delete()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, id) = await svc.CreateAsync("NHAPTP", "Nhập thành phẩm", true);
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
            await svc.CreateAsync("NHAPTP", "Nhập thành phẩm", true);
            await svc.CreateAsync("NHAPNL", "Nhập nguyên liệu", false);
            Assert.Equal(2, (await svc.ListAsync(null, null)).Count);
            Assert.Single(await svc.ListAsync(null, true));
            Assert.Single(await svc.ListAsync("nguyên", null));
        }
    }
}
