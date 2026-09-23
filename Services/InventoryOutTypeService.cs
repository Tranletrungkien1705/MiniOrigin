using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;

namespace MiniOrigin.Services;

public interface IInventoryOutTypeService
{
    Task<List<InventoryOutType>> ListAsync(string? q, bool? activeOnly);
    Task<InventoryOutType?> GetAsync(int id);
    Task<(bool ok, string msg, int id)> CreateAsync(string? code, string? name, bool statistic, bool active);
    Task<(bool ok, string msg)> UpdateAsync(int id, string? name, bool statistic, bool active);
    Task<(bool ok, string msg)> SetActiveAsync(int id, bool active);
    Task<(bool ok, string msg)> DeleteAsync(int id);
}

/// <summary>
/// Danh mục Loại xuất kho (Mst_InventoryOutType) — port từ Mst_InventoryOutType của InBrand.
/// Phân loại mục đích/loại hình xuất kho (VD: Xuất bán, Xuất trả NCC, Xuất chuyển kho).
/// Luật (theo MstInventoryOutTypeManager.MstInventoryOutTypeCheckDB + Add/Update/Remove):
///  - mã loại xuất (InvOutType) bắt buộc + duy nhất theo tenant
///    (Add: CheckDB Flag.No → phải CHƯA tồn tại; Update/Remove: CheckDB Flag.Yes → phải TỒN TẠI);
///  - tên loại xuất (InvOutTypeName) bắt buộc;
///  - khi tạo: FlagActive=Active, FlagStatistic=Active.
/// </summary>
public class InventoryOutTypeService(AppDbContext db) : IInventoryOutTypeService
{
    public async Task<List<InventoryOutType>> ListAsync(string? q, bool? activeOnly)
    {
        var query = db.InventoryOutTypes.AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLower();
            query = query.Where(t => t.Code.ToLower().Contains(term) || t.Name.ToLower().Contains(term));
        }
        if (activeOnly == true) query = query.Where(t => t.Active);

        return await query.OrderBy(t => t.Code).ToListAsync();
    }

    public Task<InventoryOutType?> GetAsync(int id) => db.InventoryOutTypes.FirstOrDefaultAsync(t => t.Id == id);

    public async Task<(bool ok, string msg, int id)> CreateAsync(string? code, string? name, bool statistic, bool active)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(code)) return (false, "Cần mã loại xuất kho.", 0);
        if (string.IsNullOrWhiteSpace(name)) return (false, "Cần tên loại xuất kho.", 0);

        // CheckDB Flag.No: mã loại xuất phải CHƯA tồn tại.
        if (await db.InventoryOutTypes.AnyAsync(t => t.Code == code))
            return (false, "Mã loại xuất kho đã tồn tại.", 0);

        // Khi tạo: FlagActive=Active, FlagStatistic=Active (theo MstInventoryOutTypeManager.Add).
        var entity = new InventoryOutType { Code = code, Name = name, Statistic = statistic, Active = active };
        db.InventoryOutTypes.Add(entity); await db.SaveChangesAsync();
        return (true, "Đã tạo loại xuất kho.", entity.Id);
    }

    public async Task<(bool ok, string msg)> UpdateAsync(int id, string? name, bool statistic, bool active)
    {
        var t = await db.InventoryOutTypes.FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return (false, "Không tìm thấy loại xuất kho.");
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name)) return (false, "Cần tên loại xuất kho.");

        t.Name = name; t.Statistic = statistic; t.Active = active;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật loại xuất kho.");
    }

    public async Task<(bool ok, string msg)> SetActiveAsync(int id, bool active)
    {
        var t = await db.InventoryOutTypes.FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return (false, "Không tìm thấy loại xuất kho.");
        t.Active = active;
        await db.SaveChangesAsync();
        return (true, active ? "Đã kích hoạt loại xuất kho." : "Đã ngừng loại xuất kho.");
    }

    public async Task<(bool ok, string msg)> DeleteAsync(int id)
    {
        var t = await db.InventoryOutTypes.FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return (false, "Không tìm thấy loại xuất kho.");
        db.InventoryOutTypes.Remove(t); await db.SaveChangesAsync();
        return (true, "Đã xoá loại xuất kho.");
    }
}
