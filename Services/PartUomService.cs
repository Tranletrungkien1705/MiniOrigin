using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;

namespace MiniOrigin.Services;

public record PartUomView(PartUom Uom, string ProductCode, string ProductName);

public interface IPartUomService
{
    Task<List<PartUomView>> ListAsync(string? q, bool? activeOnly);
    Task<PartUomView?> GetAsync(int id);
    Task<(bool ok, string msg, int id)> CreateAsync(int productId, string unitCode, string stdUnitCode,
        double qty, double length, double width, double height, double volume, double weight, bool active);
    Task<(bool ok, string msg)> UpdateAsync(int id,
        double qty, double length, double width, double height, double volume, double weight, bool active);
    Task<(bool ok, string msg)> SetActiveAsync(int id, bool active);
    Task<(bool ok, string msg)> DeleteAsync(int id);
}

/// <summary>
/// Đơn vị quy đổi sản phẩm (UOM) — port từ Part_UOM của InBrand.
/// Quy đổi 1 đơn vị tính (PartUnitCode) của 1 sản phẩm (PartCode) về đơn vị CHUẨN (PartUnitCodeStd),
/// kèm hệ số quy đổi (Qty) và kích thước/khối lượng đóng gói.
/// Luật (theo PartUOMManager.PartUOMCheckDB + PartUOMAddMulti/Update/Remove):
///  - bộ 3 khoá (PartCode, PartUnitCode, PartUnitCodeStd) bắt buộc + duy nhất theo tenant
///    (Add: CheckDB Flag.No → phải CHƯA tồn tại; Update/Remove: CheckDB Flag.Yes → phải TỒN TẠI);
///  - sản phẩm (PartCode) phải TỒN TẠI & ĐANG HOẠT ĐỘNG (MstPartManager.MstPartCheckDB Flag.Yes + Flag.Active);
///  - đơn vị tính (PartUnitCode) và đơn vị chuẩn (PartUnitCodeStd) phải TỒN TẠI & ĐANG HOẠT ĐỘNG
///    (MstPartUnitManager.MstPartUnitCheckDB Flag.Yes + Flag.Active);
///  - Qty/Length/Width/Height/Volume/Weight bắt buộc, phải >= 0 (Range(0, MaxValue) trên entity);
///  - khi tạo: FlagActive=Active.
/// </summary>
public class PartUomService(AppDbContext db) : IPartUomService
{
    public async Task<List<PartUomView>> ListAsync(string? q, bool? activeOnly)
    {
        var query = db.PartUoms.Include(u => u.Product).AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLower();
            query = query.Where(u => u.UnitCode.ToLower().Contains(term)
                || u.StdUnitCode.ToLower().Contains(term)
                || (u.Product != null && (u.Product.Code.ToLower().Contains(term) || u.Product.Name.ToLower().Contains(term))));
        }
        if (activeOnly == true) query = query.Where(u => u.Active);

