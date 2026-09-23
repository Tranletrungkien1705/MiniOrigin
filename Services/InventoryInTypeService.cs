using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;

namespace MiniOrigin.Services;

public interface IInventoryInTypeService
{
    Task<List<InventoryInType>> ListAsync(string? q, bool? activeOnly);
    Task<InventoryInType?> GetAsync(int id);
    Task<(bool ok, string msg, int id)> CreateAsync(string? code, string? name, bool active);
    Task<(bool ok, string msg)> UpdateAsync(int id, string? name, bool active);
    Task<(bool ok, string msg)> SetActiveAsync(int id, bool active);
    Task<(bool ok, string msg)> DeleteAsync(int id);
}

/// <summary>
/// Danh mục Loại nhập kho (Mst_InvInType) — port từ Mst_InvInType của InBrand.
/// Phân loại mục đích/loại hình nhập kho (VD: Nhập thành phẩm, Nhập nguyên liệu, Nhập chuyển kho).
/// Luật (theo MstInvInTypeManager.MstInvInTypeCheckDB + Add/Update/Remove):
///  - mã loại nhập (InvInType) bắt buộc + duy nhất theo tenant
///    (Add: CheckDB Flag.No → phải CHƯA tồn tại; Update/Remove: CheckDB Flag.Yes → phải TỒN TẠI);
///  - tên loại nhập (InvInTypeName) bắt buộc;
///  - khi tạo: FlagActive=Active.
/// </summary>
public class InventoryInTypeService(AppDbContext db) : IInventoryInTypeService
{
    public async Task<List<InventoryInType>> ListAsync(string? q, bool? activeOnly)
    {
        var query = db.InventoryInTypes.AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLower();
            query = query.Where(t => t.Code.ToLower().Contains(term) || t.Name.ToLower().Contains(term));
        }
        if (activeOnly == true) query = query.Where(t => t.Active);

        return await query.OrderBy(t => t.Code).ToListAsync();
    }

    public Task<InventoryInType?> GetAsync(int id) => db.InventoryInTypes.FirstOrDefaultAsync(t => t.Id == id);

    public async Task<(bool ok, string msg, int id)> CreateAsync(string? code, string? name, bool active)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(code)) return (false, "Cần mã loại nhập kho.", 0);
        if (string.IsNullOrWhiteSpace(name)) return (false, "Cần tên loại nhập kho.", 0);

        // CheckDB Flag.No: mã loại nhập phải CHƯA tồn tại.
        if (await db.InventoryInTypes.AnyAsync(t => t.Code == code))
            return (false, "Mã loại nhập kho đã tồn tại.", 0);

        // Khi tạo: FlagActive=Active (theo MstInvInTypeManager.Add).
        var entity = new InventoryInType { Code = code, Name = name, Active = active };
        db.InventoryInTypes.Add(entity); await db.SaveChangesAsync();
        return (true, "Đã tạo loại nhập kho.", entity.Id);
    }

    public async Task<(bool ok, string msg)> UpdateAsync(int id, string? name, bool active)
    {
        var t = await db.InventoryInTypes.FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return (false, "Không tìm thấy loại nhập kho.");
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name)) return (false, "Cần tên loại nhập kho.");

        t.Name = name; t.Active = active;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật loại nhập kho.");
    }

    public async Task<(bool ok, string msg)> SetActiveAsync(int id, bool active)
    {
        var t = await db.InventoryInTypes.FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return (false, "Không tìm thấy loại nhập kho.");
        t.Active = active;
        await db.SaveChangesAsync();
        return (true, active ? "Đã kích hoạt loại nhập kho." : "Đã ngừng loại nhập kho.");
    }

    public async Task<(bool ok, string msg)> DeleteAsync(int id)
    {
        var t = await db.InventoryInTypes.FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return (false, "Không tìm thấy loại nhập kho.");
        db.InventoryInTypes.Remove(t); await db.SaveChangesAsync();
        return (true, "Đã xoá loại nhập kho.");
    }
}
