using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;

namespace MiniOrigin.Services;

public record ProvinceView(Province Province, int DistrictCount, int AgentCount);
public record DistrictView(District District, string? ProvinceName, int AgentCount);
public record AgentView(Agent Agent, string? ProvinceName, string? DistrictName);

public interface IAgentService
{
    // Tỉnh/Thành (Mst_Province)
    Task<List<ProvinceView>> ListProvincesAsync(string? q, bool? activeOnly);
    Task<(bool ok, string msg, int id)> CreateProvinceAsync(string code, string name, string? remark, bool active);
    Task<(bool ok, string msg)> UpdateProvinceAsync(int id, string name, string? remark, bool active);
    Task<(bool ok, string msg)> SetProvinceActiveAsync(int id, bool active);
    Task<(bool ok, string msg)> DeleteProvinceAsync(int id);

    // Quận/Huyện (Mst_District)
    Task<List<DistrictView>> ListDistrictsAsync(int? provinceId, string? q, bool? activeOnly);
    Task<(bool ok, string msg, int id)> CreateDistrictAsync(int provinceId, string code, string name, string? remark, bool active);
    Task<(bool ok, string msg)> UpdateDistrictAsync(int id, string name, string? remark, bool active);
    Task<(bool ok, string msg)> SetDistrictActiveAsync(int id, bool active);
    Task<(bool ok, string msg)> DeleteDistrictAsync(int id);

    // Đại lý uỷ quyền (Mst_Agent)
    Task<List<AgentView>> ListAgentsAsync(string? q, bool? activeOnly);
    Task<AgentView?> GetAgentAsync(int id);
    Task<(bool ok, string msg, int id)> CreateAgentAsync(string code, string name, int provinceId, int districtId, string? address, bool active);
    Task<(bool ok, string msg)> UpdateAgentAsync(int id, string name, string? address, bool active);
    Task<(bool ok, string msg)> SetAgentActiveAsync(int id, bool active);
    Task<(bool ok, string msg)> DeleteAgentAsync(int id);
}

/// <summary>
/// Danh mục địa lý & Đại lý uỷ quyền — port từ Mst_Province / Mst_District / Mst_Agent của InBrand.
/// Cây địa lý: Tỉnh → Huyện → Đại lý uỷ quyền.
/// Luật (theo MstProvinceManager / MstDistrictManager / MstAgentManager):
///  - mã bắt buộc + duy nhất theo tenant (Add: CheckDB Flag.No → mã phải CHƯA tồn tại;
///    Update/Remove: CheckDB Flag.Yes → mã phải TỒN TẠI);
///  - tên bắt buộc;
///  - Huyện thuộc 1 Tỉnh phải TỒN TẠI & ĐANG HOẠT ĐỘNG;
///  - Đại lý uỷ quyền thuộc cặp (Tỉnh, Huyện) phải TỒN TẠI & ĐANG HOẠT ĐỘNG;
///  - chặn xoá khi còn dữ liệu con tham chiếu (giữ toàn vẹn cây địa lý).
/// </summary>
public class AgentService(AppDbContext db) : IAgentService
{
    // ---------- Tỉnh/Thành ----------

    public async Task<List<ProvinceView>> ListProvincesAsync(string? q, bool? activeOnly)
    {
        var query = db.Provinces.AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLower();
            query = query.Where(p => p.Code.ToLower().Contains(term) || p.Name.ToLower().Contains(term));
        }
        if (activeOnly == true) query = query.Where(p => p.Active);