        var uoms = await query.OrderBy(u => u.ProductId).ThenBy(u => u.UnitCode).ThenBy(u => u.StdUnitCode).ToListAsync();
        return uoms.Select(u => new PartUomView(u, u.Product?.Code ?? "", u.Product?.Name ?? "")).ToList();
    }

    public async Task<PartUomView?> GetAsync(int id)
    {
        var u = await db.PartUoms.Include(x => x.Product).FirstOrDefaultAsync(x => x.Id == id);
        return u == null ? null : new PartUomView(u, u.Product?.Code ?? "", u.Product?.Name ?? "");
    }

    public async Task<(bool ok, string msg, int id)> CreateAsync(int productId, string unitCode, string stdUnitCode,
        double qty, double length, double width, double height, double volume, double weight, bool active)
    {
        unitCode = (unitCode ?? "").Trim().ToUpperInvariant();
        stdUnitCode = (stdUnitCode ?? "").Trim().ToUpperInvariant();
        if (productId <= 0) return (false, "Cần chọn sản phẩm.", 0);
        if (string.IsNullOrWhiteSpace(unitCode)) return (false, "Cần đơn vị tính.", 0);
        if (string.IsNullOrWhiteSpace(stdUnitCode)) return (false, "Cần đơn vị chuẩn.", 0);
        // Range(0, MaxValue): các giá trị số phải >= 0.
        if (qty < 0 || length < 0 || width < 0 || height < 0 || volume < 0 || weight < 0)
            return (false, "Hệ số quy đổi và kích thước/khối lượng phải >= 0.", 0);

        // CheckDB Flag.No: bộ 3 khoá (sản phẩm, đơn vị, đơn vị chuẩn) phải CHƯA tồn tại.
        if (await db.PartUoms.AnyAsync(u => u.ProductId == productId && u.UnitCode == unitCode && u.StdUnitCode == stdUnitCode))
            return (false, "Đơn vị quy đổi đã tồn tại.", 0);

        // Sản phẩm phải TỒN TẠI & ĐANG HOẠT ĐỘNG.
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId);
        if (product == null) return (false, "Không tìm thấy sản phẩm.", 0);

        // Đơn vị tính + đơn vị chuẩn phải TỒN TẠI & ĐANG HOẠT ĐỘNG.
        var unit = await db.PartUnits.FirstOrDefaultAsync(x => x.Code == unitCode);
        if (unit == null) return (false, "Không tìm thấy đơn vị tính.", 0);
        if (!unit.Active) return (false, "Đơn vị tính đang ngừng hoạt động.", 0);
        var stdUnit = await db.PartUnits.FirstOrDefaultAsync(x => x.Code == stdUnitCode);
        if (stdUnit == null) return (false, "Không tìm thấy đơn vị chuẩn.", 0);
        if (!stdUnit.Active) return (false, "Đơn vị chuẩn đang ngừng hoạt động.", 0);

        var uom = new PartUom
        {
            ProductId = productId, UnitCode = unitCode, StdUnitCode = stdUnitCode,
            Qty = qty, Length = length, Width = width, Height = height, Volume = volume, Weight = weight,
            Active = active
        };
        db.PartUoms.Add(uom); await db.SaveChangesAsync();
        return (true, "Đã tạo đơn vị quy đổi.", uom.Id);
    }

    public async Task<(bool ok, string msg)> UpdateAsync(int id,
        double qty, double length, double width, double height, double volume, double weight, bool active)
    {
        var uom = await db.PartUoms.FirstOrDefaultAsync(u => u.Id == id);
        if (uom == null) return (false, "Không tìm thấy đơn vị quy đổi.");
        if (qty < 0 || length < 0 || width < 0 || height < 0 || volume < 0 || weight < 0)
            return (false, "Hệ số quy đổi và kích thước/khối lượng phải >= 0.");

        uom.Qty = qty; uom.Length = length; uom.Width = width; uom.Height = height;
        uom.Volume = volume; uom.Weight = weight; uom.Active = active;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật đơn vị quy đổi.");
    }

    public async Task<(bool ok, string msg)> SetActiveAsync(int id, bool active)
    {
        var uom = await db.PartUoms.FirstOrDefaultAsync(u => u.Id == id);
        if (uom == null) return (false, "Không tìm thấy đơn vị quy đổi.");
        uom.Active = active;
        await db.SaveChangesAsync();
        return (true, active ? "Đã kích hoạt đơn vị quy đổi." : "Đã ngừng đơn vị quy đổi.");
    }

    public async Task<(bool ok, string msg)> DeleteAsync(int id)
    {
        var uom = await db.PartUoms.FirstOrDefaultAsync(u => u.Id == id);
        if (uom == null) return (false, "Không tìm thấy đơn vị quy đổi.");
        db.PartUoms.Remove(uom); await db.SaveChangesAsync();
        return (true, "Đã xoá đơn vị quy đổi.");
    }
}