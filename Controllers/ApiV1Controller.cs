using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniOrigin.Data;
using MiniOrigin.Models;
using MiniOrigin.Services;
using QRCoder;

namespace MiniOrigin.Controllers;

[Authorize]
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class ApiV1Controller(IOriginService svc, ICache cache, ITenantContext tenant) : ControllerBase
{
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard()
    {
        var key = $"origin:dash:{tenant.OrgId}";
        var hit = await cache.GetAsync<DashDto>(key);
        if (hit != null) { Response.Headers["X-Cache"] = "HIT"; return Ok(hit); }
        var d = await svc.DashboardAsync();
        var dto = new DashDto(d.Lots, d.Events, d.Ctes, d.Glns,
            d.Recent.Select(l => new
            {
                l.Id, l.Code, l.ProductName,
                origin = l.OriginGln?.Name, l.Quantity, l.Unit,
                statusCode = (int)l.Status, status = Ui.Lot(l.Status).text, statusCss = Ui.Lot(l.Status).css
            }).Cast<object>().ToList());
        await cache.SetAsync(key, dto, TimeSpan.FromSeconds(30));
        Response.Headers["X-Cache"] = "MISS";
        return Ok(dto);
    }

    // ── Products & BOM ──────────────────────────────────────────────────────
    [HttpGet("products")]
    public async Task<IActionResult> Products([FromQuery] string? q = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = (await svc.ProductsAsync())
            .Where(p => string.IsNullOrWhiteSpace(q) || p.Code.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || (p.HsCode?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false))
            .Select(p => new
            {
                p.Id, p.Code, p.Gtin14, p.Name, p.HsCode, p.Category, p.Unit,
                p.NetWeightKg, p.StandardYieldPct, p.DefaultOriginRule, p.FobUnitPrice, p.ImageUrl, p.MediaUrls, p.IsActive, p.UpdatedAt
            }).ToList();
        return page.HasValue ? Ok(OriginService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(all);
    }

    [HttpPost("products")]
    public async Task<IActionResult> CreateProduct([FromBody] ProductReq r)
    {
        var (ok, msg, id) = await svc.CreateProductAsync(new Product
        {
            Code = r.Code ?? "", Gtin14 = r.Gtin14, Name = r.Name ?? "", HsCode = r.HsCode,
            Category = r.Category ?? "Tổng hợp", Unit = r.Unit,
            NetWeightKg = r.NetWeightKg > 0 ? r.NetWeightKg : 1m,
            StandardYieldPct = r.StandardYieldPct > 0 ? r.StandardYieldPct : 95m,
            DefaultOriginRule = r.DefaultOriginRule ?? "RVC(40%)",
            FobUnitPrice = r.FobUnitPrice, ImageUrl = r.ImageUrl, MediaUrls = r.MediaUrls, IsActive = r.IsActive
        });
        return ok ? Ok(new { ok, msg, id }) : BadRequest(new { error = msg });
    }

    [HttpPut("products/{id:int}")]
    public async Task<IActionResult> UpdateProduct(int id, [FromBody] ProductReq r)
    {
        var (ok, msg) = await svc.UpdateProductAsync(id, new Product
        {
            Code = r.Code ?? "", Gtin14 = r.Gtin14, Name = r.Name ?? "", HsCode = r.HsCode,
            Category = r.Category ?? "Tổng hợp", Unit = r.Unit,
            NetWeightKg = r.NetWeightKg, StandardYieldPct = r.StandardYieldPct,
            DefaultOriginRule = r.DefaultOriginRule ?? "RVC(40%)",
            FobUnitPrice = r.FobUnitPrice, ImageUrl = r.ImageUrl, MediaUrls = r.MediaUrls, IsActive = r.IsActive
        });
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("products/{id:int}")]
    public async Task<IActionResult> DeleteProduct(int id)
    {
        var (ok, msg) = await svc.DeleteProductAsync(id);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpGet("products/{id:int}/bom")]
    public async Task<IActionResult> ProductBom(int id)
        => Ok(await svc.BomItemsAsync(id));

    [HttpPost("products/{id:int}/bom")]
    public async Task<IActionResult> AddBomItem(int id, [FromBody] BomItemReq r)
    {
        var (ok, msg, bid) = await svc.AddBomItemAsync(new ProductBomItem
        {
            ProductId = id, ComponentName = r.ComponentName ?? "", ComponentHsCode = r.ComponentHsCode ?? "",
            OriginCountryCode = r.OriginCountryCode ?? "VN", IsOriginating = r.IsOriginating,
            QtyPerUnit = r.QtyPerUnit > 0 ? r.QtyPerUnit : 1m, UnitCost = r.UnitCost
        });
        return ok ? Ok(new { ok, msg, id = bid }) : BadRequest(new { error = msg });
    }

    [HttpDelete("products/bom/{bomId:int}")]
    public async Task<IActionResult> DeleteBomItem(int bomId)
    {
        var (ok, msg) = await svc.DeleteBomItemAsync(bomId);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    // ── CTE & KDE ───────────────────────────────────────────────────────────
    [HttpGet("ctes")]
    public async Task<IActionResult> Ctes([FromQuery] string? q = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = (await svc.CtesAsync())
            .Where(c => string.IsNullOrWhiteSpace(q) || c.Code.Contains(q, StringComparison.OrdinalIgnoreCase) || c.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Select(c => new
            {
                c.Id, c.Code, c.Name, c.Icon, c.Ordinal, c.EpcisEventType, c.BizStepUri, c.IsSystemDefault,
                kdes = c.Kdes.OrderBy(k => k.Ordinal).Select(k => new { k.Id, k.Key, k.Label, k.DataType, k.Unit, k.MinValue, k.MaxValue, k.Required, k.Ordinal })
            }).ToList();
        return page.HasValue ? Ok(OriginService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(all);
    }

    [HttpPost("ctes")]
    public async Task<IActionResult> CreateCte([FromBody] CteReq r)
    {
        var (ok, msg, id) = await svc.CreateCteAsync(new Cte
        {
            Code = r.Code ?? "", Name = r.Name, Icon = r.Icon ?? "bi-record-circle", Ordinal = r.Ordinal,
            EpcisEventType = r.EpcisEventType ?? "ObjectEvent", BizStepUri = r.BizStepUri ?? ""
        });
        if (ok) await cache.RemoveByPrefixAsync($"origin:dash:{tenant.OrgId}");
        return ok ? Ok(new { id, msg }) : BadRequest(new { error = msg });
    }

    [HttpPut("ctes/{id:int}")]
    public async Task<IActionResult> UpdateCte(int id, [FromBody] CteReq r)
    {
        var (ok, msg) = await svc.UpdateCteAsync(id, new Cte
        {
            Name = r.Name, Icon = r.Icon ?? "bi-record-circle", Ordinal = r.Ordinal,
            EpcisEventType = r.EpcisEventType ?? "ObjectEvent", BizStepUri = r.BizStepUri ?? ""
        });
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("ctes/{id:int}")]
    public async Task<IActionResult> DeleteCte(int id)
    {
        var (ok, msg) = await svc.DeleteCteAsync(id);
        if (ok) await cache.RemoveByPrefixAsync($"origin:dash:{tenant.OrgId}");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("ctes/{id:int}/kdes")]
    public async Task<IActionResult> AddKde(int id, [FromBody] KdeReq r)
    {
        var (ok, msg) = await svc.AddKdeAsync(new KdeDef
        {
            CteId = id, Key = r.Key, Label = r.Label, DataType = r.DataType ?? "text",
            Unit = r.Unit, MinValue = r.MinValue, MaxValue = r.MaxValue, Required = r.Required, Ordinal = r.Ordinal
        });
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPut("ctes/{id:int}/kdes/{kdeId:int}")]
    public async Task<IActionResult> UpdateKde(int id, int kdeId, [FromBody] KdeReq r)
    {
        var (ok, msg) = await svc.UpdateKdeAsync(id, kdeId, new KdeDef
        {
            Label = r.Label, DataType = r.DataType ?? "text", Unit = r.Unit,
            MinValue = r.MinValue, MaxValue = r.MaxValue, Required = r.Required, Ordinal = r.Ordinal
        });
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("ctes/{id:int}/kdes/{kdeId:int}")]
    public async Task<IActionResult> DeleteKde(int id, int kdeId)
    {
        var (ok, msg) = await svc.DeleteKdeAsync(id, kdeId);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    // ── GLNs ────────────────────────────────────────────────────────────────
    [HttpGet("glns")]
    public async Task<IActionResult> Glns([FromQuery] string? q = null, [FromQuery] int? type = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = (await svc.GlnsAsync())
            .Where(g => (!type.HasValue || (int)g.Type == type.Value) &&
                        (string.IsNullOrWhiteSpace(q) || g.Code.Contains(q, StringComparison.OrdinalIgnoreCase) || g.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || (g.Address?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)))
            .Select(g => new
            {
                g.Id, g.Code, g.Name, type = Ui.GlnType(g.Type), typeCode = (int)g.Type,
                g.CountryCode, g.ProvinceCity, g.Address, g.Latitude, g.Longitude, g.CertStandard, g.IsActive,
                validGs1 = OriginService.IsValidGs1CheckDigit(g.Code)
            }).ToList();
        return page.HasValue ? Ok(OriginService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(all);
    }

    [HttpPost("glns")]
    public async Task<IActionResult> CreateGln([FromBody] GlnReq r)
    {
        var (ok, msg) = await svc.CreateGlnAsync(new Gln
        {
            Code = r.Code ?? "", Name = r.Name, Type = (GlnType)r.Type, CountryCode = r.CountryCode ?? "VN",
            ProvinceCity = r.ProvinceCity, Address = r.Address, Latitude = r.Latitude, Longitude = r.Longitude,
            CertStandard = r.CertStandard, IsActive = r.IsActive
        });
        if (ok) await cache.RemoveByPrefixAsync($"origin:dash:{tenant.OrgId}");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPut("glns/{id:int}")]
    public async Task<IActionResult> UpdateGln(int id, [FromBody] GlnReq r)
    {
        var (ok, msg) = await svc.UpdateGlnAsync(id, new Gln
        {
            Code = r.Code ?? "", Name = r.Name, Type = (GlnType)r.Type, CountryCode = r.CountryCode ?? "VN",
            ProvinceCity = r.ProvinceCity, Address = r.Address, Latitude = r.Latitude, Longitude = r.Longitude,
            CertStandard = r.CertStandard, IsActive = r.IsActive
        });
        if (ok) await cache.RemoveByPrefixAsync($"origin:dash:{tenant.OrgId}");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("glns/{id:int}")]
    public async Task<IActionResult> DeleteGln(int id)
    {
        var (ok, msg) = await svc.DeleteGlnAsync(id);
        if (ok) await cache.RemoveByPrefixAsync($"origin:dash:{tenant.OrgId}");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    // ── Lots & EPCIS Events ─────────────────────────────────────────────────
    [HttpGet("lots")]
    public async Task<IActionResult> Lots([FromQuery] string? q = null, [FromQuery] int? status = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = (await svc.LotsAsync(q))
            .Where(l => !status.HasValue || (int)l.Status == status.Value)
            .Select(l => new
            {
                l.Id, l.Code, l.BatchNumber, l.ProductId, l.ProductName, l.HsCode,
                origin = l.OriginGln?.Name, l.OriginGlnId, l.Quantity, l.Unit, l.FobUnitValue, l.Currency,
                status = (int)l.Status, statusText = Ui.Lot(l.Status).text, statusCss = Ui.Lot(l.Status).css,
                l.ParentRecallFlag, l.CreatedAt, events = l.Events.Count
            }).ToList();
        return page.HasValue ? Ok(OriginService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(all);
    }

    [HttpGet("lots/{id:int}")]
    public async Task<IActionResult> Lot(int id)
    {
        var l = await svc.GetLotAsync(id);
        if (l == null) return NotFound(new { error = "Không tìm thấy lô." });
        var parents = await svc.ParentLotsAsync(id);
        return Ok(new
        {
            l.Id, l.Code, l.BatchNumber, l.ProductId, l.ProductName, l.HsCode,
            origin = l.OriginGln?.Name, l.OriginGlnId, l.Quantity, l.Unit, l.FobUnitValue, l.Currency,
            status = (int)l.Status, statusText = Ui.Lot(l.Status).text, statusCss = Ui.Lot(l.Status).css,
            l.ParentRecallFlag, l.RecallReason, l.CreatedAt,
            events = l.Events.OrderBy(e => e.Sequence).ThenBy(e => e.EventTime).Select(e => new
            {
                e.Id, e.CteName, e.CteIcon, e.BizStep, e.Disposition, gln = e.GlnName,
                e.EventTime, e.Operator, e.Note, kde = e.KdeJson, e.EventHash, e.Sequence
            }),
            parents = parents.Select(p => new { p.Id, p.Code, p.ProductName })
        });
    }

    [HttpPost("lots")]
    public async Task<IActionResult> CreateLot([FromBody] LotReq r)
    {
        var (ok, msg, id) = await svc.CreateLotAsync(r.Code ?? "", r.ProductName, r.Unit, r.Quantity, r.OriginGlnId);
        if (ok && (!string.IsNullOrWhiteSpace(r.HsCode) || r.FobUnitValue > 0 || !string.IsNullOrWhiteSpace(r.BatchNumber)))
            await svc.UpdateLotAsync(id, null, null, r.Quantity, r.OriginGlnId, r.HsCode, r.FobUnitValue, r.BatchNumber);
        if (ok) await cache.RemoveByPrefixAsync($"origin:dash:{tenant.OrgId}");
        return ok ? Ok(new { id, msg }) : BadRequest(new { error = msg });
    }

    [HttpPut("lots/{id:int}")]
    public async Task<IActionResult> UpdateLot(int id, [FromBody] LotReq r)
    {
        var (ok, msg) = await svc.UpdateLotAsync(id, r.ProductName, r.Unit, r.Quantity, r.OriginGlnId, r.HsCode, r.FobUnitValue, r.BatchNumber);
        if (ok) await cache.RemoveByPrefixAsync($"origin:dash:{tenant.OrgId}");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("lots/{id:int}")]
    public async Task<IActionResult> DeleteLot(int id)
    {
        var (ok, msg) = await svc.DeleteLotAsync(id);
        if (ok) await cache.RemoveByPrefixAsync($"origin:dash:{tenant.OrgId}");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("lots/{id:int}/status")]
    public async Task<IActionResult> SetLotStatus(int id, [FromBody] LotStatusReq r)
    {
        var (ok, msg) = await svc.UpdateLotStatusAsync(id, (LotStatus)r.Status);
        if (ok) await cache.RemoveByPrefixAsync($"origin:dash:{tenant.OrgId}");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("lots/{id:int}/events")]
    public async Task<IActionResult> AddEvent(int id, [FromBody] EventReq r)
    {
        var (ok, msg) = await svc.AddEventAsync(id, r.CteId, r.GlnId, r.When == default ? DateTime.Now : r.When, r.Operator, r.Note, r.Kde ?? new(), r.BizStep, r.Disposition);
        if (ok) await cache.RemoveByPrefixAsync($"origin:dash:{tenant.OrgId}");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("lots/{id:int}/link")]
    public async Task<IActionResult> Link(int id, [FromBody] LinkReq r)
    {
        var (ok, msg) = await svc.LinkLotAsync(id, r.ParentCode ?? "", r.Quantity);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    // ── EPCIS CTE Timeline ──────────────────────────────────────────────────
    [HttpGet("epcis/timeline")]
    public async Task<IActionResult> EpcisTimeline([FromQuery] int? lotId = null, [FromQuery] string? bizStep = null, [FromQuery] string? q = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = (await svc.EpcisTimelineAsync(lotId, bizStep, q)).Select(e => new
        {
            e.Id, e.LotId, lotCode = e.Lot?.Code ?? $"#{e.LotId}", productName = e.Lot?.ProductName ?? "",
            e.Sequence, e.BizStep, e.Disposition, e.CteName, e.CteIcon,
            gln = e.GlnName ?? "—", e.EventTime, e.Operator, e.Note, kde = e.KdeJson, e.EventHash, e.PrevEventHash
        }).ToList();
        return page.HasValue ? Ok(OriginService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(all);
    }

    // ── FTA & HS Code Masters ───────────────────────────────────────────────
    [HttpGet("ftas")]
    public async Task<IActionResult> Ftas([FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = await svc.FtasAsync();
        return page.HasValue ? Ok(OriginService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(all);
    }

    [HttpPost("ftas")]
    public async Task<IActionResult> CreateFta([FromBody] FtaReq r)
    {
        var (ok, msg, id) = await svc.UpsertFtaAsync(null, new FtaAgreement
        {
            Code = r.Code ?? "", Name = r.Name ?? "", CoFormName = r.CoFormName ?? "Form E",
            DefaultRvcThresholdPct = r.DefaultRvcThresholdPct, DeMinimisPct = r.DeMinimisPct,
            CoValidityMonths = r.CoValidityMonths, MemberCountries = r.MemberCountries ?? "VN,CN", IsActive = r.IsActive
        });
        return ok ? Ok(new { ok, msg, id }) : BadRequest(new { error = msg });
    }

    [HttpPut("ftas/{id:int}")]
    public async Task<IActionResult> UpdateFta(int id, [FromBody] FtaReq r)
    {
        var (ok, msg, _) = await svc.UpsertFtaAsync(id, new FtaAgreement
        {
            Code = r.Code ?? "", Name = r.Name ?? "", CoFormName = r.CoFormName ?? "Form E",
            DefaultRvcThresholdPct = r.DefaultRvcThresholdPct, DeMinimisPct = r.DeMinimisPct,
            CoValidityMonths = r.CoValidityMonths, MemberCountries = r.MemberCountries ?? "VN,CN", IsActive = r.IsActive
        });
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("ftas/{id:int}")]
    public async Task<IActionResult> DeleteFta(int id)
    {
        var (ok, msg) = await svc.DeleteFtaAsync(id);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpGet("hs-codes")]
    public async Task<IActionResult> HsCodes([FromQuery] string? q = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = await svc.HsCodesAsync(q);
        return page.HasValue ? Ok(OriginService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(all);
    }

    [HttpPost("hs-codes")]
    public async Task<IActionResult> CreateHsCode([FromBody] HsReq r)
    {
        var (ok, msg, id) = await svc.UpsertHsCodeAsync(null, new HsCodeMaster
        {
            HsCode = r.HsCode ?? "", DescriptionVi = r.DescriptionVi ?? "",
            MfnTaxRatePct = r.MfnTaxRatePct, FtaTaxRatePct = r.FtaTaxRatePct,
            AtigaTaxPct = r.AtigaTaxPct, AcftaTaxPct = r.AcftaTaxPct, AkftaTaxPct = r.AkftaTaxPct, EvftaTaxPct = r.EvftaTaxPct,
            HasTariffQuota = r.HasTariffQuota, QuotaVolumeTon = r.QuotaVolumeTon, QuotaUsedTon = r.QuotaUsedTon, ImportControlNote = r.ImportControlNote,
            PsrRule = r.PsrRule ?? "RVC(40%)", RvcMinPct = r.RvcMinPct, IsActive = r.IsActive
        });
        return ok ? Ok(new { ok, msg, id }) : BadRequest(new { error = msg });
    }

    [HttpPut("hs-codes/{id:int}")]
    public async Task<IActionResult> UpdateHsCode(int id, [FromBody] HsReq r)
    {
        var (ok, msg, _) = await svc.UpsertHsCodeAsync(id, new HsCodeMaster
        {
            HsCode = r.HsCode ?? "", DescriptionVi = r.DescriptionVi ?? "",
            MfnTaxRatePct = r.MfnTaxRatePct, FtaTaxRatePct = r.FtaTaxRatePct,
            AtigaTaxPct = r.AtigaTaxPct, AcftaTaxPct = r.AcftaTaxPct, AkftaTaxPct = r.AkftaTaxPct, EvftaTaxPct = r.EvftaTaxPct,
            HasTariffQuota = r.HasTariffQuota, QuotaVolumeTon = r.QuotaVolumeTon, QuotaUsedTon = r.QuotaUsedTon, ImportControlNote = r.ImportControlNote,
            PsrRule = r.PsrRule ?? "RVC(40%)", RvcMinPct = r.RvcMinPct, IsActive = r.IsActive
        });
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("hs-codes/{id:int}")]
    public async Task<IActionResult> DeleteHsCode(int id)
    {
        var (ok, msg) = await svc.DeleteHsCodeAsync(id);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    // ── C/O Form E / Form D Certificate Workflow ────────────────────────────
    [HttpGet("co-certificates")]
    public async Task<IActionResult> CoCertificates([FromQuery] CoCertStatus? status = null, [FromQuery] string? formType = null, [FromQuery] string? q = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = (await svc.CoCertificatesAsync(status, formType, q)).Select(ToCoDto).ToList();
        return page.HasValue ? Ok(OriginService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(all);
    }

    [HttpGet("co-certificates/{id:int}")]
    public async Task<IActionResult> GetCoCertificate(int id)
    {
        var c = await svc.GetCoAsync(id);
        return c == null ? NotFound(new { error = "Không tìm thấy hồ sơ C/O." }) : Ok(ToCoDto(c));
    }

    [HttpPost("co-certificates")]
    public async Task<IActionResult> CreateCoCertificate([FromBody] CoReq r)
    {
        var (ok, msg, id) = await svc.CreateCoAsync(new CoCertificate
        {
            CoNumber = r.CoNumber ?? "", FormType = r.FormType ?? "Form E", FtaCode = r.FtaCode ?? "ACFTA",
            LotId = r.LotId, LotCode = r.LotCode ?? "", ProductName = r.ProductName ?? "", HsCode = r.HsCode ?? "",
            DestinationCountry = r.DestinationCountry ?? "CN", FobTotalValue = r.FobTotalValue,
            VnmTotalValue = r.VnmTotalValue, VomTotalValue = r.VomTotalValue,
            RvcThresholdPct = r.RvcThresholdPct > 0 ? r.RvcThresholdPct : 40m, Notes = r.Notes
        });
        return ok ? Ok(new { ok, msg, id }) : BadRequest(new { error = msg });
    }

    [HttpPut("co-certificates/{id:int}")]
    public async Task<IActionResult> UpdateCoCertificate(int id, [FromBody] CoReq r)
    {
        var (ok, msg) = await svc.UpdateCoAsync(id, new CoCertificate
        {
            FormType = r.FormType ?? "", FtaCode = r.FtaCode ?? "", DestinationCountry = r.DestinationCountry ?? "",
            HsCode = r.HsCode ?? "", FobTotalValue = r.FobTotalValue, VnmTotalValue = r.VnmTotalValue,
            VomTotalValue = r.VomTotalValue, Notes = r.Notes
        });
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("co-certificates/{id:int}")]
    public async Task<IActionResult> DeleteCoCertificate(int id)
    {
        var (ok, msg) = await svc.DeleteCoAsync(id);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("co-certificates/{id:int}/verify-hs")]
    public async Task<IActionResult> VerifyCoHs(int id, [FromBody] VerifyHsReq r)
    {
        var (ok, msg, cert) = await svc.VerifyCoHsCodeAsync(id, r.HsCode, r.Actor);
        return ok ? Ok(new { ok, msg, cert = cert != null ? ToCoDto(cert) : null }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("co-certificates/{id:int}/calculate-rvc")]
    public async Task<IActionResult> CalculateCoRvc(int id, [FromBody] CalcRvcReq r)
    {
        var (ok, msg, cert) = await svc.CalculateCoRvcAsync(id, r.FobTotalValue, r.VnmTotalValue, r.VomTotalValue, r.Criterion);
        return ok ? Ok(new { ok, msg, cert = cert != null ? ToCoDto(cert) : null }) : BadRequest(new { ok, error = msg, cert = cert != null ? ToCoDto(cert) : null });
    }

    [HttpPost("co-certificates/{id:int}/approve")]
    public async Task<IActionResult> ApproveCo(int id, [FromBody] ActorReq? r)
    {
        var (ok, msg, cert) = await svc.ApproveCoAsync(id, r?.Actor);
        return ok ? Ok(new { ok, msg, cert = cert != null ? ToCoDto(cert) : null }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("co-certificates/{id:int}/issue")]
    public async Task<IActionResult> IssueCo(int id, [FromBody] ActorReq? r)
    {
        var (ok, msg, cert) = await svc.IssueCoAsync(id, r?.Actor);
        return ok ? Ok(new { ok, msg, cert = cert != null ? ToCoDto(cert) : null }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("co-certificates/{id:int}/reject")]
    public async Task<IActionResult> RejectCo(int id, [FromBody] RejectCoReq? r)
    {
        var (ok, msg, cert) = await svc.RejectCoAsync(id, r?.Reason);
        return ok ? Ok(new { ok, msg, cert = cert != null ? ToCoDto(cert) : null }) : BadRequest(new { ok, error = msg });
    }

    // ── Multi-FTA Rules-of-Origin RVC Calculator, Cumulation, HS Tariff/Quota, Dossier & Customs ──
    [HttpPost("origin/evaluate-rvc")]
    public async Task<IActionResult> EvaluateRvc([FromBody] EvaluateMultiFtaRvcReq req)
        => Ok(await svc.EvaluateMultiFtaRvcAsync(req));

    [HttpPost("origin/simulate-cumulation")]
    public async Task<IActionResult> SimulateCumulation([FromBody] CumulationSimReq req)
        => Ok(await svc.SimulateBomCumulationAsync(req));

    [HttpGet("hs-codes/lookup")]
    public async Task<IActionResult> LookupHsTariff([FromQuery] string? q = null, [FromQuery] string? ftaCode = "ACFTA", [FromQuery] decimal fobValue = 10000m)
        => Ok(await svc.LookupHsTariffAsync(q, ftaCode, fobValue));

    [HttpPost("co-certificates/{id:int}/dossier")]
    public async Task<IActionResult> UpdateCoDossier(int id, [FromBody] DossierUpdateReq req)
    {
        var (ok, msg, cert) = await svc.UpdateCoDossierAsync(id, req);
        return ok ? Ok(new { ok, msg, cert = cert != null ? ToCoDto(cert) : null }) : BadRequest(new { ok, error = msg });
    }

    [HttpGet("customs")]
    public async Task<IActionResult> Customs([FromQuery] string? channel = null, [FromQuery] string? debtStatus = null, [FromQuery] string? q = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = (await svc.CustomsDeclarationsAsync(channel, debtStatus, q)).Select(d => new
        {
            d.Id, d.DeclNo, d.PortName, d.ChannelColor, d.CoCertificateId, d.CoNumber,
            d.HsCode, d.ProductSummary, d.FobValueUsd, d.MfnDutyUsd, d.FtaDutyUsd, d.DutySavedUsd,
            d.CoDebtStatus, d.CoDueDate, d.RegisteredAt, d.ClearedAt, d.Notes,
            daysRemaining = d.CoDueDate.HasValue ? (int)Math.Ceiling((d.CoDueDate.Value - DateTime.UtcNow).TotalDays) : (int?)null
        }).ToList();
        return page.HasValue ? Ok(OriginService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(all);
    }

    [HttpPost("customs")]
    public async Task<IActionResult> CreateCustoms([FromBody] CustomsReq r)
    {
        var (ok, msg, id) = await svc.UpsertCustomsDeclarationAsync(null, new CustomsDeclaration
        {
            DeclNo = r.DeclNo ?? "", PortName = r.PortName ?? "Cảng Cát Lái", ChannelColor = r.ChannelColor ?? "Green",
            CoCertificateId = r.CoCertificateId, CoNumber = r.CoNumber, HsCode = r.HsCode ?? "",
            ProductSummary = r.ProductSummary ?? "", FobValueUsd = r.FobValueUsd,
            MfnDutyUsd = r.MfnDutyUsd, FtaDutyUsd = r.FtaDutyUsd, DutySavedUsd = r.DutySavedUsd,
            CoDebtStatus = r.CoDebtStatus ?? "Cleared", CoDueDate = r.CoDueDate, Notes = r.Notes
        });
        return ok ? Ok(new { ok, msg, id }) : BadRequest(new { error = msg });
    }

    [HttpPut("customs/{id:int}")]
    public async Task<IActionResult> UpdateCustoms(int id, [FromBody] CustomsReq r)
    {
        var (ok, msg, _) = await svc.UpsertCustomsDeclarationAsync(id, new CustomsDeclaration
        {
            DeclNo = r.DeclNo ?? "", PortName = r.PortName ?? "Cảng Cát Lái", ChannelColor = r.ChannelColor ?? "Green",
            CoCertificateId = r.CoCertificateId, CoNumber = r.CoNumber, HsCode = r.HsCode ?? "",
            ProductSummary = r.ProductSummary ?? "", FobValueUsd = r.FobValueUsd,
            MfnDutyUsd = r.MfnDutyUsd, FtaDutyUsd = r.FtaDutyUsd, DutySavedUsd = r.DutySavedUsd,
            CoDebtStatus = r.CoDebtStatus ?? "Cleared", CoDueDate = r.CoDueDate, Notes = r.Notes
        });
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("customs/{id:int}/clear")]
    public async Task<IActionResult> ClearCustomsCoDebt(int id, [FromBody] ClearCoDebtReq r)
    {
        var (ok, msg, decl) = await svc.ClearCustomsCoDebtAsync(id, r.CoNumber, r.CoCertificateId);
        return ok ? Ok(new { ok, msg, decl }) : BadRequest(new { ok, error = msg });
    }

    [HttpDelete("customs/{id:int}")]
    public async Task<IActionResult> DeleteCustoms(int id)
    {
        var (ok, msg) = await svc.DeleteCustomsDeclarationAsync(id);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    // ── Orgs & Tenant Switcher ──────────────────────────────────────────────
    [HttpGet("orgs")]
    public async Task<IActionResult> Orgs([FromQuery] string? q = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        // Người không phải quản trị viên chỉ thấy tổ chức của mình (chuyển tổ chức vốn chỉ dành cho quản trị viên).
        var admin = User.Claims.Any(c => (c.Type is "role" or System.Security.Claims.ClaimTypes.Role) && c.Value.ToUpperInvariant() is "ADMIN" or "SUPERADMIN" or "SYSTEMTENANTADMIN");
        var all = (await svc.OrgsAsync())
            .Where(o => admin || o.Id == tenant.OrgId)
            .Where(o => string.IsNullOrWhiteSpace(q) || o.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || o.Code.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Select(o => new
            {
                o.Id, o.Code, o.Name, o.TaxCode, o.ExporterRegNo, o.DefaultCurrency,
                o.Address, o.LegalRepresentative, o.Phone, o.Email,
                apiKeyMasked = MaskKey(o.ApiKey), o.IsActive, o.CreatedAt, current = o.Id == tenant.OrgId
            }).ToList();
        return page.HasValue ? Ok(OriginService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(new { currentOrgId = tenant.OrgId, items = all });
    }

    [HttpPost("orgs")]
    public async Task<IActionResult> CreateOrg([FromBody] OrgReq r)
    {
        var (ok, msg, org) = await svc.CreateOrgAsync(new Org
        {
            Code = r.Code ?? "", Name = r.Name ?? "", TaxCode = r.TaxCode,
            ExporterRegNo = r.ExporterRegNo, DefaultCurrency = r.DefaultCurrency ?? "USD",
            Address = r.Address, LegalRepresentative = r.LegalRepresentative, Phone = r.Phone, Email = r.Email
        });
        return ok ? Ok(new { ok, msg, id = org!.Id, apiKeyMasked = MaskKey(org.ApiKey) }) : BadRequest(new { error = msg });
    }

    [HttpPut("orgs/{id:guid}")]
    public async Task<IActionResult> UpdateOrg(Guid id, [FromBody] OrgReq r)
    {
        var (ok, msg, org) = await svc.UpdateOrgAsync(id, new Org
        {
            Code = r.Code ?? "", Name = r.Name ?? "", TaxCode = r.TaxCode,
            ExporterRegNo = r.ExporterRegNo, DefaultCurrency = r.DefaultCurrency ?? "USD", IsActive = r.IsActive,
            Address = r.Address, LegalRepresentative = r.LegalRepresentative, Phone = r.Phone, Email = r.Email
        });
        return ok ? Ok(new { ok, msg, id = org!.Id }) : BadRequest(new { error = msg });
    }

    [HttpDelete("orgs/{id:guid}")]
    public async Task<IActionResult> DeleteOrg(Guid id)
    {
        var (ok, msg) = await svc.DeleteOrgAsync(id);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("orgs/{id:guid}/switch")]
    public async Task<IActionResult> SwitchOrg(Guid id)
    {
        var org = (await svc.OrgsAsync()).FirstOrDefault(o => o.Id == id);
        if (org == null) return NotFound(new { error = "Không tìm thấy tổ chức." });
        var opts = new CookieOptions { IsEssential = true, HttpOnly = false, SameSite = SameSiteMode.Lax, Path = "/", Expires = DateTimeOffset.UtcNow.AddDays(30) };
        Response.Cookies.Append(TenantContext.CookieName, org.ApiKey, opts);
        Response.Cookies.Append("org_name", org.Name, opts);
        return Ok(new { ok = true, msg = $"Đã chuyển sang {org.Name}.", orgId = org.Id, orgName = org.Name });
    }

    [HttpPost("orgs/{id:guid}/rotate-key")]
    public async Task<IActionResult> RotateOrgKey(Guid id)
    {
        var (ok, msg, org) = await svc.RotateOrgKeyAsync(id);
        return ok ? Ok(new { ok, msg, apiKey = org!.ApiKey, apiKeyMasked = MaskKey(org.ApiKey) }) : BadRequest(new { error = msg });
    }

    // ── Compliance BI & Public Trace / QR ───────────────────────────────────
    [HttpGet("reports/origin-bi")]
    public async Task<IActionResult> OriginBi() => Ok(await svc.OriginComplianceBiAsync());

    [AllowAnonymous]
    [HttpGet("public/qr.svg")]
    [Produces("image/svg+xml")]
    public IActionResult QrSvg([FromQuery] string text)
    {
        using var qrGen = new QRCodeGenerator();
        using var qrData = qrGen.CreateQrCode(string.IsNullOrWhiteSpace(text) ? "MINIORIGIN" : text, QRCodeGenerator.ECCLevel.M);
        var svg = new SvgQRCode(qrData).GetGraphic(4, "#065f46", "#ffffff", true);
        return Content(svg, "image/svg+xml; charset=utf-8");
    }

    [AllowAnonymous]
    [HttpGet("trace/{code}")]
    public async Task<IActionResult> Trace(string code)
    {
        var t = await svc.TraceByCodeAsync(code);
        return t == null ? NotFound(new { error = "Không tìm thấy mã lô." }) : Ok(MapTrace(t));
    }

    private static string MaskKey(string key) => string.IsNullOrEmpty(key) ? "" : key.Length <= 8 ? "****" : $"{key[..7]}****{key[^4..]}";

    private static object ToCoDto(CoCertificate c) => new
    {
        c.Id, c.CoNumber, c.FormType, c.FtaCode, c.LotId, c.LotCode, c.ProductId, c.ProductName,
        c.HsCode, c.DestinationCountry, c.FobTotalValue, c.VnmTotalValue, c.VomTotalValue,
        c.CalculatedRvcPct, c.RvcThresholdPct, c.RvcBuildUpPct, c.CumulationApplied, c.CriterionUsed, c.MfnDutyRatePct, c.FtaDutyRatePct, c.DutySavedAmount,
        status = (int)c.Status, statusText = Ui.CoStatus(c.Status).text, statusCss = Ui.CoStatus(c.Status).css,
        c.VerifiedBy, c.VerifiedAt, c.ApprovedBy, c.ApprovedAt, c.IssuedAt, c.RejectionReason, c.Notes,
        c.DossierChecklistJson, c.VerificationHash, c.CreatedAt
    };

    private static object MapTrace(LotTrace t) => new
    {
        code = t.Lot.Code, product = t.Lot.ProductName, hsCode = t.Lot.HsCode,
        origin = t.Lot.OriginGln?.Name, originGln = t.Lot.OriginGln?.Code,
        status = Ui.Lot(t.Lot.Status).text, recalled = t.Lot.Status == LotStatus.Recalled || t.Lot.ParentRecallFlag,
        recallReason = t.Lot.RecallReason, depth = t.Depth,
        events = t.Events.Select(e => new
        {
            cte = e.Ev.CteName, bizStep = e.Ev.BizStep, gln = e.Ev.GlnName, when = e.Ev.EventTime,
            op = e.Ev.Operator, note = e.Ev.Note, hash = e.Ev.EventHash,
            kdes = e.Kdes.Select(k => new { k.Label, k.Value, k.Unit })
        }),
        parents = t.Parents.Select(MapTrace)
    };
}

public record DashDto(int Lots, int Events, int Ctes, int Glns, List<object> Recent);

public class ProductReq { public string? Code { get; set; } public string? Gtin14 { get; set; } public string? Name { get; set; } public string? HsCode { get; set; } public string? Category { get; set; } public string? Unit { get; set; } public decimal NetWeightKg { get; set; } = 1; public decimal StandardYieldPct { get; set; } = 95; public string? DefaultOriginRule { get; set; } public decimal FobUnitPrice { get; set; } public string? ImageUrl { get; set; } public string? MediaUrls { get; set; } public bool IsActive { get; set; } = true; }
public class BomItemReq { public string? ComponentName { get; set; } public string? ComponentHsCode { get; set; } public string? OriginCountryCode { get; set; } public bool IsOriginating { get; set; } = true; public decimal QtyPerUnit { get; set; } = 1; public decimal UnitCost { get; set; } }
public class CteReq { public string Name { get; set; } = ""; public string? Code { get; set; } public string? Icon { get; set; } public int Ordinal { get; set; } public string? EpcisEventType { get; set; } public string? BizStepUri { get; set; } }
public class KdeReq { public string Key { get; set; } = ""; public string Label { get; set; } = ""; public string? DataType { get; set; } public string? Unit { get; set; } public decimal? MinValue { get; set; } public decimal? MaxValue { get; set; } public bool Required { get; set; } public int Ordinal { get; set; } }
public class GlnReq { public string Name { get; set; } = ""; public string? Code { get; set; } public int Type { get; set; } public string? CountryCode { get; set; } public string? ProvinceCity { get; set; } public string? Address { get; set; } public double? Latitude { get; set; } public double? Longitude { get; set; } public string? CertStandard { get; set; } public bool IsActive { get; set; } = true; }
public class LotReq { public string? Code { get; set; } public string? BatchNumber { get; set; } public string ProductName { get; set; } = ""; public string? Unit { get; set; } public decimal Quantity { get; set; } public int? OriginGlnId { get; set; } public string? HsCode { get; set; } public decimal FobUnitValue { get; set; } }
public class LotStatusReq { public int Status { get; set; } }
public class EventReq { public int CteId { get; set; } public int? GlnId { get; set; } public DateTime When { get; set; } public string? Operator { get; set; } public string? Note { get; set; } public string? BizStep { get; set; } public string? Disposition { get; set; } public Dictionary<string, string>? Kde { get; set; } }
public class LinkReq { public string? ParentCode { get; set; } public decimal? Quantity { get; set; } }
public class FtaReq { public string? Code { get; set; } public string? Name { get; set; } public string? CoFormName { get; set; } public decimal DefaultRvcThresholdPct { get; set; } = 40; public decimal DeMinimisPct { get; set; } = 10; public int CoValidityMonths { get; set; } = 12; public string? MemberCountries { get; set; } public bool IsActive { get; set; } = true; }
public class HsReq { public string? HsCode { get; set; } public string? DescriptionVi { get; set; } public decimal MfnTaxRatePct { get; set; } = 15; public decimal FtaTaxRatePct { get; set; } = 0; public decimal AtigaTaxPct { get; set; } = 0; public decimal AcftaTaxPct { get; set; } = 0; public decimal AkftaTaxPct { get; set; } = 0; public decimal EvftaTaxPct { get; set; } = 5; public bool HasTariffQuota { get; set; } public decimal QuotaVolumeTon { get; set; } public decimal QuotaUsedTon { get; set; } public string? ImportControlNote { get; set; } public string? PsrRule { get; set; } public decimal RvcMinPct { get; set; } = 40; public bool IsActive { get; set; } = true; }
public class CoReq { public string? CoNumber { get; set; } public string? FormType { get; set; } public string? FtaCode { get; set; } public int? LotId { get; set; } public string? LotCode { get; set; } public string? ProductName { get; set; } public string? HsCode { get; set; } public string? DestinationCountry { get; set; } public decimal FobTotalValue { get; set; } public decimal VnmTotalValue { get; set; } public decimal VomTotalValue { get; set; } public decimal RvcThresholdPct { get; set; } = 40; public string? Notes { get; set; } }
public class VerifyHsReq { public string? HsCode { get; set; } public string? Actor { get; set; } }
public class CalcRvcReq { public decimal FobTotalValue { get; set; } public decimal VnmTotalValue { get; set; } public decimal VomTotalValue { get; set; } public string? Criterion { get; set; } }
public class ActorReq { public string? Actor { get; set; } }
public class RejectCoReq { public string? Reason { get; set; } }
public class OrgReq { public string? Code { get; set; } public string? Name { get; set; } public string? TaxCode { get; set; } public string? ExporterRegNo { get; set; } public string? DefaultCurrency { get; set; } public string? Address { get; set; } public string? LegalRepresentative { get; set; } public string? Phone { get; set; } public string? Email { get; set; } public bool IsActive { get; set; } = true; }
public class CustomsReq { public string? DeclNo { get; set; } public string? PortName { get; set; } public string? ChannelColor { get; set; } public int? CoCertificateId { get; set; } public string? CoNumber { get; set; } public string? HsCode { get; set; } public string? ProductSummary { get; set; } public decimal FobValueUsd { get; set; } public decimal MfnDutyUsd { get; set; } public decimal FtaDutyUsd { get; set; } public decimal DutySavedUsd { get; set; } public string? CoDebtStatus { get; set; } public DateTime? CoDueDate { get; set; } public string? Notes { get; set; } }
public class ClearCoDebtReq { public string? CoNumber { get; set; } public int? CoCertificateId { get; set; } }