        var provinces = await query.OrderBy(p => p.Code).ToListAsync();
        var districtCounts = await db.Districts.GroupBy(d => d.ProvinceId)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        var agentCounts = await db.Agents.GroupBy(a => a.ProvinceId)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        return provinces.Select(p => new ProvinceView(p,
            districtCounts.FirstOrDefault(c => c.Key == p.Id)?.Count ?? 0,
            agentCounts.FirstOrDefault(c => c.Key == p.Id)?.Count ?? 0)).ToList();
    }

    public async Task<(bool ok, string msg, int id)> CreateProvinceAsync(string code, string name, string? remark, bool active)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(code)) return (false, "Cần mã tỉnh.", 0);
        if (string.IsNullOrWhiteSpace(name)) return (false, "Cần tên tỉnh.", 0);
        // CheckDB Flag.No: mã phải CHƯA tồn tại.
        if (await db.Provinces.AnyAsync(p => p.Code == code)) return (false, "Mã tỉnh đã tồn tại.", 0);

        var province = new Province { Code = code, Name = name, Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim(), Active = active };
        db.Provinces.Add(province); await db.SaveChangesAsync();
        return (true, "Đã tạo tỉnh.", province.Id);
    }

    public async Task<(bool ok, string msg)> UpdateProvinceAsync(int id, string name, string? remark, bool active)
    {
        var province = await db.Provinces.FirstOrDefaultAsync(p => p.Id == id);
        if (province == null) return (false, "Không tìm thấy tỉnh.");
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name)) return (false, "Cần tên tỉnh.");
        province.Name = name;
        province.Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim();
        province.Active = active;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật tỉnh.");
    }

    public async Task<(bool ok, string msg)> SetProvinceActiveAsync(int id, bool active)
    {
        var province = await db.Provinces.FirstOrDefaultAsync(p => p.Id == id);
        if (province == null) return (false, "Không tìm thấy tỉnh.");
        province.Active = active;
        await db.SaveChangesAsync();
        return (true, active ? "Đã kích hoạt tỉnh." : "Đã ngừng tỉnh.");
    }

    public async Task<(bool ok, string msg)> DeleteProvinceAsync(int id)
    {
        var province = await db.Provinces.FirstOrDefaultAsync(p => p.Id == id);
        if (province == null) return (false, "Không tìm thấy tỉnh.");
        if (await db.Districts.AnyAsync(d => d.ProvinceId == id)) return (false, "Không thể xoá: còn huyện thuộc tỉnh này.");
        if (await db.Agents.AnyAsync(a => a.ProvinceId == id)) return (false, "Không thể xoá: còn đại lý uỷ quyền thuộc tỉnh này.");
        db.Provinces.Remove(province); await db.SaveChangesAsync();
        return (true, "Đã xoá tỉnh.");
    }

    // ---------- Quận/Huyện ----------

    public async Task<List<DistrictView>> ListDistrictsAsync(int? provinceId, string? q, bool? activeOnly)
    {
        var query = db.Districts.Include(d => d.Province).AsQueryable();
        if (provinceId is > 0) query = query.Where(d => d.ProvinceId == provinceId);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLower();
            query = query.Where(d => d.Code.ToLower().Contains(term) || d.Name.ToLower().Contains(term));
        }
        if (activeOnly == true) query = query.Where(d => d.Active);

        var districts = await query.OrderBy(d => d.Code).ToListAsync();
        var agentCounts = await db.Agents.GroupBy(a => a.DistrictId)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        return districts.Select(d => new DistrictView(d, d.Province?.Name,
            agentCounts.FirstOrDefault(c => c.Key == d.Id)?.Count ?? 0)).ToList();
    }

    public async Task<(bool ok, string msg, int id)> CreateDistrictAsync(int provinceId, string code, string name, string? remark, bool active)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(code)) return (false, "Cần mã huyện.", 0);
        if (string.IsNullOrWhiteSpace(name)) return (false, "Cần tên huyện.", 0);

        // Tỉnh chứa huyện phải TỒN TẠI & ĐANG HOẠT ĐỘNG.
        var province = await db.Provinces.FirstOrDefaultAsync(p => p.Id == provinceId);
        if (province == null) return (false, "Không tìm thấy tỉnh.", 0);
        if (!province.Active) return (false, "Tỉnh đang ngừng hoạt động.", 0);

        // CheckDB Flag.No: cặp (tỉnh, mã huyện) phải CHƯA tồn tại.
        if (await db.Districts.AnyAsync(d => d.ProvinceId == provinceId && d.Code == code))
            return (false, "Mã huyện đã tồn tại trong tỉnh này.", 0);

        var district = new District { ProvinceId = provinceId, Code = code, Name = name, Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim(), Active = active };
        db.Districts.Add(district); await db.SaveChangesAsync();
        return (true, "Đã tạo huyện.", district.Id);
    }

    public async Task<(bool ok, string msg)> UpdateDistrictAsync(int id, string name, string? remark, bool active)
    {
        var district = await db.Districts.FirstOrDefaultAsync(d => d.Id == id);
        if (district == null) return (false, "Không tìm thấy huyện.");
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name)) return (false, "Cần tên huyện.");
        district.Name = name;
        district.Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim();
        district.Active = active;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật huyện.");
    }

    public async Task<(bool ok, string msg)> SetDistrictActiveAsync(int id, bool active)
    {
        var district = await db.Districts.FirstOrDefaultAsync(d => d.Id == id);
        if (district == null) return (false, "Không tìm thấy huyện.");
        district.Active = active;
        await db.SaveChangesAsync();
        return (true, active ? "Đã kích hoạt huyện." : "Đã ngừng huyện.");
    }

    public async Task<(bool ok, string msg)> DeleteDistrictAsync(int id)
    {
        var district = await db.Districts.FirstOrDefaultAsync(d => d.Id == id);
        if (district == null) return (false, "Không tìm thấy huyện.");
        if (await db.Agents.AnyAsync(a => a.DistrictId == id)) return (false, "Không thể xoá: còn đại lý uỷ quyền thuộc huyện này.");
        db.Districts.Remove(district); await db.SaveChangesAsync();
        return (true, "Đã xoá huyện.");
    }

    // ---------- Đại lý uỷ quyền ----------

    public async Task<List<AgentView>> ListAgentsAsync(string? q, bool? activeOnly)
    {
        var query = db.Agents.Include(a => a.Province).Include(a => a.District).AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLower();
            query = query.Where(a => a.Code.ToLower().Contains(term) || a.Name.ToLower().Contains(term));
        }
        if (activeOnly == true) query = query.Where(a => a.Active);

        var agents = await query.OrderBy(a => a.Code).ToListAsync();
        return agents.Select(a => new AgentView(a, a.Province?.Name, a.District?.Name)).ToList();
    }

    public async Task<AgentView?> GetAgentAsync(int id)
    {
        var a = await db.Agents.Include(x => x.Province).Include(x => x.District).FirstOrDefaultAsync(x => x.Id == id);
        return a == null ? null : new AgentView(a, a.Province?.Name, a.District?.Name);
    }

    public async Task<(bool ok, string msg, int id)> CreateAgentAsync(string code, string name, int provinceId, int districtId, string? address, bool active)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(code)) return (false, "Cần mã đại lý uỷ quyền.", 0);
        if (string.IsNullOrWhiteSpace(name)) return (false, "Cần tên đại lý uỷ quyền.", 0);
        // CheckDB Flag.No: mã phải CHƯA tồn tại.
        if (await db.Agents.AnyAsync(a => a.Code == code)) return (false, "Mã đại lý uỷ quyền đã tồn tại.", 0);

        // Tỉnh phải TỒN TẠI & ĐANG HOẠT ĐỘNG.
        var province = await db.Provinces.FirstOrDefaultAsync(p => p.Id == provinceId);
        if (province == null) return (false, "Không tìm thấy tỉnh.", 0);
        if (!province.Active) return (false, "Tỉnh đang ngừng hoạt động.", 0);

        // Huyện phải TỒN TẠI & ĐANG HOẠT ĐỘNG và thuộc đúng tỉnh đã chọn.
        var district = await db.Districts.FirstOrDefaultAsync(d => d.Id == districtId);
        if (district == null) return (false, "Không tìm thấy huyện.", 0);
        if (!district.Active) return (false, "Huyện đang ngừng hoạt động.", 0);
        if (district.ProvinceId != provinceId) return (false, "Huyện không thuộc tỉnh đã chọn.", 0);

        var agent = new Agent
        {
            Code = code, Name = name, ProvinceId = provinceId, DistrictId = districtId,
            Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim(), Active = active
        };
        db.Agents.Add(agent); await db.SaveChangesAsync();
        return (true, "Đã tạo đại lý uỷ quyền.", agent.Id);
    }

    public async Task<(bool ok, string msg)> UpdateAgentAsync(int id, string name, string? address, bool active)
    {
        var agent = await db.Agents.FirstOrDefaultAsync(a => a.Id == id);
        if (agent == null) return (false, "Không tìm thấy đại lý uỷ quyền.");
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name)) return (false, "Cần tên đại lý uỷ quyền.");
        agent.Name = name;
        agent.Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
        agent.Active = active;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật đại lý uỷ quyền.");
    }

    public async Task<(bool ok, string msg)> SetAgentActiveAsync(int id, bool active)
    {
        var agent = await db.Agents.FirstOrDefaultAsync(a => a.Id == id);
        if (agent == null) return (false, "Không tìm thấy đại lý uỷ quyền.");
        agent.Active = active;
        await db.SaveChangesAsync();
        return (true, active ? "Đã kích hoạt đại lý uỷ quyền." : "Đã ngừng đại lý uỷ quyền.");
    }

    public async Task<(bool ok, string msg)> DeleteAgentAsync(int id)
    {
        var agent = await db.Agents.FirstOrDefaultAsync(a => a.Id == id);
        if (agent == null) return (false, "Không tìm thấy đại lý uỷ quyền.");
        db.Agents.Remove(agent); await db.SaveChangesAsync();
        return (true, "Đã xoá đại lý uỷ quyền.");
    }
}
