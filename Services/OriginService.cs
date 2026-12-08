using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;

namespace MiniOrigin.Services;

public record KdeValue(string Label, string Value, string? Unit);
public record EventView(TraceEvent Ev, List<KdeValue> Kdes);
public record LotTrace(Lot Lot, List<EventView> Events, List<LotTrace> Parents, int Depth);
public record OriginDash(int Lots, int Events, int Ctes, int Glns, List<Lot> Recent);
public record PagedResult<T>(List<T> Items, int TotalCount, int Page, int PageSize, int TotalPages);

public interface IOriginService
{
    Task<List<Cte>> CtesAsync();
    Task<Cte?> GetCteAsync(int id);
    Task<(bool ok, string msg, int id)> CreateCteAsync(Cte c);
    Task<(bool ok, string msg)> UpdateCteAsync(int id, Cte c);
    Task<(bool ok, string msg)> DeleteCteAsync(int id);
    Task<(bool ok, string msg)> AddKdeAsync(KdeDef k);
    Task<(bool ok, string msg)> UpdateKdeAsync(int cteId, int kdeId, KdeDef k);
    Task<(bool ok, string msg)> DeleteKdeAsync(int cteId, int kdeId);

    Task<List<Gln>> GlnsAsync();
    Task<(bool ok, string msg)> CreateGlnAsync(Gln g);
    Task<(bool ok, string msg)> UpdateGlnAsync(int id, Gln g);
    Task<(bool ok, string msg)> DeleteGlnAsync(int id);

    Task<List<Product>> ProductsAsync();
    Task<Product> EnsureProductAsync(string name, string? unit);
    Task<(bool ok, string msg, int id)> CreateProductAsync(Product p);
    Task<(bool ok, string msg)> UpdateProductAsync(int id, Product p);
    Task<(bool ok, string msg)> DeleteProductAsync(int id);

    Task<List<Lot>> LotsAsync(string? q);
    Task<Lot?> GetLotAsync(int id);
    Task<(bool ok, string msg, int id)> CreateLotAsync(string code, string productName, string? unit, decimal qty, int? originGlnId);
    Task<(bool ok, string msg)> UpdateLotAsync(int id, string? productName, string? unit, decimal qty, int? originGlnId, string? hsCode, decimal fobUnitValue, string? batchNumber);
    Task<(bool ok, string msg)> DeleteLotAsync(int id);
    Task<(bool ok, string msg)> UpdateLotStatusAsync(int lotId, LotStatus status);
    Task<(bool ok, string msg)> AddEventAsync(int lotId, int cteId, int? glnId, DateTime when, string? op, string? note, Dictionary<string, string> kde, string? bizStep = null, string? disposition = null);
    Task<(bool ok, string msg)> LinkLotAsync(int childLotId, string parentCode, decimal? qty);
    Task<List<Lot>> ParentLotsAsync(int childLotId);
    Task<LotTrace?> TraceByCodeAsync(string code);
    Task<OriginDash> DashboardAsync();

    // EPCIS Timeline
    Task<List<TraceEvent>> EpcisTimelineAsync(int? lotId, string? bizStep, string? q);

    // FTA / HS / BOM
    Task<List<FtaAgreement>> FtasAsync();
    Task<(bool ok, string msg, int id)> UpsertFtaAsync(int? id, FtaAgreement f);
    Task<(bool ok, string msg)> DeleteFtaAsync(int id);
    Task<List<HsCodeMaster>> HsCodesAsync(string? q);
    Task<(bool ok, string msg, int id)> UpsertHsCodeAsync(int? id, HsCodeMaster h);
    Task<(bool ok, string msg)> DeleteHsCodeAsync(int id);
    Task<List<ProductBomItem>> BomItemsAsync(int productId);
    Task<(bool ok, string msg, int id)> AddBomItemAsync(ProductBomItem item);
    Task<(bool ok, string msg)> DeleteBomItemAsync(int id);

    // C/O Form E / Form D Certificate Workflow
    Task<List<CoCertificate>> CoCertificatesAsync(CoCertStatus? status, string? formType, string? q);
    Task<CoCertificate?> GetCoAsync(int id);
    Task<(bool ok, string msg, int id)> CreateCoAsync(CoCertificate c);
    Task<(bool ok, string msg)> UpdateCoAsync(int id, CoCertificate c);
    Task<(bool ok, string msg)> DeleteCoAsync(int id);
    Task<(bool ok, string msg, CoCertificate? cert)> VerifyCoHsCodeAsync(int id, string? hsCode, string? actor);
    Task<(bool ok, string msg, CoCertificate? cert)> CalculateCoRvcAsync(int id, decimal fobTotal, decimal vnmTotal, decimal vomTotal, string? criterion);
    Task<(bool ok, string msg, CoCertificate? cert)> ApproveCoAsync(int id, string? actor);
    Task<(bool ok, string msg, CoCertificate? cert)> IssueCoAsync(int id, string? actor);
    Task<(bool ok, string msg, CoCertificate? cert)> RejectCoAsync(int id, string? reason);

    // Orgs
    Task<List<Org>> OrgsAsync();
    Task<(bool ok, string msg, Org? org)> CreateOrgAsync(Org o);
    Task<(bool ok, string msg, Org? org)> UpdateOrgAsync(Guid id, Org o);
    Task<(bool ok, string msg)> DeleteOrgAsync(Guid id);
    Task<(bool ok, string msg, Org? org)> RotateOrgKeyAsync(Guid id);

    // BI Report
    Task<object> OriginComplianceBiAsync();
}

public class OriginService(AppDbContext db) : IOriginService
{
    public static int NormalizePageSize(int? size) => size is 15 or 25 or 50 ? size.Value : 15;

