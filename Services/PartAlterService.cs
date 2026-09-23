using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;

namespace MiniOrigin.Services;

public record PartAlterView(PartAlter Alter, string ProductCode, string ProductName,
    string AlterProductCode, string AlterProductName);

public interface IPartAlterService
{
    Task<List<PartAlterView>> ListAsync(string? q, bool? activeOnly);
    Task<PartAlterView?> GetAsync(int id);
    Task<(bool ok, string msg, int id)> CreateAsync(int productId, int alterProductId, int seq, bool active);
    Task<(bool ok, string msg)> UpdateAsync(int id, int seq, bool active);
    Task<(bool ok, string msg)> SetActiveAsync(int id, bool active);
    Task<(bool ok, string msg)> DeleteAsync(int id);
}

/// <summary>
/// Sản phẩm thay thế (Part_PartAlter) — port từ Part_PartAlter của InBrand.
/// Khai báo 1 sản phẩm (PartCode) có thể được thay thế bằng 1 sản phẩm khác (PartCodeAlter),
/// kèm thứ tự ưu tiên thay thế (PartAlterSeq). Khoá ghép (PartCode, PartCodeAlter).
/// Luật (theo PartPartAlterManager.PartPartAlterAddMulti/UpdateMulti/Remove + PartPartAlterCheckDB
///       + PartPartAlterProvider.Part_PartAlter_CheckDuplicateSeq):
///  - cặp (PartCode, PartCodeAlter) bắt buộc + duy nhất theo tenant
///    (Add: CheckDB Flag.No → phải CHƯA tồn tại; Update/Remove: CheckDB Flag.Yes → phải TỒN TẠI);
///  - cả sản phẩm gốc (PartCode) và sản phẩm thay thế (PartCodeAlter) phải TỒN TẠI & ĐANG HOẠT ĐỘNG
///    (MstPartManager.MstPartCheckDB Flag.Yes + Flag.Active);
///  - PartAlterSeq bắt buộc, phải >= 0;
///  - trong cùng 1 sản phẩm gốc, PartAlterSeq KHÔNG được trùng nhau (Part_PartAlter_CheckDuplicateSeq);
///  - khi tạo: FlagActive=Active.
/// </summary>
public class PartAlterService(AppDbContext db) : IPartAlterService
{
    public async Task<List<PartAlterView>> ListAsync(string? q, bool? activeOnly)
    {
        var query = db.PartAlters.Include(a => a.Product).Include(a => a.AlterProduct).AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLower();
            query = query.Where(a =>
                (a.Product != null && (a.Product.Code.ToLower().Contains(term) || a.Product.Name.ToLower().Contains(term)))
                || (a.AlterProduct != null && (a.AlterProduct.Code.ToLower().Contains(term) || a.AlterProduct.Name.ToLower().Contains(term))));
        }
        if (activeOnly == true) query = query.Where(a => a.Active);

        var alters = await query.OrderBy(a => a.ProductId).ThenBy(a => a.Seq).ToListAsync();
        return alters.Select(a => new PartAlterView(a,
            a.Product?.Code ?? "", a.Product?.Name ?? "",
            a.AlterProduct?.Code ?? "", a.AlterProduct?.Name ?? "")).ToList();
    }

    public async Task<PartAlterView?> GetAsync(int id)
    {
        var a = await db.PartAlters.Include(x => x.Product).Include(x => x.AlterProduct).FirstOrDefaultAsync(x => x.Id == id);
        return a == null ? null : new PartAlterView(a,
            a.Product?.Code ?? "", a.Product?.Name ?? "",
            a.AlterProduct?.Code ?? "", a.AlterProduct?.Name ?? "");
    }

    public async Task<(bool ok, string msg, int id)> CreateAsync(int productId, int alterProductId, int seq, bool active)
    {
        if (productId <= 0) return (false, "Cần chọn sản phẩm gốc.", 0);
        if (alterProductId <= 0) return (false, "Cần chọn sản phẩm thay thế.", 0);
        if (productId == alterProductId) return (false, "Sản phẩm thay thế phải khác sản phẩm gốc.", 0);
        // PartAlterSeq bắt buộc, phải >= 0.
        if (seq < 0) return (false, "Thứ tự thay thế phải >= 0.", 0);

        // CheckDB Flag.No: cặp (sản phẩm gốc, sản phẩm thay thế) phải CHƯA tồn tại.
        if (await db.PartAlters.AnyAsync(a => a.ProductId == productId && a.AlterProductId == alterProductId))
            return (false, "Cặp sản phẩm thay thế đã tồn tại.", 0);

        // Sản phẩm gốc phải TỒN TẠI & ĐANG HOẠT ĐỘNG.
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId);
        if (product == null) return (false, "Không tìm thấy sản phẩm gốc.", 0);

        // Sản phẩm thay thế phải TỒN TẠI & ĐANG HOẠT ĐỘNG.
        var alter = await db.Products.FirstOrDefaultAsync(p => p.Id == alterProductId);
        if (alter == null) return (false, "Không tìm thấy sản phẩm thay thế.", 0);

        // Part_PartAlter_CheckDuplicateSeq: trong cùng 1 sản phẩm gốc, thứ tự thay thế không được trùng.
        if (await db.PartAlters.AnyAsync(a => a.ProductId == productId && a.Seq == seq))
            return (false, "Thứ tự thay thế đã dùng cho sản phẩm gốc này.", 0);

        var entity = new PartAlter { ProductId = productId, AlterProductId = alterProductId, Seq = seq, Active = active };
        db.PartAlters.Add(entity); await db.SaveChangesAsync();
        return (true, "Đã tạo sản phẩm thay thế.", entity.Id);
    }

    public async Task<(bool ok, string msg)> UpdateAsync(int id, int seq, bool active)
    {
        var a = await db.PartAlters.FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return (false, "Không tìm thấy sản phẩm thay thế.");
        if (seq < 0) return (false, "Thứ tự thay thế phải >= 0.");

        // Part_PartAlter_CheckDuplicateSeq: thứ tự mới không được trùng với dòng khác cùng sản phẩm gốc.
        if (await db.PartAlters.AnyAsync(x => x.Id != id && x.ProductId == a.ProductId && x.Seq == seq))
            return (false, "Thứ tự thay thế đã dùng cho sản phẩm gốc này.");

        a.Seq = seq; a.Active = active;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật sản phẩm thay thế.");
    }

    public async Task<(bool ok, string msg)> SetActiveAsync(int id, bool active)
    {
        var a = await db.PartAlters.FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return (false, "Không tìm thấy sản phẩm thay thế.");
        a.Active = active;
        await db.SaveChangesAsync();
        return (true, active ? "Đã kích hoạt sản phẩm thay thế." : "Đã ngừng sản phẩm thay thế.");
    }

    public async Task<(bool ok, string msg)> DeleteAsync(int id)
    {
        var a = await db.PartAlters.FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return (false, "Không tìm thấy sản phẩm thay thế.");
        db.PartAlters.Remove(a); await db.SaveChangesAsync();
        return (true, "Đã xoá sản phẩm thay thế.");
    }
}
