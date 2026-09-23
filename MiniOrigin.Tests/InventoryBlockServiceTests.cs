using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;
using MiniOrigin.Services;
using Xunit;

namespace MiniOrigin.Tests;

/// <summary>Test danh mục Khu vực kho / Kệ hàng (port từ Mst_InventoryBlock):
/// cặp (mã khu vực, mã kệ) bắt buộc + duy nhất, kích thước ≥ 0, kệ gắn kho phải tồn tại &amp; đang hoạt động,
/// mặc định khi tạo (FlagActive=Active), CRUD + toggle + xoá.</summary>
public class InventoryBlockServiceTests
{
    private static (AppDbContext db, IInventoryBlockService svc, IInventoryService inv, SqliteConnection conn) NewSvc()
    {
        var conn = new SqliteConnection("DataSource=:memory:"); conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        db.Database.EnsureCreated();
        return (db, new InventoryBlockService(db), new InventoryService(db), conn);
    }

    // Tạo sẵn 1 loại kho + 1 cấp kho + 1 kho gốc (mã KHO-HCM) để làm kho chứa kệ.
    private static async Task<int> SeedInventory(IInventoryService inv)
    {
        var (_, _, typeId) = await inv.CreateTypeAsync("TP", "Kho thành phẩm", true);
        var (_, _, levelTypeId) = await inv.CreateLevelTypeAsync("TONG", "Kho tổng", true);
        var (_, _, rootId) = await inv.CreateAsync("KHO-HCM", "Kho tổng HCM", null, typeId, levelTypeId, null, null, null, null, null, true);
        return rootId;
    }

    [Fact]
    public async Task Create_RequiresCodeAndShelf()
    {
        var (db, svc, inv, conn) = NewSvc(); using (conn)
        {
            await SeedInventory(inv);
            Assert.False((await svc.CreateAsync("", "KHO-HCM", null, 1, 1, 1, null, true)).ok);
            Assert.False((await svc.CreateAsync("KV-A", "", null, 1, 1, 1, null, true)).ok);
            var (ok, _, id) = await svc.CreateAsync("kv-a", "kho-hcm", "Kệ A", 1, 1, 1, null, true);
            Assert.True(ok);
            var b = (await svc.GetAsync(id))!.Block;
            Assert.Equal("KV-A", b.Code);        // mã chuẩn hoá hoa
            Assert.Equal("KHO-HCM", b.ShelfCode);
        }
    }

    [Fact]
    public async Task Create_RejectsNegativeDimensions()
    {
        var (db, svc, inv, conn) = NewSvc(); using (conn)
        {
            await SeedInventory(inv);
            var (ok, msg, _) = await svc.CreateAsync("KV-A", "KHO-HCM", null, -1, 1, 1, null, true);
            Assert.False(ok);
            Assert.Contains(">= 0", msg);
        }
    }

    [Fact]
    public async Task Create_RejectsDuplicatePair()
    {
        var (db, svc, inv, conn) = NewSvc(); using (conn)
        {
            await SeedInventory(inv);
            await svc.CreateAsync("KV-A", "KHO-HCM", null, 1, 1, 1, null, true);
            var (ok, msg, _) = await svc.CreateAsync("KV-A", "KHO-HCM", null, 2, 2, 2, null, true);
            Assert.False(ok);
            Assert.Contains("đã tồn tại", msg);
        }
    }

    [Fact]
    public async Task Create_AllowsSameBlockDifferentShelf()
    {
        var (db, svc, inv, conn) = NewSvc(); using (conn)
        {
            var (_, _, typeId) = await inv.CreateTypeAsync("TP", "Kho thành phẩm", true);
            var (_, _, levelTypeId) = await inv.CreateLevelTypeAsync("TONG", "Kho tổng", true);
            await inv.CreateAsync("KHO-HCM", "Kho HCM", null, typeId, levelTypeId, null, null, null, null, null, true);
            await inv.CreateAsync("KHO-HN", "Kho Hà Nội", null, typeId, levelTypeId, null, null, null, null, null, true);
            // cùng khu vực KV-A nhưng khác kệ → OK
            Assert.True((await svc.CreateAsync("KV-A", "KHO-HCM", null, 1, 1, 1, null, true)).ok);
            Assert.True((await svc.CreateAsync("KV-A", "KHO-HN", null, 1, 1, 1, null, true)).ok);
        }
    }

    [Fact]
    public async Task Create_RequiresExistingActiveShelf()
    {
        var (db, svc, inv, conn) = NewSvc(); using (conn)
        {
            var rootId = await SeedInventory(inv);
            // kho không tồn tại → chặn
            var (ok1, msg1, _) = await svc.CreateAsync("KV-A", "KHO-XXX", null, 1, 1, 1, null, true);
            Assert.False(ok1);
            Assert.Contains("Không tìm thấy kho", msg1);
            // kho ngừng hoạt động → chặn
            await inv.SetActiveAsync(rootId, false);
            var (ok2, msg2, _) = await svc.CreateAsync("KV-A", "KHO-HCM", null, 1, 1, 1, null, true);
            Assert.False(ok2);
            Assert.Contains("ngừng hoạt động", msg2);
        }
    }

    [Fact]
    public async Task Create_AppliesActiveFlag()
    {
        var (db, svc, inv, conn) = NewSvc(); using (conn)
        {
            await SeedInventory(inv);
            var (_, _, id) = await svc.CreateAsync("KV-A", "KHO-HCM", null, 1, 1, 1, null, false);
            Assert.False((await svc.GetAsync(id))!.Block.Active);
        }
    }

    [Fact]
    public async Task Update_ChangesDimensionsAndRejectsNegative()
    {
        var (db, svc, inv, conn) = NewSvc(); using (conn)
        {
            await SeedInventory(inv);
            var (_, _, id) = await svc.CreateAsync("KV-A", "KHO-HCM", "Kệ A", 1, 1, 1, null, true);
            Assert.False((await svc.UpdateAsync(id, "Kệ A", -1, 1, 1, null, true)).ok);
            var (ok, _) = await svc.UpdateAsync(id, "Kệ A mới", 2, 3, 4, "note", true);
            Assert.True(ok);
            var b = (await svc.GetAsync(id))!.Block;
            Assert.Equal("Kệ A mới", b.Description);
            Assert.Equal(2, b.Length); Assert.Equal(3, b.Width); Assert.Equal(4, b.Height);
        }
    }

    [Fact]
    public async Task Toggle_And_Delete()
    {
        var (db, svc, inv, conn) = NewSvc(); using (conn)
        {
            await SeedInventory(inv);
            var (_, _, id) = await svc.CreateAsync("KV-A", "KHO-HCM", null, 1, 1, 1, null, true);
            Assert.True((await svc.SetActiveAsync(id, false)).ok);
            Assert.False((await svc.GetAsync(id))!.Block.Active);
            Assert.True((await svc.DeleteAsync(id)).ok);
            Assert.Null(await svc.GetAsync(id));
        }
    }

    [Fact]
    public async Task List_FiltersByActiveAndQuery()
    {
        var (db, svc, inv, conn) = NewSvc(); using (conn)
        {
            await SeedInventory(inv);
            await svc.CreateAsync("KV-A", "KHO-HCM", "Kệ gạch", 1, 1, 1, null, true);
            await svc.CreateAsync("KV-B", "KHO-HCM", "Kệ phụ kiện", 1, 1, 1, null, false);
            Assert.Equal(2, (await svc.ListAsync(null, null)).Count);
            Assert.Single(await svc.ListAsync(null, true));
            Assert.Single(await svc.ListAsync("phụ kiện", null));
        }
    }
}