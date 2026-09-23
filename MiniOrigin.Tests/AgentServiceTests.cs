using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;
using MiniOrigin.Services;
using Xunit;

namespace MiniOrigin.Tests;

/// <summary>Test danh mục địa lý &amp; Đại lý uỷ quyền (port từ Mst_Province / Mst_District / Mst_Agent):
/// mã bắt buộc + duy nhất, tên bắt buộc, huyện thuộc tỉnh phải tồn tại &amp; đang hoạt động,
/// đại lý uỷ quyền thuộc cặp (tỉnh, huyện) phải tồn tại &amp; đang hoạt động, chặn xoá khi còn con.</summary>
public class AgentServiceTests
{
    private static (AppDbContext db, IAgentService svc, SqliteConnection conn) NewSvc()
    {
        var conn = new SqliteConnection("DataSource=:memory:"); conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        db.Database.EnsureCreated();
        return (db, new AgentService(db), conn);
    }

    [Fact]
    public async Task Province_RequiresCodeAndName()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            Assert.False((await svc.CreateProvinceAsync("", "TP.HCM", null, true)).ok);
            Assert.False((await svc.CreateProvinceAsync("HCM", "", null, true)).ok);
            var (ok, _, id) = await svc.CreateProvinceAsync("hcm", "TP. Hồ Chí Minh", null, true);
            Assert.True(ok);
            Assert.Equal("HCM", (await svc.ListProvincesAsync(null, null))[0].Province.Code);   // mã chuẩn hoá hoa
        }
    }

    [Fact]
    public async Task Province_RejectsDuplicateCode()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            await svc.CreateProvinceAsync("HCM", "TP. Hồ Chí Minh", null, true);
            var (ok, msg, _) = await svc.CreateProvinceAsync("HCM", "Hồ Chí Minh 2", null, true);
            Assert.False(ok);
            Assert.Contains("đã tồn tại", msg);
        }
    }

    [Fact]
    public async Task District_RequiresActiveProvince()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, pvId) = await svc.CreateProvinceAsync("HCM", "TP. Hồ Chí Minh", null, true);
            // tỉnh đang hoạt động → OK
            Assert.True((await svc.CreateDistrictAsync(pvId, "Q1", "Quận 1", null, true)).ok);
            // tỉnh ngừng hoạt động → chặn
            await svc.SetProvinceActiveAsync(pvId, false);
            var (ok, msg, _) = await svc.CreateDistrictAsync(pvId, "Q7", "Quận 7", null, true);
            Assert.False(ok);
            Assert.Contains("ngừng hoạt động", msg);
        }
    }

    [Fact]
    public async Task District_RejectsDuplicateCodeWithinProvince()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, pvId) = await svc.CreateProvinceAsync("HCM", "TP. Hồ Chí Minh", null, true);
            await svc.CreateDistrictAsync(pvId, "Q1", "Quận 1", null, true);
            var (ok, msg, _) = await svc.CreateDistrictAsync(pvId, "Q1", "Quận 1 (trùng)", null, true);
            Assert.False(ok);
            Assert.Contains("đã tồn tại", msg);
        }
    }

    [Fact]
    public async Task District_RejectsUnknownProvince()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (ok, msg, _) = await svc.CreateDistrictAsync(999, "Q1", "Quận 1", null, true);
            Assert.False(ok);
            Assert.Contains("tỉnh", msg);
        }
    }

    [Fact]
    public async Task Agent_RequiresCodeAndName()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, pvId) = await svc.CreateProvinceAsync("HCM", "TP. Hồ Chí Minh", null, true);
            var (_, _, dsId) = await svc.CreateDistrictAsync(pvId, "Q1", "Quận 1", null, true);
            Assert.False((await svc.CreateAgentAsync("", "Đại lý A", pvId, dsId, null, true)).ok);
            Assert.False((await svc.CreateAgentAsync("AG001", "", pvId, dsId, null, true)).ok);
            var (ok, _, id) = await svc.CreateAgentAsync("ag001", "Đại lý A", pvId, dsId, null, true);
            Assert.True(ok);
            Assert.Equal("AG001", (await svc.GetAgentAsync(id))!.Agent.Code);   // mã chuẩn hoá hoa
        }
    }

    [Fact]
    public async Task Agent_RejectsDuplicateCode()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, pvId) = await svc.CreateProvinceAsync("HCM", "TP. Hồ Chí Minh", null, true);
            var (_, _, dsId) = await svc.CreateDistrictAsync(pvId, "Q1", "Quận 1", null, true);
            await svc.CreateAgentAsync("AG001", "Đại lý A", pvId, dsId, null, true);
            var (ok, msg, _) = await svc.CreateAgentAsync("AG001", "Đại lý B", pvId, dsId, null, true);
            Assert.False(ok);
            Assert.Contains("đã tồn tại", msg);
        }
    }

    [Fact]
    public async Task Agent_RequiresActiveDistrict()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, pvId) = await svc.CreateProvinceAsync("HCM", "TP. Hồ Chí Minh", null, true);
            var (_, _, dsId) = await svc.CreateDistrictAsync(pvId, "Q1", "Quận 1", null, true);
            await svc.SetDistrictActiveAsync(dsId, false);
            var (ok, msg, _) = await svc.CreateAgentAsync("AG001", "Đại lý A", pvId, dsId, null, true);
            Assert.False(ok);
            Assert.Contains("ngừng hoạt động", msg);
        }
    }

    [Fact]
    public async Task Agent_RejectsDistrictNotInProvince()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, pvHCM) = await svc.CreateProvinceAsync("HCM", "TP. Hồ Chí Minh", null, true);
            var (_, _, pvHN) = await svc.CreateProvinceAsync("HN", "Hà Nội", null, true);
            var (_, _, dsHN) = await svc.CreateDistrictAsync(pvHN, "HK", "Hoàn Kiếm", null, true);
            // huyện thuộc HN nhưng khai tỉnh HCM → chặn
            var (ok, msg, _) = await svc.CreateAgentAsync("AG001", "Đại lý A", pvHCM, dsHN, null, true);
            Assert.False(ok);
            Assert.Contains("không thuộc tỉnh", msg);
        }
    }

    [Fact]
    public async Task Delete_BlockedWhenHasChildren()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, pvId) = await svc.CreateProvinceAsync("HCM", "TP. Hồ Chí Minh", null, true);
            var (_, _, dsId) = await svc.CreateDistrictAsync(pvId, "Q1", "Quận 1", null, true);
            await svc.CreateAgentAsync("AG001", "Đại lý A", pvId, dsId, null, true);

            // còn huyện → chặn xoá tỉnh
            Assert.False((await svc.DeleteProvinceAsync(pvId)).ok);
            // còn đại lý → chặn xoá huyện
            Assert.False((await svc.DeleteDistrictAsync(dsId)).ok);

            await svc.DeleteAgentAsync((await svc.ListAgentsAsync(null, null))[0].Agent.Id);
            Assert.True((await svc.DeleteDistrictAsync(dsId)).ok);
            Assert.True((await svc.DeleteProvinceAsync(pvId)).ok);
        }
    }

    [Fact]
    public async Task List_FiltersByActiveAndQuery()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, pvId) = await svc.CreateProvinceAsync("HCM", "TP. Hồ Chí Minh", null, true);
            var (_, _, dsId) = await svc.CreateDistrictAsync(pvId, "Q1", "Quận 1", null, true);
            await svc.CreateAgentAsync("AG-HCM", "Đại lý HCM", pvId, dsId, null, true);
            await svc.CreateAgentAsync("AG-HN", "Đại lý Hà Nội", pvId, dsId, null, false);
            Assert.Equal(2, (await svc.ListAgentsAsync(null, null)).Count);
            Assert.Single(await svc.ListAgentsAsync(null, true));
            Assert.Single(await svc.ListAgentsAsync("hà nội", null));
        }
    }
}