    public static PagedResult<T> Paginate<T>(IReadOnlyList<T> all, int page, int pageSize)
    {
        var ps = NormalizePageSize(pageSize);
        var total = all.Count;
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)ps));
        var p = Math.Clamp(page, 1, totalPages);
        var items = all.Skip((p - 1) * ps).Take(ps).ToList();
        return new PagedResult<T>(items, total, p, ps, totalPages);
    }

    public static bool IsValidGs1CheckDigit(string digits)
    {
        if (string.IsNullOrWhiteSpace(digits) || !digits.All(char.IsDigit) || digits.Length is not (13 or 14))
            return false;
        int sum = 0;
        for (int i = 0; i < digits.Length - 1; i++)
        {
            int d = digits[i] - '0';
            int weight = (digits.Length - 1 - i) % 2 == 1 ? 3 : 1;
            sum += d * weight;
        }
        int expected = (10 - (sum % 10)) % 10;
        return expected == (digits[^1] - '0');
    }

    public static string ComputeGs1WithCheckDigit(string prefix12)
    {
        var clean = new string((prefix12 ?? "").Where(char.IsDigit).ToArray()).PadRight(12, '0')[..12];
        int sum = 0;
        for (int i = 0; i < 12; i++)
            sum += (clean[i] - '0') * (i % 2 == 1 ? 3 : 1);
        int check = (10 - (sum % 10)) % 10;
        return clean + check;
    }

    private static string MapBizStep(string? cteCode, string? explicitStep)
    {
        if (!string.IsNullOrWhiteSpace(explicitStep)) return explicitStep.Trim();
        return (cteCode ?? "").ToUpperInvariant() switch
        {
            "HARVEST" or "FACTORY_OUT" or "PROCESS" => "Commissioning",
            "PACK" => "Packing",
            "SHIP" => "Shipping",
            "VNACCS" or "CO_FORM_E" or "CUSTOMS" => "Customs",
            "WAREHOUSE_IN" or "RECEIVING" => "Receiving",
            "QC_CHECK" => "Inspecting",
            _ => "Commissioning"
        };
    }

    public Task<List<Cte>> CtesAsync() => db.Ctes.Include(c => c.Kdes).OrderBy(c => c.Ordinal).ThenBy(c => c.Id).ToListAsync();
    public Task<Cte?> GetCteAsync(int id) => db.Ctes.Include(c => c.Kdes).FirstOrDefaultAsync(c => c.Id == id);

    public async Task<(bool ok, string msg, int id)> CreateCteAsync(Cte c)
    {
        if (string.IsNullOrWhiteSpace(c.Name)) return (false, "Cần tên sự kiện.", 0);
        if (string.IsNullOrWhiteSpace(c.Code)) c.Code = "CTE" + (await db.Ctes.CountAsync() + 1).ToString("D2");
        c.Code = c.Code.Trim().ToUpperInvariant();
        if (await db.Ctes.AnyAsync(x => x.Code == c.Code)) return (false, "Mã CTE đã tồn tại.", 0);
        if (string.IsNullOrWhiteSpace(c.BizStepUri)) c.BizStepUri = $"urn:epcglobal:cbv:bizstep:{MapBizStep(c.Code, null).ToLowerInvariant()}";
        db.Ctes.Add(c); await db.SaveChangesAsync();
        return (true, "Đã tạo loại sự kiện.", c.Id);
    }

    public async Task<(bool ok, string msg)> UpdateCteAsync(int id, Cte c)
    {
        var ex = await db.Ctes.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy CTE.");
        if (string.IsNullOrWhiteSpace(c.Name)) return (false, "Cần tên sự kiện.");
        ex.Name = c.Name.Trim();
        ex.Icon = string.IsNullOrWhiteSpace(c.Icon) ? ex.Icon : c.Icon.Trim();
        ex.Ordinal = c.Ordinal;
        if (!string.IsNullOrWhiteSpace(c.EpcisEventType)) ex.EpcisEventType = c.EpcisEventType.Trim();
        if (!string.IsNullOrWhiteSpace(c.BizStepUri)) ex.BizStepUri = c.BizStepUri.Trim();
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật CTE.");
    }

    public async Task<(bool ok, string msg)> DeleteCteAsync(int id)
    {
        var ex = await db.Ctes.Include(x => x.Kdes).FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy CTE.");
        if (await db.Events.AnyAsync(e => e.CteId == id)) return (false, "Không thể xóa CTE đã phát sinh sự kiện.");
        db.Kdes.RemoveRange(ex.Kdes);
        db.Ctes.Remove(ex);
        await db.SaveChangesAsync();
        return (true, "Đã xóa CTE.");
    }

    public async Task<(bool ok, string msg)> AddKdeAsync(KdeDef k)
    {
        if (string.IsNullOrWhiteSpace(k.Label)) return (false, "Cần nhãn trường.");
        if (string.IsNullOrWhiteSpace(k.Key)) k.Key = Slug(k.Label);
        if (!await db.Ctes.AnyAsync(c => c.Id == k.CteId)) return (false, "Không tìm thấy CTE.");
        if (await db.Kdes.AnyAsync(x => x.CteId == k.CteId && x.Key == k.Key)) return (false, "Trường đã tồn tại.");
        db.Kdes.Add(k); await db.SaveChangesAsync();
        return (true, "Đã thêm trường KDE.");
    }

    public async Task<(bool ok, string msg)> UpdateKdeAsync(int cteId, int kdeId, KdeDef k)
    {
        var ex = await db.Kdes.FirstOrDefaultAsync(x => x.Id == kdeId && x.CteId == cteId);
        if (ex == null) return (false, "Không tìm thấy trường KDE.");
        if (string.IsNullOrWhiteSpace(k.Label)) return (false, "Cần nhãn trường.");
        ex.Label = k.Label.Trim();
        ex.Unit = k.Unit;
        ex.DataType = string.IsNullOrWhiteSpace(k.DataType) ? ex.DataType : k.DataType;
        ex.MinValue = k.MinValue;
        ex.MaxValue = k.MaxValue;
        ex.Required = k.Required;
        ex.Ordinal = k.Ordinal;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật KDE.");
    }

    public async Task<(bool ok, string msg)> DeleteKdeAsync(int cteId, int kdeId)
    {
        var ex = await db.Kdes.FirstOrDefaultAsync(x => x.Id == kdeId && x.CteId == cteId);
        if (ex == null) return (false, "Không tìm thấy trường KDE.");
        db.Kdes.Remove(ex);
        await db.SaveChangesAsync();
        return (true, "Đã xóa trường KDE.");
    }

    public Task<List<Gln>> GlnsAsync() => db.Glns.OrderBy(g => g.Name).ToListAsync();
    public async Task<(bool ok, string msg)> CreateGlnAsync(Gln g)
    {
        if (string.IsNullOrWhiteSpace(g.Name)) return (false, "Cần tên địa điểm.");
        if (string.IsNullOrWhiteSpace(g.Code))
        {
            var seq = await db.Glns.CountAsync() + 1;
            g.Code = ComputeGs1WithCheckDigit("893000" + seq.ToString("D6"));
        }
        g.Code = g.Code.Trim();
        if (await db.Glns.AnyAsync(x => x.Code == g.Code)) return (false, "GLN đã tồn tại.");
        g.UpdatedAt = DateTime.UtcNow;
        db.Glns.Add(g); await db.SaveChangesAsync();
        return (true, "Đã thêm địa điểm GS1 (GLN).");
    }

    public async Task<(bool ok, string msg)> UpdateGlnAsync(int id, Gln g)
    {
        var ex = await db.Glns.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy địa điểm GLN.");
        if (string.IsNullOrWhiteSpace(g.Name)) return (false, "Cần tên địa điểm.");
        var newCode = string.IsNullOrWhiteSpace(g.Code) ? ex.Code : g.Code.Trim();
        if (newCode != ex.Code && await db.Glns.AnyAsync(x => x.Code == newCode && x.Id != id))
            return (false, "Mã GLN đã tồn tại.");
        ex.Code = newCode;
        ex.Name = g.Name.Trim();
        ex.Type = g.Type;
        ex.CountryCode = string.IsNullOrWhiteSpace(g.CountryCode) ? "VN" : g.CountryCode.Trim().ToUpperInvariant();
        ex.ProvinceCity = g.ProvinceCity;
        ex.Address = g.Address;
        ex.Latitude = g.Latitude;
        ex.Longitude = g.Longitude;
        ex.CertStandard = g.CertStandard;
        ex.IsActive = g.IsActive;
        ex.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật địa điểm GLN.");
    }

    public async Task<(bool ok, string msg)> DeleteGlnAsync(int id)
    {
        var ex = await db.Glns.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy địa điểm GLN.");
        if (await db.Lots.AnyAsync(l => l.OriginGlnId == id) || await db.Events.AnyAsync(e => e.GlnId == id))
            return (false, "Không thể xóa GLN đang gắn với lô hoặc sự kiện.");
        db.Glns.Remove(ex);
        await db.SaveChangesAsync();
        return (true, "Đã xóa địa điểm GLN.");
    }

    public Task<List<Product>> ProductsAsync() => db.Products.OrderBy(p => p.Name).ToListAsync();
    public async Task<Product> EnsureProductAsync(string name, string? unit)
    {
        var p = await db.Products.FirstOrDefaultAsync(x => x.Name == name);
        if (p != null) return p;
        p = new Product { Name = name, Unit = unit, Code = "SP" + (await db.Products.CountAsync() + 1).ToString("D4") };
        db.Products.Add(p); await db.SaveChangesAsync();
        return p;
    }

    public async Task<(bool ok, string msg, int id)> CreateProductAsync(Product p)
    {
        if (string.IsNullOrWhiteSpace(p.Name)) return (false, "Cần tên sản phẩm.", 0);
        p.Code = string.IsNullOrWhiteSpace(p.Code) ? "SP" + (await db.Products.CountAsync() + 1).ToString("D4") : p.Code.Trim().ToUpperInvariant();
        if (await db.Products.AnyAsync(x => x.Code == p.Code)) return (false, "Mã sản phẩm đã tồn tại.", 0);
        if (string.IsNullOrWhiteSpace(p.Gtin14))
            p.Gtin14 = "0" + ComputeGs1WithCheckDigit("893500" + (await db.Products.CountAsync() + 100).ToString("D6"));
        p.UpdatedAt = DateTime.UtcNow;
        db.Products.Add(p); await db.SaveChangesAsync();
        return (true, "Đã tạo sản phẩm.", p.Id);
    }

    public async Task<(bool ok, string msg)> UpdateProductAsync(int id, Product p)
    {
        var ex = await db.Products.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy sản phẩm.");
        if (string.IsNullOrWhiteSpace(p.Name)) return (false, "Cần tên sản phẩm.");
        var code = string.IsNullOrWhiteSpace(p.Code) ? ex.Code : p.Code.Trim().ToUpperInvariant();
        if (code != ex.Code && await db.Products.AnyAsync(x => x.Code == code && x.Id != id))
            return (false, "Mã sản phẩm đã tồn tại.");
        ex.Code = code;
        ex.Gtin14 = p.Gtin14;
        ex.Name = p.Name.Trim();
        ex.HsCode = p.HsCode;
        ex.Category = string.IsNullOrWhiteSpace(p.Category) ? ex.Category : p.Category.Trim();
        ex.Unit = p.Unit;
        ex.NetWeightKg = p.NetWeightKg > 0 ? p.NetWeightKg : ex.NetWeightKg;
        ex.StandardYieldPct = p.StandardYieldPct > 0 ? p.StandardYieldPct : ex.StandardYieldPct;
        ex.DefaultOriginRule = string.IsNullOrWhiteSpace(p.DefaultOriginRule) ? ex.DefaultOriginRule : p.DefaultOriginRule;
        ex.FobUnitPrice = p.FobUnitPrice;
        ex.IsActive = p.IsActive;
        ex.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật sản phẩm.");
    }

    public async Task<(bool ok, string msg)> DeleteProductAsync(int id)
    {
        var ex = await db.Products.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy sản phẩm.");
        if (await db.Lots.AnyAsync(l => l.ProductId == id))
            return (false, "Không thể xóa sản phẩm đã phát sinh lô hàng.");
        var boms = await db.BomItems.Where(b => b.ProductId == id).ToListAsync();
        db.BomItems.RemoveRange(boms);
        db.Products.Remove(ex);
        await db.SaveChangesAsync();
        return (true, "Đã xóa sản phẩm.");
    }

    public Task<List<Lot>> LotsAsync(string? q)
    {
        var query = db.Lots.Include(l => l.OriginGln).Include(l => l.Events).AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = db.Database.IsNpgsql()
                ? query.Where(l => EF.Functions.ILike(l.Code, pat) || EF.Functions.ILike(l.ProductName, pat))
                : query.Where(l => EF.Functions.Like(l.Code, pat) || EF.Functions.Like(l.ProductName, pat));
        }
        return query.OrderByDescending(l => l.Id).ToListAsync();
    }

    public Task<Lot?> GetLotAsync(int id) =>
        db.Lots.Include(l => l.OriginGln).Include(l => l.Product).Include(l => l.Events).FirstOrDefaultAsync(l => l.Id == id);

    public async Task<(bool ok, string msg, int id)> CreateLotAsync(string code, string productName, string? unit, decimal qty, int? originGlnId)
    {
        if (string.IsNullOrWhiteSpace(productName)) return (false, "Cần tên sản phẩm.", 0);
        if (qty < 0) return (false, "Số lượng không hợp lệ.", 0);
        code = string.IsNullOrWhiteSpace(code)
            ? $"LOT-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}"
            : code.Trim();
        if (await db.Lots.IgnoreQueryFilters().AnyAsync(l => l.Code == code)) return (false, "Mã lô đã tồn tại.", 0);
        var prod = await EnsureProductAsync(productName.Trim(), unit);
        var lot = new Lot
        {
            Code = code, ProductId = prod.Id, ProductName = prod.Name,
            HsCode = prod.HsCode, FobUnitValue = prod.FobUnitPrice,
            Unit = unit ?? prod.Unit, Quantity = qty, OriginGlnId = originGlnId
        };
        db.Lots.Add(lot); await db.SaveChangesAsync();
        return (true, "Đã tạo lô.", lot.Id);
    }

    public async Task<(bool ok, string msg)> UpdateLotAsync(int id, string? productName, string? unit, decimal qty, int? originGlnId, string? hsCode, decimal fobUnitValue, string? batchNumber)
    {
        var lot = await db.Lots.FirstOrDefaultAsync(l => l.Id == id);
        if (lot == null) return (false, "Không tìm thấy lô.");
        if (qty < 0) return (false, "Số lượng không hợp lệ.");
        if (!string.IsNullOrWhiteSpace(productName))
        {
            var prod = await EnsureProductAsync(productName.Trim(), unit);
            lot.ProductId = prod.Id;
            lot.ProductName = prod.Name;
        }
        if (unit != null) lot.Unit = unit;
        lot.Quantity = qty;
        lot.OriginGlnId = originGlnId;
        if (!string.IsNullOrWhiteSpace(hsCode)) lot.HsCode = hsCode.Trim();
        if (fobUnitValue >= 0) lot.FobUnitValue = fobUnitValue;
        if (batchNumber != null) lot.BatchNumber = batchNumber.Trim();
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật lô sản xuất.");
    }

    public async Task<(bool ok, string msg)> DeleteLotAsync(int id)
    {
        var lot = await db.Lots.Include(l => l.Events).FirstOrDefaultAsync(l => l.Id == id);
        if (lot == null) return (false, "Không tìm thấy lô.");
        if (await db.CoCertificates.AnyAsync(c => c.LotId == id))
            return (false, "Không thể xóa lô đã gắn hồ sơ C/O.");
        if (await db.LotLinks.AnyAsync(x => x.ParentLotId == id || x.ChildLotId == id))
            return (false, "Không thể xóa lô đang nằm trong phả hệ LotLink.");
        db.Events.RemoveRange(lot.Events);
        db.Lots.Remove(lot);
        await db.SaveChangesAsync();
        return (true, "Đã xóa lô.");
    }

    public async Task<(bool ok, string msg)> UpdateLotStatusAsync(int lotId, LotStatus status)
    {
        if (!Enum.IsDefined(status)) return (false, "Trạng thái không hợp lệ.");
        var lot = await db.Lots.FirstOrDefaultAsync(l => l.Id == lotId);
        if (lot == null) return (false, "Không tìm thấy lô.");
        if (lot.Status == LotStatus.Recalled && status != LotStatus.Recalled)
            return (false, "Lô đã thu hồi (Recalled) không thể mở lại.");
        lot.Status = status;
        if (status == LotStatus.Recalled)
        {
            var childIds = await db.LotLinks.Where(x => x.ParentLotId == lotId).Select(x => x.ChildLotId).ToListAsync();
            if (childIds.Count > 0)
            {
                var children = await db.Lots.Where(l => childIds.Contains(l.Id)).ToListAsync();
                foreach (var ch in children)
                {
                    ch.ParentRecallFlag = true;
                    ch.RecallReason = $"Lô nguyên liệu cha {lot.Code} đã bị thu hồi";
                    if (ch.Status is LotStatus.Open or LotStatus.Draft or LotStatus.Released)
                        ch.Status = LotStatus.Quarantined;
                }
            }
        }
        await db.SaveChangesAsync();
        return (true, $"Đã chuyển trạng thái sang {Ui.Lot(status).text}.");
    }

    public async Task<(bool ok, string msg)> AddEventAsync(int lotId, int cteId, int? glnId, DateTime when, string? op, string? note, Dictionary<string, string> kde, string? bizStep = null, string? disposition = null)
    {
        var lot = await db.Lots.FirstOrDefaultAsync(l => l.Id == lotId);
        if (lot == null) return (false, "Không tìm thấy lô.");
        var cte = await db.Ctes.Include(c => c.Kdes).FirstOrDefaultAsync(c => c.Id == cteId);
        if (cte == null) return (false, "Không tìm thấy loại sự kiện.");
        foreach (var d in cte.Kdes.Where(x => x.Required))
            if (!kde.TryGetValue(d.Key, out var v) || string.IsNullOrWhiteSpace(v))
                return (false, $"Thiếu trường bắt buộc: {d.Label}.");
        var gln = glnId.HasValue ? await db.Glns.FirstOrDefaultAsync(g => g.Id == glnId) : null;
        var prevEv = await db.Events.Where(x => x.LotId == lotId).OrderByDescending(x => x.Sequence).FirstOrDefaultAsync();
        var seq = (prevEv?.Sequence ?? 0) + 1;
        var clean = kde.Where(x => !string.IsNullOrWhiteSpace(x.Value)).ToDictionary(x => x.Key, x => x.Value);
        var kdeJson = JsonSerializer.Serialize(clean);
        var evTime = when == default ? DateTime.Now : when;
        var resolvedBizStep = MapBizStep(cte.Code, bizStep);
        var prevHash = prevEv?.EventHash ?? "GENESIS";
        var rawHashInput = $"{prevHash}|{lotId}|{cte.Id}|{gln?.Id}|{evTime:O}|{resolvedBizStep}|{kdeJson}";
        var evHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawHashInput))).ToLowerInvariant()[..24];

        db.Events.Add(new TraceEvent
        {
            LotId = lotId, CteId = cte.Id, CteName = cte.Name, CteIcon = cte.Icon,
            BizStep = resolvedBizStep,
            Disposition = string.IsNullOrWhiteSpace(disposition) ? (lot.Status == LotStatus.Recalled ? "recalled" : "active") : disposition.Trim(),
            GlnId = gln?.Id, GlnName = gln?.Name, EventTime = evTime,
            Operator = op, Note = note, KdeJson = kdeJson, Sequence = seq,
            PrevEventHash = prevHash, EventHash = evHash
        });
        await db.SaveChangesAsync();
        return (true, "Đã ghi sự kiện EPCIS.");
    }

    public async Task<(bool ok, string msg)> LinkLotAsync(int childLotId, string parentCode, decimal? qty)
    {
        parentCode = (parentCode ?? "").Trim();
        var parent = await db.Lots.FirstOrDefaultAsync(l => l.Code == parentCode);
        if (parent == null) return (false, "Không tìm thấy lô nguyên liệu.");
        if (parent.Id == childLotId) return (false, "Lô không thể là nguyên liệu của chính nó.");
        if (await db.LotLinks.AnyAsync(x => x.ChildLotId == childLotId && x.ParentLotId == parent.Id)) return (false, "Đã liên kết.");
        if (await db.LotLinks.AnyAsync(x => x.ChildLotId == parent.Id && x.ParentLotId == childLotId))
            return (false, "Phát hiện vòng lặp phả hệ (A → B → A).");

        if (qty.HasValue && qty.Value > 0 && parent.Quantity > 0)
        {
            var allocated = (await db.LotLinks.Where(x => x.ParentLotId == parent.Id && x.Quantity.HasValue).Select(x => x.Quantity!.Value).ToListAsync()).Sum();
            if (allocated + qty.Value > parent.Quantity)
                return (false, $"Vượt khối lượng tồn lô cha ({parent.Code}: còn {parent.Quantity - allocated:0.###} {parent.Unit}).");
        }

        var child = await db.Lots.FirstOrDefaultAsync(l => l.Id == childLotId);
        decimal? yieldPct = (child != null && qty.HasValue && qty.Value > 0)
            ? Math.Round(child.Quantity / qty.Value * 100m, 2)
            : null;
        db.LotLinks.Add(new LotLink { ChildLotId = childLotId, ParentLotId = parent.Id, Quantity = qty, YieldPct = yieldPct });
        await db.SaveChangesAsync();
        return (true, $"Đã liên kết nguyên liệu {parent.Code}.");
    }

    public async Task<List<Lot>> ParentLotsAsync(int childLotId)
    {
        var pids = await db.LotLinks.Where(x => x.ChildLotId == childLotId).Select(x => x.ParentLotId).ToListAsync();
        return await db.Lots.Where(l => pids.Contains(l.Id)).ToListAsync();
    }

    public Task<LotTrace?> TraceByCodeAsync(string code)
    {
        code = (code ?? "").Trim();
        return BuildTraceAsync(code, 0, new HashSet<int>());
    }

    private async Task<LotTrace?> BuildTraceAsync(string code, int depth, HashSet<int> seen)
    {
        var lot = await db.Lots.IgnoreQueryFilters().Include(l => l.OriginGln)
            .FirstOrDefaultAsync(l => l.Code == code);
        if (lot == null || !seen.Add(lot.Id) || depth > 5) return lot == null ? null : new LotTrace(lot!, new(), new(), depth);

        var events = await db.Events.IgnoreQueryFilters().Where(e => e.LotId == lot.Id)
            .OrderBy(e => e.Sequence).ThenBy(e => e.EventTime).ToListAsync();
        var cteKdes = await db.Kdes.IgnoreQueryFilters().Where(k => k.OrgId == lot.OrgId).ToListAsync();
        var evViews = events.Select(e => new EventView(e, ParseKde(e, cteKdes))).ToList();

        var parentIds = await db.LotLinks.IgnoreQueryFilters().Where(x => x.ChildLotId == lot.Id).Select(x => x.ParentLotId).ToListAsync();
        var parentCodes = await db.Lots.IgnoreQueryFilters().Where(l => parentIds.Contains(l.Id)).Select(l => l.Code).ToListAsync();
        var parents = new List<LotTrace>();
        foreach (var pc in parentCodes)
        {
            var pt = await BuildTraceAsync(pc, depth + 1, seen);
            if (pt != null) parents.Add(pt);
        }
        return new LotTrace(lot, evViews, parents, depth);
    }

    private static List<KdeValue> ParseKde(TraceEvent e, List<KdeDef> allKdes)
    {
        var result = new List<KdeValue>();
        Dictionary<string, string>? dict;
        try { dict = JsonSerializer.Deserialize<Dictionary<string, string>>(e.KdeJson); } catch { dict = null; }
        if (dict == null) return result;
        var defs = allKdes.Where(k => k.CteId == e.CteId).OrderBy(k => k.Ordinal).ToList();
        foreach (var kv in dict)
        {
            var def = defs.FirstOrDefault(d => d.Key == kv.Key);
            result.Add(new KdeValue(def?.Label ?? kv.Key, kv.Value, def?.Unit));
        }
        return result;
    }

    public async Task<OriginDash> DashboardAsync() => new(
        await db.Lots.CountAsync(), await db.Events.CountAsync(), await db.Ctes.CountAsync(), await db.Glns.CountAsync(),
        await db.Lots.Include(l => l.OriginGln).OrderByDescending(l => l.Id).Take(8).ToListAsync());

    public async Task<List<TraceEvent>> EpcisTimelineAsync(int? lotId, string? bizStep, string? q)
    {
        var query = db.Events.Include(e => e.Lot).AsQueryable();
        if (lotId.HasValue) query = query.Where(e => e.LotId == lotId.Value);
        if (!string.IsNullOrWhiteSpace(bizStep)) query = query.Where(e => e.BizStep == bizStep);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var k = q.Trim().ToLowerInvariant();
            var list = await query.OrderByDescending(e => e.EventTime).ThenByDescending(e => e.Id).ToListAsync();
            return list.Where(e =>
                (e.Lot?.Code?.Contains(k, StringComparison.OrdinalIgnoreCase) ?? false) ||
                e.CteName.Contains(k, StringComparison.OrdinalIgnoreCase) ||
                (e.GlnName?.Contains(k, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (e.Operator?.Contains(k, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (e.Note?.Contains(k, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        }
        return await query.OrderByDescending(e => e.EventTime).ThenByDescending(e => e.Id).ToListAsync();
    }

    // ── FTA / HS / BOM ──────────────────────────────────────────────────────
    public Task<List<FtaAgreement>> FtasAsync() => db.FtaAgreements.OrderBy(f => f.Code).ToListAsync();

    public async Task<(bool ok, string msg, int id)> UpsertFtaAsync(int? id, FtaAgreement f)
    {
        if (string.IsNullOrWhiteSpace(f.Code) || string.IsNullOrWhiteSpace(f.Name))
            return (false, "Cần mã hiệp định và tên FTA.", 0);
        f.Code = f.Code.Trim().ToUpperInvariant();
        if (id == null)
        {
            if (await db.FtaAgreements.AnyAsync(x => x.Code == f.Code)) return (false, "Mã FTA đã tồn tại.", 0);
            db.FtaAgreements.Add(f);
            await db.SaveChangesAsync();
            return (true, "Đã thêm hiệp định FTA.", f.Id);
        }
        var ex = await db.FtaAgreements.FirstOrDefaultAsync(x => x.Id == id.Value);
        if (ex == null) return (false, "Không tìm thấy FTA.", 0);
        ex.Code = f.Code; ex.Name = f.Name.Trim(); ex.CoFormName = f.CoFormName;
        ex.DefaultRvcThresholdPct = f.DefaultRvcThresholdPct > 0 ? f.DefaultRvcThresholdPct : 40m;
        ex.DeMinimisPct = f.DeMinimisPct; ex.CoValidityMonths = f.CoValidityMonths > 0 ? f.CoValidityMonths : 12;
        ex.MemberCountries = f.MemberCountries; ex.IsActive = f.IsActive;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật FTA.", ex.Id);
    }

    public async Task<(bool ok, string msg)> DeleteFtaAsync(int id)
    {
        var ex = await db.FtaAgreements.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy FTA.");
        db.FtaAgreements.Remove(ex);
        await db.SaveChangesAsync();
        return (true, "Đã xóa FTA.");
    }

    public async Task<List<HsCodeMaster>> HsCodesAsync(string? q)
    {
        var list = await db.HsCodes.OrderBy(h => h.HsCode).ToListAsync();
        if (string.IsNullOrWhiteSpace(q)) return list;
        var k = q.Trim();
        return list.Where(h => h.HsCode.Contains(k, StringComparison.OrdinalIgnoreCase) || h.DescriptionVi.Contains(k, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public async Task<(bool ok, string msg, int id)> UpsertHsCodeAsync(int? id, HsCodeMaster h)
    {
        if (string.IsNullOrWhiteSpace(h.HsCode) || string.IsNullOrWhiteSpace(h.DescriptionVi))
            return (false, "Cần mã HS Code và mô tả tiếng Việt.", 0);
        var clean = h.HsCode.Trim();
        var digits = new string(clean.Where(char.IsDigit).ToArray());
        if (digits.Length < 6) return (false, "Mã HS Code cần tối thiểu 6 chữ số.", 0);
        h.HsCode = clean;
        h.Chapter2 = digits[..2];
        h.Heading4 = digits[..4];

        if (id == null)
        {
            if (await db.HsCodes.AnyAsync(x => x.HsCode == clean)) return (false, "Mã HS Code đã tồn tại.", 0);
            db.HsCodes.Add(h);
            await db.SaveChangesAsync();
            return (true, "Đã thêm mã HS Code.", h.Id);
        }
        var ex = await db.HsCodes.FirstOrDefaultAsync(x => x.Id == id.Value);
        if (ex == null) return (false, "Không tìm thấy mã HS.", 0);
        ex.HsCode = clean; ex.DescriptionVi = h.DescriptionVi.Trim();
        ex.Chapter2 = h.Chapter2; ex.Heading4 = h.Heading4;
        ex.MfnTaxRatePct = h.MfnTaxRatePct; ex.FtaTaxRatePct = h.FtaTaxRatePct;
        ex.PsrRule = h.PsrRule; ex.RvcMinPct = h.RvcMinPct > 0 ? h.RvcMinPct : 40m; ex.IsActive = h.IsActive;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật HS Code.", ex.Id);
    }

    public async Task<(bool ok, string msg)> DeleteHsCodeAsync(int id)
    {
        var ex = await db.HsCodes.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy mã HS.");
        db.HsCodes.Remove(ex);
        await db.SaveChangesAsync();
        return (true, "Đã xóa mã HS.");
    }

    public Task<List<ProductBomItem>> BomItemsAsync(int productId) =>
        db.BomItems.Where(b => b.ProductId == productId).OrderBy(b => b.Id).ToListAsync();

    public async Task<(bool ok, string msg, int id)> AddBomItemAsync(ProductBomItem item)
    {
        if (string.IsNullOrWhiteSpace(item.ComponentName)) return (false, "Cần tên cấu phần BOM.", 0);
        if (!await db.Products.AnyAsync(p => p.Id == item.ProductId)) return (false, "Không tìm thấy sản phẩm.", 0);
        db.BomItems.Add(item);
        await db.SaveChangesAsync();
        return (true, "Đã thêm cấu phần BOM.", item.Id);
    }

    public async Task<(bool ok, string msg)> DeleteBomItemAsync(int id)
    {
        var ex = await db.BomItems.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy cấu phần BOM.");
        db.BomItems.Remove(ex);
        await db.SaveChangesAsync();
        return (true, "Đã xóa cấu phần BOM.");
    }

    // ── C/O Certificate Workflow: Draft -> HsCodeVerified -> RvcCalculated >=40% -> Approved -> Issued ──
    public async Task<List<CoCertificate>> CoCertificatesAsync(CoCertStatus? status, string? formType, string? q)
    {
        var query = db.CoCertificates.Include(c => c.Lot).AsQueryable();
        if (status.HasValue) query = query.Where(c => c.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(formType)) query = query.Where(c => c.FormType == formType);
        var list = await query.OrderByDescending(c => c.Id).ToListAsync();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var k = q.Trim();
            list = list.Where(c =>
                c.CoNumber.Contains(k, StringComparison.OrdinalIgnoreCase) ||
                c.LotCode.Contains(k, StringComparison.OrdinalIgnoreCase) ||
                c.ProductName.Contains(k, StringComparison.OrdinalIgnoreCase) ||
                c.HsCode.Contains(k, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return list;
    }

    public Task<CoCertificate?> GetCoAsync(int id) =>
        db.CoCertificates.Include(c => c.Lot).FirstOrDefaultAsync(c => c.Id == id);

    public async Task<(bool ok, string msg, int id)> CreateCoAsync(CoCertificate c)
    {
        if (c.LotId.HasValue)
        {
            var lot = await db.Lots.Include(l => l.Product).FirstOrDefaultAsync(l => l.Id == c.LotId.Value);
            if (lot == null) return (false, "Không tìm thấy lô sản xuất.", 0);
            c.LotCode = lot.Code;
            c.ProductId = lot.ProductId;
            if (string.IsNullOrWhiteSpace(c.ProductName)) c.ProductName = lot.ProductName;
            if (string.IsNullOrWhiteSpace(c.HsCode)) c.HsCode = lot.HsCode ?? lot.Product?.HsCode ?? "";
            if (c.FobTotalValue <= 0)
            {
                var unitPrice = lot.FobUnitValue > 0 ? lot.FobUnitValue : (lot.Product?.FobUnitPrice ?? 15m);
                c.FobTotalValue = Math.Round(lot.Quantity * unitPrice, 2);
            }
        }
        if (string.IsNullOrWhiteSpace(c.LotCode) && string.IsNullOrWhiteSpace(c.ProductName))
            return (false, "Cần chọn lô hoặc nhập tên sản phẩm.", 0);
        if (string.IsNullOrWhiteSpace(c.CoNumber))
            c.CoNumber = $"DRAFT-CO-{DateTime.UtcNow:yyMMdd}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";
        c.Status = CoCertStatus.Draft;
        c.RvcThresholdPct = c.RvcThresholdPct <= 0 ? 40m : c.RvcThresholdPct;
        db.CoCertificates.Add(c);
        await db.SaveChangesAsync();
        return (true, "Đã khởi tạo hồ sơ C/O ở trạng thái Draft.", c.Id);
    }

    public async Task<(bool ok, string msg)> UpdateCoAsync(int id, CoCertificate c)
    {
        var ex = await db.CoCertificates.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy hồ sơ C/O.");
        if (ex.Status == CoCertStatus.Issued) return (false, "Hồ sơ C/O đã phát hành không thể sửa trực tiếp.");
        ex.FormType = string.IsNullOrWhiteSpace(c.FormType) ? ex.FormType : c.FormType;
        ex.FtaCode = string.IsNullOrWhiteSpace(c.FtaCode) ? ex.FtaCode : c.FtaCode;
        ex.DestinationCountry = string.IsNullOrWhiteSpace(c.DestinationCountry) ? ex.DestinationCountry : c.DestinationCountry;
        ex.HsCode = c.HsCode ?? ex.HsCode;
        if (c.FobTotalValue > 0) ex.FobTotalValue = c.FobTotalValue;
        ex.VnmTotalValue = c.VnmTotalValue;
        ex.VomTotalValue = c.VomTotalValue;
        ex.Notes = c.Notes;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật hồ sơ C/O.");
    }

    public async Task<(bool ok, string msg)> DeleteCoAsync(int id)
    {
        var ex = await db.CoCertificates.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy hồ sơ C/O.");
        if (ex.Status == CoCertStatus.Issued) return (false, "Không thể xóa C/O đã cấp chính thức; hãy thu hồi.");
        db.CoCertificates.Remove(ex);
        await db.SaveChangesAsync();
        return (true, "Đã xóa hồ sơ C/O.");
    }

    public async Task<(bool ok, string msg, CoCertificate? cert)> VerifyCoHsCodeAsync(int id, string? hsCode, string? actor)
    {
        var ex = await db.CoCertificates.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy hồ sơ C/O.", null);
        if (ex.Status is CoCertStatus.Approved or CoCertStatus.Issued or CoCertStatus.Revoked)
            return (false, $"Trạng thái hiện tại ({Ui.CoStatus(ex.Status).text}) không cho phép kiểm lại HS Code.", ex);

        var codeToCheck = string.IsNullOrWhiteSpace(hsCode) ? ex.HsCode : hsCode.Trim();
        var digits = new string((codeToCheck ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length < 6) return (false, "Mã HS Code phải có tối thiểu 6 chữ số theo chuẩn Hải quan.", ex);

        var hsPrefix6 = digits.Substring(0, 6);
        var master = await db.HsCodes.FirstOrDefaultAsync(h => h.HsCode == codeToCheck || h.HsCode.StartsWith(hsPrefix6) || h.HsCode.StartsWith(hsPrefix6.Substring(0, 4)));
        if (master != null)
        {
            ex.MfnDutyRatePct = master.MfnTaxRatePct;
            ex.FtaDutyRatePct = master.FtaTaxRatePct;
            ex.RvcThresholdPct = master.RvcMinPct > 0 ? master.RvcMinPct : 40m;
        }
        var fta = await db.FtaAgreements.FirstOrDefaultAsync(f => f.Code == ex.FtaCode || f.CoFormName == ex.FormType);
        if (fta != null && fta.DefaultRvcThresholdPct > 0)
            ex.RvcThresholdPct = Math.Max(ex.RvcThresholdPct, fta.DefaultRvcThresholdPct);

        ex.HsCode = codeToCheck!;
        ex.Status = CoCertStatus.HsCodeVerified;
        ex.VerifiedBy = string.IsNullOrWhiteSpace(actor) ? "Chuyên viên XNK" : actor.Trim();
        ex.VerifiedAt = DateTime.UtcNow;
        ex.RejectionReason = null;
        await db.SaveChangesAsync();
        return (true, $"Đã xác minh HS Code {ex.HsCode} (MFN {ex.MfnDutyRatePct:0.#}% -> FTA {ex.FtaDutyRatePct:0.#}%).", ex);
    }

    public async Task<(bool ok, string msg, CoCertificate? cert)> CalculateCoRvcAsync(int id, decimal fobTotal, decimal vnmTotal, decimal vomTotal, string? criterion)
    {
        var ex = await db.CoCertificates.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy hồ sơ C/O.", null);
        if (ex.Status == CoCertStatus.Draft)
            return (false, "Vui lòng xác minh HS Code trước khi tính RVC.", ex);
        if (ex.Status is CoCertStatus.Issued or CoCertStatus.Revoked)
            return (false, "Hồ sơ C/O đã cấp/thu hồi không thể tính lại.", ex);

        if (fobTotal <= 0) fobTotal = ex.FobTotalValue;
        if (fobTotal <= 0) return (false, "Giá trị FOB phải lớn hơn 0 để tính RVC.", ex);

        // If BOM exists and caller didn't override VNM/VOM explicitly (both 0), pull from Product BOM
        if (vnmTotal == 0 && vomTotal == 0 && ex.ProductId.HasValue)
        {
            var bom = await db.BomItems.Where(b => b.ProductId == ex.ProductId.Value).ToListAsync();
            if (bom.Count > 0)
            {
                var lot = ex.LotId.HasValue ? await db.Lots.FirstOrDefaultAsync(l => l.Id == ex.LotId.Value) : null;
                var qty = lot?.Quantity > 0 ? lot.Quantity : 1m;
                vnmTotal = Math.Round(bom.Where(b => !b.IsOriginating).Sum(b => b.QtyPerUnit * b.UnitCost) * qty, 2);
                vomTotal = Math.Round(bom.Where(b => b.IsOriginating).Sum(b => b.QtyPerUnit * b.UnitCost) * qty, 2);
            }
        }

        if (vnmTotal < 0 || vomTotal < 0) return (false, "Giá trị VNM/VOM không hợp lệ.", ex);

        // Build-Down formula: RVC = ((FOB - VNM) / FOB) * 100
        var rvcPct = Math.Round(((fobTotal - vnmTotal) / fobTotal) * 100m, 2);
        var threshold = ex.RvcThresholdPct > 0 ? ex.RvcThresholdPct : 40m;

        ex.FobTotalValue = fobTotal;
        ex.VnmTotalValue = vnmTotal;
        ex.VomTotalValue = vomTotal;
        ex.CalculatedRvcPct = rvcPct;
        ex.CriterionUsed = string.IsNullOrWhiteSpace(criterion) ? (vnmTotal == 0 ? "WO" : "RVC") : criterion.Trim().ToUpperInvariant();
        ex.DutySavedAmount = Math.Round(fobTotal * Math.Max(0, (ex.MfnDutyRatePct - ex.FtaDutyRatePct) / 100m), 2);

        if (rvcPct < threshold)
        {
            ex.Status = CoCertStatus.HsCodeVerified;
            await db.SaveChangesAsync();
            return (false, $"RVC = {rvcPct:0.00}% < ngưỡng quy định {threshold:0.#}% — KHÔNG ĐỦ ĐIỀU KIỆN cấp {ex.FormType}.", ex);
        }

        ex.Status = CoCertStatus.RvcCalculated;
        await db.SaveChangesAsync();
        return (true, $"Tính RVC thành công: {rvcPct:0.00}% (>= {threshold:0.#}%), tiết kiệm thuế ước tính ${ex.DutySavedAmount:N2}.", ex);
    }

    public async Task<(bool ok, string msg, CoCertificate? cert)> ApproveCoAsync(int id, string? actor)
    {
        var ex = await db.CoCertificates.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy hồ sơ C/O.", null);
        if (ex.Status != CoCertStatus.RvcCalculated)
            return (false, "Hồ sơ phải đạt bước RvcCalculated (>=40%) trước khi phê duyệt.", ex);
        var threshold = ex.RvcThresholdPct > 0 ? ex.RvcThresholdPct : 40m;
        if (ex.CalculatedRvcPct < threshold)
            return (false, $"Không thể phê duyệt: RVC {ex.CalculatedRvcPct:0.00}% < {threshold:0.#}%.", ex);

        ex.Status = CoCertStatus.Approved;
        ex.ApprovedBy = string.IsNullOrWhiteSpace(actor) ? "Trưởng phòng XNK / Compliance" : actor.Trim();
        ex.ApprovedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return (true, $"Đã phê duyệt hồ sơ C/O ({ex.FormType}).", ex);
    }

    public async Task<(bool ok, string msg, CoCertificate? cert)> IssueCoAsync(int id, string? actor)
    {
        var ex = await db.CoCertificates.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy hồ sơ C/O.", null);
        if (ex.Status != CoCertStatus.Approved)
            return (false, "Hồ sơ phải ở trạng thái Approved trước khi cấp số C/O chính thức.", ex);

        var prefix = ex.FormType.Contains("D", StringComparison.OrdinalIgnoreCase) ? "FD"
            : ex.FormType.Contains("RCEP", StringComparison.OrdinalIgnoreCase) ? "RC"
            : ex.FormType.Contains("EUR", StringComparison.OrdinalIgnoreCase) ? "EU" : "FE";
        if (ex.CoNumber.StartsWith("DRAFT-", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(ex.CoNumber))
            ex.CoNumber = $"VN-{prefix}-{DateTime.UtcNow:yyyy}-{ex.Id:D4}";

        ex.Status = CoCertStatus.Issued;
        ex.IssuedAt = DateTime.UtcNow;
        if (ex.DutySavedAmount <= 0 && ex.FobTotalValue > 0)
            ex.DutySavedAmount = Math.Round(ex.FobTotalValue * Math.Max(0, (ex.MfnDutyRatePct - ex.FtaDutyRatePct) / 100m), 2);
        await db.SaveChangesAsync();
        return (true, $"Đã cấp C/O chính thức số {ex.CoNumber}.", ex);
    }

    public async Task<(bool ok, string msg, CoCertificate? cert)> RejectCoAsync(int id, string? reason)
    {
        var ex = await db.CoCertificates.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy hồ sơ C/O.", null);
        if (ex.Status == CoCertStatus.Issued)
        {
            ex.Status = CoCertStatus.Revoked;
            ex.RejectionReason = string.IsNullOrWhiteSpace(reason) ? "Thu hồi C/O" : reason.Trim();
            await db.SaveChangesAsync();
            return (true, $"Đã thu hồi C/O {ex.CoNumber}.", ex);
        }
        ex.Status = CoCertStatus.Rejected;
        ex.RejectionReason = string.IsNullOrWhiteSpace(reason) ? "Chưa đạt tiêu chí xuất xứ" : reason.Trim();
        await db.SaveChangesAsync();
        return (true, "Đã từ chối hồ sơ C/O.", ex);
    }

    // ── Orgs ────────────────────────────────────────────────────────────────
    public Task<List<Org>> OrgsAsync() => db.Orgs.OrderBy(o => o.CreatedAt).ToListAsync();

    public async Task<(bool ok, string msg, Org? org)> CreateOrgAsync(Org o)
    {
        if (string.IsNullOrWhiteSpace(o.Name)) return (false, "Cần tên tổ chức.", null);
        var org = new Org
        {
            Code = string.IsNullOrWhiteSpace(o.Code) ? "ORG-" + Guid.NewGuid().ToString("N")[..4].ToUpperInvariant() : o.Code.Trim().ToUpperInvariant(),
            Name = o.Name.Trim(),
            TaxCode = o.TaxCode?.Trim(),
            ExporterRegNo = o.ExporterRegNo?.Trim(),
            DefaultCurrency = string.IsNullOrWhiteSpace(o.DefaultCurrency) ? "USD" : o.DefaultCurrency.Trim().ToUpperInvariant(),
            ApiKey = "origin_" + Guid.NewGuid().ToString("N"),
            IsActive = true
        };
        db.Orgs.Add(org);
        await db.SaveChangesAsync();
        return (true, $"Đã tạo tổ chức {org.Name}.", org);
    }

    public async Task<(bool ok, string msg, Org? org)> UpdateOrgAsync(Guid id, Org o)
    {
        var ex = await db.Orgs.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy tổ chức.", null);
        if (string.IsNullOrWhiteSpace(o.Name)) return (false, "Cần tên tổ chức.", null);
        ex.Code = string.IsNullOrWhiteSpace(o.Code) ? ex.Code : o.Code.Trim().ToUpperInvariant();
        ex.Name = o.Name.Trim();
        ex.TaxCode = o.TaxCode?.Trim();
        ex.ExporterRegNo = o.ExporterRegNo?.Trim();
        ex.DefaultCurrency = string.IsNullOrWhiteSpace(o.DefaultCurrency) ? ex.DefaultCurrency : o.DefaultCurrency.Trim().ToUpperInvariant();
        ex.IsActive = o.IsActive;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật tổ chức.", ex);
    }

    public async Task<(bool ok, string msg)> DeleteOrgAsync(Guid id)
    {
        if (id == TenantContext.DefaultOrgId) return (false, "Không thể xóa tổ chức mặc định hệ thống.");
        var ex = await db.Orgs.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy tổ chức.");
        db.Orgs.Remove(ex);
        await db.SaveChangesAsync();
        return (true, "Đã xóa tổ chức.");
    }

    public async Task<(bool ok, string msg, Org? org)> RotateOrgKeyAsync(Guid id)
    {
        var ex = await db.Orgs.FirstOrDefaultAsync(x => x.Id == id);
        if (ex == null) return (false, "Không tìm thấy tổ chức.", null);
        ex.ApiKey = "origin_" + Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync();
        return (true, "Đã xoay vòng API Key mới.", ex);
    }

    // ── Origin Compliance BI Report ─────────────────────────────────────────
    public async Task<object> OriginComplianceBiAsync()
    {
        var lots = await db.Lots.Include(l => l.Events).ToListAsync();
        var cos = await db.CoCertificates.ToListAsync();
        var events = await db.Events.ToListAsync();
        var ftas = await db.FtaAgreements.ToListAsync();

        var totalFob = cos.Sum(c => c.FobTotalValue);
        var issuedCos = cos.Where(c => c.Status == CoCertStatus.Issued).ToList();
        var totalDutySaved = issuedCos.Sum(c => c.DutySavedAmount);
        var potentialDutySaved = cos.Where(c => c.Status != CoCertStatus.Rejected && c.Status != CoCertStatus.Revoked).Sum(c => c.DutySavedAmount);
        var avgRvc = cos.Where(c => c.CalculatedRvcPct > 0).Select(c => c.CalculatedRvcPct).DefaultIfEmpty(0m).Average();
        var atRiskCount = cos.Count(c => c.CalculatedRvcPct > 0 && c.CalculatedRvcPct < c.RvcThresholdPct + 3m);

        var epcisStages = new[] { "Commissioning", "Packing", "Shipping", "Customs", "Receiving" };
        var epcisStageCounts = epcisStages.Select(st => new
        {
            stage = st,
            count = events.Count(e => string.Equals(e.BizStep, st, StringComparison.OrdinalIgnoreCase)),
            lotsCovered = events.Where(e => string.Equals(e.BizStep, st, StringComparison.OrdinalIgnoreCase)).Select(e => e.LotId).Distinct().Count()
        }).ToList();

        var coFunnel = Enum.GetValues<CoCertStatus>().Select(st => new
        {
            status = (int)st,
            label = Ui.CoStatus(st).text,
            css = Ui.CoStatus(st).css,
            count = cos.Count(c => c.Status == st),
            fobValue = cos.Where(c => c.Status == st).Sum(c => c.FobTotalValue),
            dutySaved = cos.Where(c => c.Status == st).Sum(c => c.DutySavedAmount)
        }).ToList();

        var byForm = cos.GroupBy(c => c.FormType).Select(g => new
        {
            formType = g.Key,
            total = g.Count(),
            issued = g.Count(x => x.Status == CoCertStatus.Issued),
            avgRvcPct = Math.Round(g.Where(x => x.CalculatedRvcPct > 0).Select(x => x.CalculatedRvcPct).DefaultIfEmpty(0m).Average(), 2),
            fobValue = g.Sum(x => x.FobTotalValue),
            dutySaved = g.Where(x => x.Status == CoCertStatus.Issued).Sum(x => x.DutySavedAmount)
        }).ToList();

        var rvcSensitivity = cos.OrderBy(c => c.CalculatedRvcPct).Select(c => new
        {
            c.Id, c.CoNumber, c.FormType, c.LotCode, c.ProductName, c.HsCode,
            c.FobTotalValue, c.VnmTotalValue, c.CalculatedRvcPct, c.RvcThresholdPct,
            marginBuffer = Math.Round(c.CalculatedRvcPct - c.RvcThresholdPct, 2),
            riskLevel = c.CalculatedRvcPct <= 0 ? "Chưa tính" : c.CalculatedRvcPct < c.RvcThresholdPct ? "Không đạt" : c.CalculatedRvcPct < c.RvcThresholdPct + 3m ? "Rủi ro cao (<+3%)" : "An toàn",
            statusText = Ui.CoStatus(c.Status).text,
            statusCss = Ui.CoStatus(c.Status).css,
            c.DutySavedAmount
        }).ToList();

        var traceableLots = lots.Count(l => l.Events.Count >= 2);
        var e2eCompletenessPct = lots.Count > 0 ? Math.Round(traceableLots * 100.0 / lots.Count, 1) : 0;

        return new
        {
            summary = new
            {
                totalCo = cos.Count,
                issuedCo = issuedCos.Count,
                totalFobValue = totalFob,
                totalDutySaved,
                potentialDutySaved,
                avgRvcPct = Math.Round(avgRvc, 2),
                atRiskCount,
                e2eCompletenessPct,
                totalLots = lots.Count,
                recalledLots = lots.Count(l => l.Status == LotStatus.Recalled || l.ParentRecallFlag),
                activeFtas = ftas.Count(f => f.IsActive)
            },
            coFunnel,
            byForm,
            epcisStageCounts,
            rvcSensitivity
        };
    }

    private static string Slug(string s) => new string(s.ToLower().Replace(" ", "_").Where(c => char.IsLetterOrDigit(c) || c == '_').ToArray());
}
