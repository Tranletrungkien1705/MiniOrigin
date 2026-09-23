using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;

namespace MiniOrigin.Services;

public record InventoryBlockView(InventoryBlock Block, string? ShelfName);

public interface IInventoryBlockService
{
    Task<List<InventoryBlockView>> ListAsync(string? q, bool? activeOnly);
    Task<InventoryBlockView?> GetAsync(int id);
    Task<(bool ok, string msg, int id)> CreateAsync(string code, string shelfCode, string? description,
        double length, double width, double height, string? remark, bool active);
    Task<(bool ok, string msg)> UpdateAsync(int id, string? description,
        double length, double width, double height, string? remark, bool active);
    Task<(bool ok, string msg)> SetActiveAsync(int id, bool active);
    Task<(bool ok, string msg)> DeleteAsync(int id);
}

/// <summary>
/// Danh mục Khu vực kho / Kệ hàng (master) — port từ Mst_InventoryBlock của InBrand.
/// Một khu vực (InvBlockCode) chứa nhiều kệ (ShelfCode); khoá ghép (InvBlockCode, ShelfCode).
/// Luật (theo MstInventoryBlockManager.MstInventoryBlockCheckDB + Add/Update/Remove):
///  - cặp (InvBlockCode, ShelfCode) bắt buộc + duy nhất theo tenant (Add: CheckDB Flag.No → phải CHƯA tồn tại;
///    Update/Remove: CheckDB Flag.Yes → phải TỒN TẠI);
///  - ShelfCode đồng thời là InvCode của kho chứa kệ → kho phải TỒN TẠI & ĐANG HOẠT ĐỘNG
///    (MstInventoryManager.MstInventoryCheckDB Flag.Yes + Flag.Active);
///  - Length/Width/Height bắt buộc, phải >= 0 (Range(0, MaxValue) trên entity);
///  - khi tạo: FlagActive=Active.
/// </summary>
public class InventoryBlockService(AppDbContext db) : IInventoryBlockService
{
    public async Task<List<InventoryBlockView>> ListAsync(string? q, bool? activeOnly)
    {
        var query = db.InventoryBlocks.Include(b => b.Shelf).AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLower();
            query = query.Where(b => b.Code.ToLower().Contains(term)
                || b.ShelfCode.ToLower().Contains(term)
                || (b.Description != null && b.Description.ToLower().Contains(term)));
        }
        if (activeOnly == true) query = query.Where(b => b.Active);

        var blocks = await query.OrderBy(b => b.Code).ThenBy(b => b.ShelfCode).ToListAsync();
        return blocks.Select(b => new InventoryBlockView(b, b.Shelf?.Name)).ToList();
    }

    public async Task<InventoryBlockView?> GetAsync(int id)
    {
        var b = await db.InventoryBlocks.Include(x => x.Shelf).FirstOrDefaultAsync(x => x.Id == id);
        return b == null ? null : new InventoryBlockView(b, b.Shelf?.Name);
    }

    public async Task<(bool ok, string msg, int id)> CreateAsync(string code, string shelfCode, string? description,
        double length, double width, double height, string? remark, bool active)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        shelfCode = (shelfCode ?? "").Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code)) return (false, "Cần mã khu vực kho.", 0);
        if (string.IsNullOrWhiteSpace(shelfCode)) return (false, "Cần mã kệ (kho chứa kệ).", 0);
        // Range(0, MaxValue): kích thước phải >= 0.
        if (length < 0 || width < 0 || height < 0) return (false, "Kích thước (dài/rộng/cao) phải >= 0.", 0);

        // CheckDB Flag.No: cặp (khu vực, kệ) phải CHƯA tồn tại.
        if (await db.InventoryBlocks.AnyAsync(b => b.Code == code && b.ShelfCode == shelfCode))
            return (false, "Khu vực/kệ đã tồn tại.", 0);

        // ShelfCode = InvCode của kho → kho phải TỒN TẠI & ĐANG HOẠT ĐỘNG.
        var shelf = await db.Inventories.FirstOrDefaultAsync(i => i.Code == shelfCode);
        if (shelf == null) return (false, "Không tìm thấy kho chứa kệ.", 0);
        if (!shelf.Active) return (false, "Kho chứa kệ đang ngừng hoạt động.", 0);

        var block = new InventoryBlock
        {
            Code = code, ShelfCode = shelfCode,
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            Length = length, Width = width, Height = height,
            Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim(),
            Active = active
        };
        db.InventoryBlocks.Add(block); await db.SaveChangesAsync();
        return (true, "Đã tạo khu vực kho.", block.Id);
    }

    public async Task<(bool ok, string msg)> UpdateAsync(int id, string? description,
        double length, double width, double height, string? remark, bool active)
    {
        var block = await db.InventoryBlocks.FirstOrDefaultAsync(b => b.Id == id);
        if (block == null) return (false, "Không tìm thấy khu vực kho.");
        if (length < 0 || width < 0 || height < 0) return (false, "Kích thước (dài/rộng/cao) phải >= 0.");

        block.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        block.Length = length; block.Width = width; block.Height = height;
        block.Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim();
        block.Active = active;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật khu vực kho.");
    }

    public async Task<(bool ok, string msg)> SetActiveAsync(int id, bool active)
    {
        var block = await db.InventoryBlocks.FirstOrDefaultAsync(b => b.Id == id);
        if (block == null) return (false, "Không tìm thấy khu vực kho.");
        block.Active = active;
        await db.SaveChangesAsync();
        return (true, active ? "Đã kích hoạt khu vực kho." : "Đã ngừng khu vực kho.");
    }

    public async Task<(bool ok, string msg)> DeleteAsync(int id)
    {
        var block = await db.InventoryBlocks.FirstOrDefaultAsync(b => b.Id == id);
        if (block == null) return (false, "Không tìm thấy khu vực kho.");
        db.InventoryBlocks.Remove(block); await db.SaveChangesAsync();
        return (true, "Đã xoá khu vực kho.");
    }
}