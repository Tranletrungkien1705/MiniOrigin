using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;
using MiniOrigin.Services;
using Xunit;

namespace MiniOrigin.Tests;

/// <summary>Test sản phẩm thay thế (port từ Part_PartAlter):
/// cặp (sản phẩm gốc, sản phẩm thay thế) bắt buộc + duy nhất, thứ tự ≥ 0 và không trùng trong cùng sản phẩm gốc,
/// cả hai sản phẩm phải tồn tại &amp; đang hoạt động, mặc định khi tạo (FlagActive=Active), CRUD + toggle + xoá.</summary>
public class PartAlterServiceTests
{
    private static (AppDbContext db, IPartAlterService svc, IOriginService origin, SqliteConnection conn) NewSvc()
    {
        var conn = new SqliteConnection("DataSource=:memory:"); conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        db.Database.EnsureCreated();
        return (db, new PartAlterService(db), new OriginService(db), conn);
    }

    // Tạo sẵn 3 sản phẩm để làm dữ liệu tham chiếu.
    private static async Task<(int tileId, int bodyId, int glazeId)> SeedProducts(AppDbContext db, IOriginService origin)
    {
        var tile = await origin.EnsureProductAsync("Gạch Granite 60x60", "viên");
        var body = await origin.EnsureProductAsync("Thân gạch Granite 60x60", "viên");
        var glaze = await origin.EnsureProductAsync("Men bóng", "kg");
        return (tile.Id, body.Id, glaze.Id);
    }

    [Fact]
    public async Task Create_RequiresBothProducts()
    {
        var (db, svc, origin, conn) = NewSvc(); using (conn)
        {
            var (tileId, bodyId, _) = await SeedProducts(db, origin);
            Assert.False((await svc.CreateAsync(0, bodyId, 1, true)).ok);
            Assert.False((await svc.CreateAsync(tileId, 0, 1, true)).ok);
            var (ok, _, id) = await svc.CreateAsync(tileId, bodyId, 1, true);
            Assert.True(ok);
            var v = await svc.GetAsync(id);
            Assert.Equal("Gạch Granite 60x60", v!.ProductName);
            Assert.Equal("Thân gạch Granite 60x60", v.AlterProductName);
            Assert.Equal(1, v.Alter.Seq);
        }
    }

    [Fact]
    public async Task Create_RejectsSameProduct()
    {
        var (db, svc, origin, conn) = NewSvc(); using (conn)
        {
            var (tileId, _, _) = await SeedProducts(db, origin);
            var (ok, msg, _) = await svc.CreateAsync(tileId, tileId, 1, true);
            Assert.False(ok);
            Assert.Contains("khác sản phẩm gốc", msg);
        }
    }

    [Fact]
    public async Task Create_RejectsNegativeSeq()
    {
        var (db, svc, origin, conn) = NewSvc(); using (conn)
        {
            var (tileId, bodyId, _) = await SeedProducts(db, origin);
            var (ok, msg, _) = await svc.CreateAsync(tileId, bodyId, -1, true);
            Assert.False(ok);
            Assert.Contains(">= 0", msg);
        }
    }

    [Fact]
    public async Task Create_RejectsDuplicatePair()
    {
        var (db, svc, origin, conn) = NewSvc(); using (conn)
        {
            var (tileId, bodyId, _) = await SeedProducts(db, origin);
            await svc.CreateAsync(tileId, bodyId, 1, true);
            var (ok, msg, _) = await svc.CreateAsync(tileId, bodyId, 2, true);
            Assert.False(ok);
            Assert.Contains("đã tồn tại", msg);
        }
    }

    [Fact]
    public async Task Create_RejectsDuplicateSeqWithinSameProduct()
    {
        var (db, svc, origin, conn) = NewSvc(); using (conn)
        {
            var (tileId, bodyId, glazeId) = await SeedProducts(db, origin);
            await svc.CreateAsync(tileId, bodyId, 1, true);
            // cùng sản phẩm gốc, thứ tự 1 đã dùng → chặn
            var (ok, msg, _) = await svc.CreateAsync(tileId, glazeId, 1, true);
            Assert.False(ok);
            Assert.Contains("Thứ tự thay thế đã dùng", msg);
            // thứ tự khác → cho phép
            Assert.True((await svc.CreateAsync(tileId, glazeId, 2, true)).ok);
        }
    }

    [Fact]
    public async Task Create_RequiresExistingProducts()
    {
        var (db, svc, origin, conn) = NewSvc(); using (conn)
        {
            var (tileId, _, _) = await SeedProducts(db, origin);
            var (ok1, msg1, _) = await svc.CreateAsync(9999, tileId, 1, true);
            Assert.False(ok1);
            Assert.Contains("Không tìm thấy sản phẩm gốc", msg1);
            var (ok2, msg2, _) = await svc.CreateAsync(tileId, 9999, 1, true);
            Assert.False(ok2);
            Assert.Contains("Không tìm thấy sản phẩm thay thế", msg2);
        }
    }

    [Fact]
    public async Task Create_AppliesActiveFlag()
    {
        var (db, svc, origin, conn) = NewSvc(); using (conn)
        {
            var (tileId, bodyId, _) = await SeedProducts(db, origin);
            var (_, _, id) = await svc.CreateAsync(tileId, bodyId, 1, false);
            Assert.False((await svc.GetAsync(id))!.Alter.Active);
        }
    }

    [Fact]
    public async Task Update_ChangesSeqAndRejectsDuplicate()
    {
        var (db, svc, origin, conn) = NewSvc(); using (conn)
        {
            var (tileId, bodyId, glazeId) = await SeedProducts(db, origin);
            var (_, _, id1) = await svc.CreateAsync(tileId, bodyId, 1, true);
            await svc.CreateAsync(tileId, glazeId, 2, true);
            Assert.False((await svc.UpdateAsync(id1, -1, true)).ok);
            // đổi sang thứ tự 2 (đã dùng bởi dòng khác) → chặn
            Assert.False((await svc.UpdateAsync(id1, 2, true)).ok);
            var (ok, _) = await svc.UpdateAsync(id1, 3, true);
            Assert.True(ok);
            Assert.Equal(3, (await svc.GetAsync(id1))!.Alter.Seq);
        }
    }

    [Fact]
    public async Task Toggle_And_Delete()
    {
        var (db, svc, origin, conn) = NewSvc(); using (conn)
        {
            var (tileId, bodyId, _) = await SeedProducts(db, origin);
            var (_, _, id) = await svc.CreateAsync(tileId, bodyId, 1, true);
            Assert.True((await svc.SetActiveAsync(id, false)).ok);
            Assert.False((await svc.GetAsync(id))!.Alter.Active);
            Assert.True((await svc.DeleteAsync(id)).ok);
            Assert.Null(await svc.GetAsync(id));
        }
    }

    [Fact]
    public async Task List_FiltersByActiveAndQuery()
    {
        var (db, svc, origin, conn) = NewSvc(); using (conn)
        {
            var (tileId, bodyId, glazeId) = await SeedProducts(db, origin);
            await svc.CreateAsync(tileId, bodyId, 1, true);
            await svc.CreateAsync(tileId, glazeId, 2, false);
            Assert.Equal(2, (await svc.ListAsync(null, null)).Count);
            Assert.Single(await svc.ListAsync(null, true));
            Assert.Single(await svc.ListAsync("Men bóng", null));
        }
    }
}
