using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;

namespace MiniOrigin.Services;

public interface IInventoryInDryTypeService
{
    Task<List<InventoryInDryType>> ListAsync(string? q, bool? activeOnly);
    Task<InventoryInDryType?> GetAsync(int id);
    Task<(bool ok, string msg, int id)> CreateAsync(string? code, string? name, bool active);
    Task<(bool ok, string msg)> UpdateAsync(int id, string? name, bool active);
    Task<(bool ok, string msg)> SetActiveAsync(int id, bool active);
    Task<(bool ok, string msg)> DeleteAsync(int id);
}

/// <summary>
/// Danh mục Loại nhập kho khô (Mst_InventoryInDryType) — port từ Mst_InventoryInDryType của InBrand.
/// Phân loại lô nguyên liệu nhập kho theo dạng khô (VD: Lô phụ gia, Lô liệu khô).
/// Luật (theo MstInventoryInDryTypeManager.MstInventoryInDryTypeCheckDB + Add/Update/Remove):
///  - mã loại nhập khô (InvInDryType) bắt buộc + duy nhất theo tenant
///    (Add: CheckDB Flag.No → phải CHƯA tồn tại; Update/Remove: CheckDB Flag.Yes → phải TỒN TẠI);
///  - tên loại nhập khô (InvInDryTypeName) bắt buộc;
///  - khi tạo: FlagActive=Active.
/// </summary>
public class InventoryInDryTypeService(AppDbContext db) : IInventoryInDryTypeService
{
    public async Task<List<InventoryInDryType>> ListAsync(string? q, bool? activeOnly)
    {
        var query = db.InventoryInDryTypes.AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLower();
            query = query.Where(t => t.Code.ToLower().Contains(term) || t.Name.ToLower().Contains(term));
        }
        if (activeOnly == true) query = query.Where(t => t.Active);

        return await query.OrderBy(t => t.Code).ToListAsync();
    }

    public Task<InventoryInDryType?> GetAsync(int id) => db.InventoryInDryTypes.FirstOrDefaultAsync(t => t.Id == id);

    public async Task<(bool ok, string msg, int id)> CreateAsync(string? code, string? name, bool active)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(code)) return (false, "Cần mã loại nhập kho khô.", 0);
        if (string.IsNullOrWhiteSpace(name)) return (false, "Cần tên loại nhập kho khô.", 0);

        // CheckDB Flag.No: mã loại nhập khô phải CHƯA tồn tại.
        if (await db.InventoryInDryTypes.AnyAsync(t => t.Code == code))
            return (false, "Mã loại nhập kho khô đã tồn tại.", 0);

        // Khi tạo: FlagActive=Active (theo MstInventoryInDryTypeManager.Add).
        var entity = new InventoryInDryType { Code = code, Name = name, Active = active };
        db.InventoryInDryTypes.Add(entity); await db.SaveChangesAsync();
        return (true, "Đã tạo loại nhập kho khô.", entity.Id);
    }

    public async Task<(bool ok, string msg)> UpdateAsync(int id, string? name, bool active)
    {
        var t = await db.InventoryInDryTypes.FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return (false, "Không tìm thấy loại nhập kho khô.");
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name)) return (false, "Cần tên loại nhập kho khô.");

        t.Name = name; t.Active = active;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật loại nhập kho khô.");
    }

    public async Task<(bool ok, string msg)> SetActiveAsync(int id, bool active)
    {
        var t = await db.InventoryInDryTypes.FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return (false, "Không tìm thấy loại nhập kho khô.");
        t.Active = active;
        await db.SaveChangesAsync();
        return (true, active ? "Đã kích hoạt loại nhập kho khô." : "Đã ngừng loại nhập kho khô.");
    }

    public async Task<(bool ok, string msg)> DeleteAsync(int id)
    {
        var t = await db.InventoryInDryTypes.FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return (false, "Không tìm thấy loại nhập kho khô.");
        db.InventoryInDryTypes.Remove(t); await db.SaveChangesAsync();
        return (true, "Đã xoá loại nhập kho khô.");
    }
}
