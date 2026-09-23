using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;
using MiniOrigin.Services;
using Xunit;

namespace MiniOrigin.Tests;

/// <summary>Test đơn vị quy đổi sản phẩm (port từ Part_UOM):
/// bộ 3 khoá (sản phẩm, đơn vị, đơn vị chuẩn) bắt buộc + duy nhất, các giá trị số ≥ 0,
/// sản phẩm &amp; đơn vị phải tồn tại &amp; đang hoạt động, mặc định khi tạo (FlagActive=Active), CRUD + toggle + xoá.</summary>
public class PartUomServiceTests
{
    private static (AppDbContext db, IPartUomService svc, IOriginService origin, IPartUnitService units, SqliteConnection conn) NewSvc()
    {
        var conn = new SqliteConnection("DataSource=:memory:"); conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        db.Database.EnsureCreated();
        return (db, new PartUomService(db), new OriginService(db), new PartUnitService(db), conn);
    }

    // Tạo sẵn 1 sản phẩm + 2 đơn vị tính (VIEN chuẩn, THUNG) để làm dữ liệu tham chiếu.
    private static async Task<(int productId, int vienId, int thungId)> SeedRefs(AppDbContext db, IOriginService origin, IPartUnitService units)
    {
        var product = await origin.EnsureProductAsync("Gạch Granite 60x60", "viên");
        var (_, _, vienId) = await units.CreateAsync("VIEN", "Viên", true, true);
        var (_, _, thungId) = await units.CreateAsync("THUNG", "Thùng", false, true);
        await units.CreateAsync("BAO", "Bao", false, true);
        return (product.Id, vienId, thungId);
    }

    [Fact]
    public async Task Create_RequiresProductAndUnits()
    {
        var (db, svc, origin, units, conn) = NewSvc(); using (conn)
        {
            var (productId, _, _) = await SeedRefs(db, origin, units);
            Assert.False((await svc.CreateAsync(0, "THUNG", "VIEN", 4, 0, 0, 0, 0, 0, true)).ok);
            Assert.False((await svc.CreateAsync(productId, "", "VIEN", 4, 0, 0, 0, 0, 0, true)).ok);
            Assert.False((await svc.CreateAsync(productId, "THUNG", "", 4, 0, 0, 0, 0, 0, true)).ok);
            var (ok, _, id) = await svc.CreateAsync(productId, "thung", "vien", 4, 0.6, 0.6, 0.1, 0.036, 32, true);
            Assert.True(ok);
            var u = (await svc.GetAsync(id))!.Uom;
            Assert.Equal("THUNG", u.UnitCode);        // mã chuẩn hoá hoa
            Assert.Equal("VIEN", u.StdUnitCode);
            Assert.Equal(4, u.Qty);
        }
    }

    [Fact]
    public async Task Create_RejectsNegativeValues()
    {
        var (db, svc, origin, units, conn) = NewSvc(); using (conn)
        {
            var (productId, _, _) = await SeedRefs(db, origin, units);
            var (ok, msg, _) = await svc.CreateAsync(productId, "THUNG", "VIEN", -1, 0, 0, 0, 0, 0, true);
            Assert.False(ok);
            Assert.Contains(">= 0", msg);
        }
    }

    [Fact]
    public async Task Create_RejectsDuplicateTriple()
    {
        var (db, svc, origin, units, conn) = NewSvc(); using (conn)
        {
            var (productId, _, _) = await SeedRefs(db, origin, units);
            await svc.CreateAsync(productId, "THUNG", "VIEN", 4, 0, 0, 0, 0, 0, true);
            var (ok, msg, _) = await svc.CreateAsync(productId, "THUNG", "VIEN", 8, 0, 0, 0, 0, 0, true);
            Assert.False(ok);
            Assert.Contains("đã tồn tại", msg);
        }
    }

    [Fact]
    public async Task Create_RequiresExistingActiveProductAndUnits()
    {
        var (db, svc, origin, units, conn) = NewSvc(); using (conn)
        {
            var (productId, vienId, _) = await SeedRefs(db, origin, units);
            // sản phẩm không tồn tại → chặn
            var (ok1, msg1, _) = await svc.CreateAsync(9999, "THUNG", "VIEN", 4, 0, 0, 0, 0, 0, true);
            Assert.False(ok1);
            Assert.Contains("Không tìm thấy sản phẩm", msg1);
            // đơn vị không tồn tại → chặn
            var (ok2, msg2, _) = await svc.CreateAsync(productId, "XXX", "VIEN", 4, 0, 0, 0, 0, 0, true);
            Assert.False(ok2);
            Assert.Contains("Không tìm thấy đơn vị tính", msg2);
            // đơn vị ngừng hoạt động → chặn
            await units.SetActiveAsync(vienId, false);
            var (ok3, msg3, _) = await svc.CreateAsync(productId, "THUNG", "VIEN", 4, 0, 0, 0, 0, 0, true);
            Assert.False(ok3);
            Assert.Contains("ngừng hoạt động", msg3);
        }
    }

    [Fact]
    public async Task Create_AppliesActiveFlag()
    {
        var (db, svc, origin, units, conn) = NewSvc(); using (conn)
        {
            var (productId, _, _) = await SeedRefs(db, origin, units);
            var (_, _, id) = await svc.CreateAsync(productId, "THUNG", "VIEN", 4, 0, 0, 0, 0, 0, false);
            Assert.False((await svc.GetAsync(id))!.Uom.Active);
        }
    }

    [Fact]
    public async Task Update_ChangesValuesAndRejectsNegative()
    {
        var (db, svc, origin, units, conn) = NewSvc(); using (conn)
        {
            var (productId, _, _) = await SeedRefs(db, origin, units);
            var (_, _, id) = await svc.CreateAsync(productId, "THUNG", "VIEN", 4, 0, 0, 0, 0, 0, true);
            Assert.False((await svc.UpdateAsync(id, -1, 0, 0, 0, 0, 0, true)).ok);
            var (ok, _) = await svc.UpdateAsync(id, 6, 0.6, 0.6, 0.12, 0.043, 40, true);
            Assert.True(ok);
            var u = (await svc.GetAsync(id))!.Uom;
            Assert.Equal(6, u.Qty);
            Assert.Equal(0.12, u.Height);
            Assert.Equal(40, u.Weight);
        }
    }

    [Fact]
    public async Task Toggle_And_Delete()
    {
        var (db, svc, origin, units, conn) = NewSvc(); using (conn)
        {
            var (productId, _, _) = await SeedRefs(db, origin, units);
            var (_, _, id) = await svc.CreateAsync(productId, "THUNG", "VIEN", 4, 0, 0, 0, 0, 0, true);
            Assert.True((await svc.SetActiveAsync(id, false)).ok);
            Assert.False((await svc.GetAsync(id))!.Uom.Active);
            Assert.True((await svc.DeleteAsync(id)).ok);
            Assert.Null(await svc.GetAsync(id));
        }
    }

    [Fact]
    public async Task List_FiltersByActiveAndQuery()
    {
        var (db, svc, origin, units, conn) = NewSvc(); using (conn)
        {
            var (productId, _, _) = await SeedRefs(db, origin, units);
            await svc.CreateAsync(productId, "THUNG", "VIEN", 4, 0, 0, 0, 0, 0, true);
            await svc.CreateAsync(productId, "BAO", "VIEN", 0.25, 0, 0, 0, 0, 0, false);
            Assert.Equal(2, (await svc.ListAsync(null, null)).Count);
            Assert.Single(await svc.ListAsync(null, true));
            Assert.Single(await svc.ListAsync("BAO", null));
        }
    }
}