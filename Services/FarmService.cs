using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;

namespace MiniOrigin.Services;

public record FarmView(Farm Farm);

public interface IFarmService
{
    Task<List<FarmView>> ListAsync(string? q, bool? activeOnly);
    Task<Farm?> GetAsync(int id);
    Task<(bool ok, string msg, int id)> CreateAsync(string code, string name, string? filePath, bool active);
    Task<(bool ok, string msg)> UpdateAsync(int id, string name, string? filePath, bool active);
    Task<(bool ok, string msg)> SetActiveAsync(int id, bool active);
    Task<(bool ok, string msg)> DeleteAsync(int id);
}

/// <summary>
/// Danh mục Trang trại (master) — port từ Mst_Farm của InBrand.
/// Luật (theo MstFarmManager.MstFarmCheckDB + Add/Update/Remove):
///  - FarmCode bắt buộc + duy nhất theo tenant (Add: CheckDB Flag.No → mã phải CHƯA tồn tại;
///    Update/Remove: CheckDB Flag.Yes → mã phải TỒN TẠI);
///  - FarmName bắt buộc (RequireField trên entity);
///  - FilePath tuỳ chọn (đường dẫn tệp đính kèm);
///  - cờ hoạt động FlagActive (mặc định Active khi tạo).
/// </summary>
public class FarmService(AppDbContext db) : IFarmService
{
    public async Task<List<FarmView>> ListAsync(string? q, bool? activeOnly)
    {
        var query = db.Farms.AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLower();
            query = query.Where(f => f.Code.ToLower().Contains(term) || f.Name.ToLower().Contains(term));
        }
        if (activeOnly == true) query = query.Where(f => f.Active);

        var farms = await query.OrderBy(f => f.Code).ToListAsync();
        return farms.Select(f => new FarmView(f)).ToList();
    }

    public Task<Farm?> GetAsync(int id) => db.Farms.FirstOrDefaultAsync(f => f.Id == id);

    public async Task<(bool ok, string msg, int id)> CreateAsync(string code, string name, string? filePath, bool active)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(code)) return (false, "Cần mã trang trại.", 0);
        if (string.IsNullOrWhiteSpace(name)) return (false, "Cần tên trang trại.", 0);
        // CheckDB Flag.No: mã phải CHƯA tồn tại.
        if (await db.Farms.AnyAsync(f => f.Code == code)) return (false, "Mã trang trại đã tồn tại.", 0);

        var farm = new Farm { Code = code, Name = name, FilePath = string.IsNullOrWhiteSpace(filePath) ? null : filePath.Trim(), Active = active };
        db.Farms.Add(farm); await db.SaveChangesAsync();
        return (true, "Đã tạo trang trại.", farm.Id);
    }

    public async Task<(bool ok, string msg)> UpdateAsync(int id, string name, string? filePath, bool active)
    {
        var farm = await db.Farms.FirstOrDefaultAsync(f => f.Id == id);
        if (farm == null) return (false, "Không tìm thấy trang trại.");
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name)) return (false, "Cần tên trang trại.");
        farm.Name = name;
        farm.FilePath = string.IsNullOrWhiteSpace(filePath) ? null : filePath.Trim();
        farm.Active = active;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật trang trại.");
    }

    public async Task<(bool ok, string msg)> SetActiveAsync(int id, bool active)
    {
        var farm = await db.Farms.FirstOrDefaultAsync(f => f.Id == id);
        if (farm == null) return (false, "Không tìm thấy trang trại.");
        farm.Active = active;
        await db.SaveChangesAsync();
        return (true, active ? "Đã kích hoạt trang trại." : "Đã ngừng trang trại.");
    }

    public async Task<(bool ok, string msg)> DeleteAsync(int id)
    {
        var farm = await db.Farms.FirstOrDefaultAsync(f => f.Id == id);
        if (farm == null) return (false, "Không tìm thấy trang trại.");
        db.Farms.Remove(farm); await db.SaveChangesAsync();
        return (true, "Đã xoá trang trại.");
    }
}
