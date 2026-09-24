using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;
using MiniOrigin.Services;
using Serilog;

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
FleetObs.ConfigureLogger("miniorigin");

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();
builder.WebHost.UseUrls($"http://0.0.0.0:{Environment.GetEnvironmentVariable("PORT") ?? "8080"}");

var conn = Environment.GetEnvironmentVariable("CONNECTION_STRING")
    ?? builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=miniorigin.db";
builder.Services.AddDbContext<AppDbContext>(o =>
{
    if (DbUtil.IsPostgres(conn)) o.UseNpgsql(DbUtil.ToNpgsql(conn));
    else o.UseSqlite(conn);
});
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddScoped<IOriginService, OriginService>();
builder.Services.AddScoped<IBrandService, BrandService>();
builder.Services.AddScoped<IWarrantyTypeService, WarrantyTypeService>();
builder.Services.AddScoped<IMaterialTypeService, MaterialTypeService>();
builder.Services.AddScoped<IPartTypeService, PartTypeService>();
builder.Services.AddScoped<IPartUnitService, PartUnitService>();
builder.Services.AddScoped<ISupplierService, SupplierService>();
builder.Services.AddScoped<IProductColorService, ProductColorService>();
builder.Services.AddScoped<IAuthenticityService, AuthenticityService>();
builder.Services.AddScoped<IVerifyBatchService, VerifyBatchService>();
builder.Services.AddScoped<IPackingService, PackingService>();
builder.Services.AddScoped<ISearchLogService, SearchLogService>();
builder.Services.AddScoped<IBomService, BomService>();
builder.Services.AddScoped<IDealerService, DealerService>();
builder.Services.AddScoped<ITraceTemplateService, TraceTemplateService>();
builder.Services.AddScoped<IInventoryService, InventoryService>();
builder.Services.AddScoped<IAgentService, AgentService>();
builder.Services.AddScoped<IFarmService, FarmService>();
builder.Services.AddScoped<IInventoryBlockService, InventoryBlockService>();
builder.Services.AddScoped<IPartUomService, PartUomService>();
builder.Services.AddScoped<IPartAlterService, PartAlterService>();
builder.Services.AddScoped<IInventoryOutTypeService, InventoryOutTypeService>();
builder.Services.AddScoped<IInventoryInTypeService, InventoryInTypeService>();
builder.Services.AddScoped<IInventoryInDryTypeService, InventoryInDryTypeService>();
builder.Services.AddFleetObs();
builder.Services.AddControllersWithViews();

var app = builder.Build();
using (var scope = app.Services.CreateScope())
    await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());

app.UseFleetObs();
FleetObs.ReportLicense(Environment.GetEnvironmentVariable("SSO_AUTHORITY") ?? "https://minisso.onrender.com", "miniorigin");

app.Use(async (ctx, next) =>
{
    var key = ctx.Request.Headers["X-Api-Key"].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(key)) ctx.Request.Cookies.TryGetValue(TenantContext.CookieName, out key);
    if (!string.IsNullOrWhiteSpace(key))
    {
        using var lookup = app.Services.CreateScope();
        var ldb = lookup.ServiceProvider.GetRequiredService<AppDbContext>();
        var org = await ldb.Orgs.FirstOrDefaultAsync(o => o.ApiKey == key);
        if (org != null) ctx.RequestServices.GetRequiredService<ITenantContext>().OrgId = org.Id;
    }
    await next();
});

app.UseStaticFiles();
app.MapGet("/healthz", () => "ok");
app.MapGet("/api/summary", async (IOriginService svc) =>
{
    var d = await svc.DashboardAsync();
    return Results.Ok(new { lots = d.Lots, events = d.Events, ctes = d.Ctes, glns = d.Glns });
});

// Tra cứu nguồn gốc công khai theo mã lô (xuyên tenant).
app.MapGet("/api/trace/{code}", async (string code, IOriginService svc, ISearchLogService logs) =>
{
    var t = await svc.TraceByCodeAsync(code);
    await logs.RecordAsync(code, SearchType.Trace, t != null);
    if (t == null) return Results.NotFound(new { error = "Không tìm thấy mã lô." });
    object Map(LotTrace x) => new
    {
        code = x.Lot.Code, product = x.Lot.ProductName, origin = x.Lot.OriginGln?.Name,
        events = x.Events.Select(e => new { e.Ev.CteName, when = e.Ev.EventTime, at = e.Ev.GlnName, e.Ev.Operator, kde = e.Kdes.Select(k => new { k.Label, k.Value, k.Unit }) }),
        parents = x.Parents.Select(Map)
    };
    return Results.Ok(Map(t));
});

// Danh mục Thương hiệu (nguồn gốc thương hiệu) — port từ Mst_Brand của InBrand.
app.MapGet("/api/brands", async (string? q, bool? active, IBrandService svc) =>
    Results.Ok((await svc.ListAsync(q, active)).Select(v => new
    {
        v.Brand.Id, v.Brand.Code, v.Brand.Name, v.Brand.Active, v.ProductCount
    })));

app.MapPost("/api/brands", async (BrandReq r, IBrandService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.Code ?? "", r.Name ?? "", r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/brands/{id:int}", async (int id, BrandReq r, IBrandService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.Name ?? "", r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/brands/{id:int}", async (int id, IBrandService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Danh mục Loại thời hạn bảo hành (nguồn gốc thương hiệu) — port từ Mst_PartWarrantyType của InBrand.
app.MapGet("/api/warranty-types", async (string? q, bool? active, IWarrantyTypeService svc) =>
    Results.Ok((await svc.ListAsync(q, active)).Select(v => new
    {
        v.Type.Id, v.Type.Code, v.Type.Name, v.Type.Active, v.Type.Remark, v.ProductCount
    })));

app.MapPost("/api/warranty-types", async (WarrantyTypeReq r, IWarrantyTypeService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.Code ?? "", r.Name ?? "", r.Remark, r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/warranty-types/{id:int}", async (int id, WarrantyTypeReq r, IWarrantyTypeService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.Name ?? "", r.Remark, r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/warranty-types/{id:int}", async (int id, IWarrantyTypeService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Gán loại bảo hành cho sản phẩm — port từ FK_MstPartWarrantyType_MstPart của InBrand.
app.MapPost("/api/warranty-types/assign", async (WarrantyAssignReq r, IWarrantyTypeService svc) =>
{
    var (ok, msg) = await svc.AssignProductAsync(r.ProductId, r.WarrantyTypeId);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Danh mục Nhóm vật liệu (loại vật liệu) — port từ Mst_PartMaterialType của InBrand.
app.MapGet("/api/material-types", async (string? q, bool? active, IMaterialTypeService svc) =>
    Results.Ok((await svc.ListAsync(q, active)).Select(v => new
    {
        v.Type.Id, v.Type.Code, v.Type.Name, v.Type.Active, v.ProductCount
    })));

app.MapPost("/api/material-types", async (MaterialTypeReq r, IMaterialTypeService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.Code ?? "", r.Name ?? "", r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/material-types/{id:int}", async (int id, MaterialTypeReq r, IMaterialTypeService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.Name ?? "", r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/material-types/{id:int}", async (int id, IMaterialTypeService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Gán nhóm vật liệu cho sản phẩm — port từ MstPart.PMType của InBrand.
app.MapPost("/api/material-types/assign", async (MaterialTypeAssignReq r, IMaterialTypeService svc) =>
{
    var (ok, msg) = await svc.AssignProductAsync(r.ProductId, r.MaterialTypeId);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Danh mục Loại sản phẩm (nguồn gốc thương hiệu) — port từ Mst_PartType của InBrand.
app.MapGet("/api/part-types", async (string? q, bool? active, IPartTypeService svc) =>
    Results.Ok((await svc.ListAsync(q, active)).Select(v => new
    {
        v.Type.Id, v.Type.Code, v.Type.Name, v.Type.Active, v.ProductCount
    })));

app.MapPost("/api/part-types", async (PartTypeReq r, IPartTypeService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.Code ?? "", r.Name ?? "", r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/part-types/{id:int}", async (int id, PartTypeReq r, IPartTypeService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.Name ?? "", r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/part-types/{id:int}", async (int id, IPartTypeService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Gán loại sản phẩm cho sản phẩm — port từ MstPart.PartType của InBrand.
app.MapPost("/api/part-types/assign", async (PartTypeAssignReq r, IPartTypeService svc) =>
{
    var (ok, msg) = await svc.AssignProductAsync(r.ProductId, r.PartTypeId);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Danh mục Đơn vị tính (master) — port từ Mst_PartUnit của InBrand.
app.MapGet("/api/part-units", async (string? q, bool? active, IPartUnitService svc) =>
    Results.Ok((await svc.ListAsync(q, active)).Select(v => new
    {
        v.Unit.Id, v.Unit.Code, v.Unit.Name, v.Unit.IsStandard, v.Unit.Active, v.ProductCount
    })));

app.MapPost("/api/part-units", async (PartUnitReq r, IPartUnitService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.Code ?? "", r.Name ?? "", r.IsStandard, r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/part-units/{id:int}", async (int id, PartUnitReq r, IPartUnitService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.Name ?? "", r.IsStandard, r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/part-units/{id:int}", async (int id, IPartUnitService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Danh mục Nhà cung cấp (master) — port từ Mst_Supplier của InBrand.
app.MapGet("/api/suppliers", async (string? q, bool? active, ISupplierService svc) =>
    Results.Ok((await svc.ListAsync(q, active)).Select(v => new
    {
        v.Supplier.Id, v.Supplier.Code, v.Supplier.Name, v.Supplier.Type, v.Supplier.Active
    })));

app.MapPost("/api/suppliers", async (SupplierReq r, ISupplierService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.Code ?? "", r.Name ?? "", r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/suppliers/{id:int}", async (int id, SupplierReq r, ISupplierService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.Name ?? "", r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/suppliers/{id:int}", async (int id, ISupplierService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Danh mục Màu sắc sản phẩm (nguồn gốc thương hiệu) — port từ Mst_PartColor của InBrand.
app.MapGet("/api/colors", async (string? q, bool? active, IProductColorService svc) =>
    Results.Ok((await svc.ListColorsAsync(q, active)).Select(v => new
    {
        v.Color.Id, v.Color.Code, v.Color.Name, v.Color.NameVn, v.Color.Active, v.ProductCount
    })));

app.MapPost("/api/colors", async (ColorReq r, IProductColorService svc) =>
{
    var (ok, msg, id) = await svc.CreateColorAsync(r.Code ?? "", r.Name ?? "", r.NameVn ?? "", r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/colors/{id:int}", async (int id, ColorReq r, IProductColorService svc) =>
{
    var (ok, msg) = await svc.UpdateColorAsync(id, r.Name ?? "", r.NameVn ?? "", r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/colors/{id:int}", async (int id, IProductColorService svc) =>
{
    var (ok, msg) = await svc.DeleteColorAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Gán màu cho sản phẩm — port từ Mst_MapPartColor của InBrand.
// Luật: mỗi sản phẩm chỉ có tối đa 1 màu mặc định.
app.MapGet("/api/color-maps", async (int? productId, string? q, IProductColorService svc) =>
    Results.Ok((await svc.ListMapsAsync(productId, q)).Select(v => new
    {
        v.Map.Id, v.Map.ProductId, productName = v.ProductName, v.Map.ColorId,
        colorName = v.ColorName, colorNameVn = v.ColorNameVn, v.Map.IsDefault, v.Map.Active
    })));

app.MapPost("/api/color-maps", async (ColorMapReq r, IProductColorService svc) =>
{
    var (ok, msg, id) = await svc.AssignAsync(r.ProductId, r.ColorId, r.IsDefault);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/color-maps/{id:int}/default", async (int id, ColorMapDefaultReq r, IProductColorService svc) =>
{
    var (ok, msg) = await svc.SetMapDefaultAsync(id, r.IsDefault);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/color-maps/{id:int}", async (int id, IProductColorService svc) =>
{
    var (ok, msg) = await svc.RemoveMapAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Xác thực sản phẩm chính hãng (nguồn gốc thương hiệu) — port từ module BrandPositioning của InBrand.
// Tra cứu công khai theo serial (không lộ mã bí mật).
app.MapGet("/api/authenticity/{serial}", async (string serial, IAuthenticityService svc, ISearchLogService logs) =>
{
    var u = await svc.LookupAsync(serial);
    await logs.RecordAsync(serial, SearchType.Authenticity, u != null);
    return u == null ? Results.NotFound(new { error = "Không tìm thấy sản phẩm." }) : Results.Ok(u);
});

// Xác thực cặp Serial + mã bí mật (PIN).
app.MapPost("/api/authenticity/verify", async (VerifyReq r, IAuthenticityService svc) =>
{
    var res = await svc.VerifyAsync(r.Serial ?? "", r.Pin ?? "");
    return res.Ok ? Results.Ok(res) : Results.BadRequest(res);
});

// Kích hoạt bảo hành (lần xác thực đầu) + ghi thông tin khách hàng.
app.MapPost("/api/authenticity/activate", async (ActivateReq r, IAuthenticityService svc) =>
{
    var res = await svc.ActivateAsync(r.Serial ?? "", r.Pin ?? "", r.CustomerName, r.Phone, r.Address);
    return res.Ok ? Results.Ok(res) : Results.BadRequest(res);
});

// Danh sách đơn vị sản phẩm (admin).
app.MapGet("/api/units", async (string? q, IAuthenticityService svc) =>
    Results.Ok((await svc.ListAsync(q)).Select(u => new
    {
        u.Id, u.SerialNo, u.ProductName, brand = u.Brand?.Name, u.LotCode, u.Origin,
        u.Activated, u.WarrantyDateStart, u.WarrantyMonths, u.VerifyCount
    })));

app.MapPost("/api/units", async (UnitReq r, IAuthenticityService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.Serial ?? "", r.Pin ?? "", r.ProductId, r.BrandId, r.LotCode, r.Origin, r.WarrantyMonths);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

// Lần xuất ghép (batch xác thực) — port từ Inv_VerifiedIDInOut của InBrand.
// Gom nhiều tem (IDNo) đã xác thực để ghép với 1 đơn hàng/phiếu xuất.
app.MapGet("/api/verify-batches", async (string? q, IVerifyBatchService svc) =>
    Results.Ok((await svc.ListAsync(q)).Select(s => new
    {
        s.Batch.Id, s.Batch.Code, s.Batch.ProductName, s.Batch.RefNo, s.Batch.RefNoSys,
        s.Batch.PlateNo, s.Batch.ReceivePlace, s.Batch.QtyPlan, s.Batch.QtyInit, s.Batch.QtyVerified,
        status = s.Batch.Status.ToString(), s.QtyOK, s.QtyNG, s.QtyRemain, s.Batch.CreatedAt
    })));

app.MapGet("/api/verify-batches/{id:int}", async (int id, IVerifyBatchService svc) =>
{
    var s = await svc.GetAsync(id);
    if (s == null) return Results.NotFound(new { error = "Không tìm thấy lần xuất ghép." });
    return Results.Ok(new
    {
        s.Batch.Id, s.Batch.Code, s.Batch.ProductName, s.Batch.RefNo, s.Batch.RefNoSys,
        s.Batch.TransportType, s.Batch.PlateNo, s.Batch.ReceivePlace, s.Batch.InvOutType,
        s.Batch.QtyPlan, s.Batch.QtyInit, s.Batch.QtyVerified, status = s.Batch.Status.ToString(),
        s.QtyOK, s.QtyNG, s.QtyRemain,
        items = s.Batch.Items.Select(i => new { i.IdNo, i.ProductName, i.BoxNo, i.CustomerName, i.FlagNG, i.ErrorReason, i.ScannedAt })
    });
});

app.MapPost("/api/verify-batches", async (VerifyBatchReq r, IVerifyBatchService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.ProductName ?? "", r.RefNo, r.RefNoSys, r.TransportType, r.PlateNo, r.ReceivePlace, r.InvOutType, r.QtyPlan);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

// Quét 1 tem vào lần ghép (tem lỗi vẫn ghi nhận nhưng không tính vào số ghép được).
app.MapPost("/api/verify-batches/{id:int}/scan", async (int id, ScanReq r, IVerifyBatchService svc) =>
{
    var (ok, msg, isNG) = await svc.ScanAsync(id, r.IdNo ?? "", r.Pin, r.BoxNo, r.CustomerName);
    return ok ? Results.Ok(new { ok, isNG, message = msg }) : Results.BadRequest(new { error = msg });
});

app.MapPost("/api/verify-batches/{id:int}/merge", async (int id, IVerifyBatchService svc) =>
{
    var (ok, msg) = await svc.MergeAsync(id);
    return ok ? Results.Ok(new { ok, message = msg }) : Results.BadRequest(new { error = msg });
});

app.MapPost("/api/verify-batches/{id:int}/cancel", async (int id, IVerifyBatchService svc) =>
{
    var (ok, msg) = await svc.CancelAsync(id);
    return ok ? Results.Ok(new { ok, message = msg }) : Results.BadRequest(new { error = msg });
});

// Đóng hộp / Đóng thùng (packing) — port từ module Box/Can của InBrand.
// Tra cứu công khai theo mã hộp: trả về danh sách serial bên trong.
app.MapGet("/api/boxes/lookup/{code}", async (string code, IPackingService svc, ISearchLogService logs) =>
{
    var b = await svc.LookupBoxAsync(code);
    await logs.RecordAsync(code, SearchType.Box, b != null);
    return b == null ? Results.NotFound(new { error = "Không tìm thấy mã hộp." }) : Results.Ok(b);
});

app.MapGet("/api/boxes", async (string? q, IPackingService svc) =>
    Results.Ok((await svc.ListBoxesAsync(q)).Select(s => new
    {
        s.Box.Id, s.Box.Code, s.Box.SecretNo, s.Box.Remark, canCode = s.CanCode, s.ItemCount, s.Box.CreatedAt
    })));

app.MapGet("/api/boxes/{id:int}", async (int id, IPackingService svc) =>
{
    var s = await svc.GetBoxAsync(id);
    if (s == null) return Results.NotFound(new { error = "Không tìm thấy hộp." });
    return Results.Ok(new
    {
        s.Box.Id, s.Box.Code, s.Box.SecretNo, s.Box.Remark, canCode = s.CanCode, s.ItemCount,
        items = s.Box.Items.Select(i => new { i.SerialNo, i.ProductName, i.PackedAt })
    });
});

app.MapPost("/api/boxes", async (BoxReq r, IPackingService svc) =>
{
    var (ok, msg, id) = await svc.CreateBoxAsync(r.Code ?? "", r.SecretNo, r.Remark);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPost("/api/boxes/{id:int}/pack", async (int id, PackSerialReq r, IPackingService svc) =>
{
    var (ok, msg) = await svc.PackSerialAsync(id, r.SerialNo ?? "");
    return ok ? Results.Ok(new { ok, message = msg }) : Results.BadRequest(new { error = msg });
});

app.MapPost("/api/boxes/{id:int}/unpack", async (int id, PackSerialReq r, IPackingService svc) =>
{
    var (ok, msg) = await svc.UnpackSerialAsync(id, r.SerialNo ?? "");
    return ok ? Results.Ok(new { ok, message = msg }) : Results.BadRequest(new { error = msg });
});

app.MapGet("/api/cans", async (string? q, IPackingService svc) =>
    Results.Ok((await svc.ListCansAsync(q)).Select(s => new
    {
        s.Can.Id, s.Can.Code, s.Can.SecretNo, s.Can.Remark, s.BoxCount, s.ItemCount, s.Can.CreatedAt
    })));

app.MapGet("/api/cans/{id:int}", async (int id, IPackingService svc) =>
{
    var s = await svc.GetCanAsync(id);
    if (s == null) return Results.NotFound(new { error = "Không tìm thấy thùng." });
    return Results.Ok(new
    {
        s.Can.Id, s.Can.Code, s.Can.SecretNo, s.Can.Remark, s.BoxCount, s.ItemCount,
        boxes = s.Can.Boxes.Select(b => new { b.Id, b.Code, itemCount = b.Items.Count })
    });
});

app.MapPost("/api/cans", async (CanReq r, IPackingService svc) =>
{
    var (ok, msg, id) = await svc.CreateCanAsync(r.Code ?? "", r.SecretNo, r.Remark);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPost("/api/cans/{id:int}/pack", async (int id, PackBoxReq r, IPackingService svc) =>
{
    var (ok, msg) = await svc.PackBoxAsync(id, r.BoxCode ?? "");
    return ok ? Results.Ok(new { ok, message = msg }) : Results.BadRequest(new { error = msg });
});

app.MapPost("/api/cans/{id:int}/unpack", async (int id, PackBoxReq r, IPackingService svc) =>
{
    var (ok, msg) = await svc.UnpackBoxAsync(id, r.BoxCode ?? "");
    return ok ? Results.Ok(new { ok, message = msg }) : Results.BadRequest(new { error = msg });
});

// Lịch sử tra cứu — port từ Rpt_SearchHis của InBrand.
app.MapGet("/api/search-logs", async (string? q, SearchType? type, ISearchLogService svc) =>
    Results.Ok((await svc.ListAsync(q, type)).Select(x => new
    {
        x.Id, x.SearchCode, x.UserCode, type = x.Type.ToString(), x.Found, x.VisitId, x.SearchDTime
    })));

app.MapGet("/api/search-logs/stats", async (ISearchLogService svc) => Results.Ok(await svc.StatsAsync()));

// Định mức nguyên vật liệu (Bill of Materials) — port từ Mst_BOM / Mst_BOMDtl / Mst_BOMType của InBrand.
// Loại BOM (Mst_BOMType).
app.MapGet("/api/bom-types", async (string? q, bool? active, IBomService svc) =>
    Results.Ok((await svc.ListTypesAsync(q, active)).Select(v => new
    {
        v.Type.Id, v.Type.Code, v.Type.Description, v.Type.Active, v.BomCount
    })));

app.MapPost("/api/bom-types", async (BomTypeReq r, IBomService svc) =>
{
    var (ok, msg, id) = await svc.CreateTypeAsync(r.Code ?? "", r.Description, r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/bom-types/{id:int}", async (int id, BomTypeReq r, IBomService svc) =>
{
    var (ok, msg) = await svc.UpdateTypeAsync(id, r.Description, r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/bom-types/{id:int}", async (int id, IBomService svc) =>
{
    var (ok, msg) = await svc.DeleteTypeAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// BOM (Mst_BOM + Mst_BOMDtl).
app.MapGet("/api/boms", async (string? q, BomStatus? status, IBomService svc) =>
    Results.Ok((await svc.ListAsync(q, status)).Select(v => new
    {
        v.Bom.Id, v.Bom.Code, v.Bom.ParentProductId, parentProductName = v.ParentProductName,
        v.Bom.BomTypeId, bomTypeCode = v.BomTypeCode, v.Bom.IsDefault, status = v.Bom.Status.ToString(),
        v.LineCount, v.Bom.Remark, v.Bom.CreatedAt
    })));

app.MapGet("/api/boms/{id:int}", async (int id, IBomService svc) =>
{
    var d = await svc.GetAsync(id);
    if (d == null) return Results.NotFound(new { error = "Không tìm thấy BOM." });
    return Results.Ok(new
    {
        d.Bom.Id, d.Bom.Code, d.Bom.ParentProductId, parentProductName = d.ParentProductName,
        d.Bom.BomTypeId, bomTypeCode = d.BomTypeCode, d.Bom.IsDefault, status = d.Bom.Status.ToString(),
        d.Bom.Remark, d.Bom.ApproveDTime, d.Bom.FinishDTime,
        lines = d.Lines.Select(l => new { l.Line.Id, l.Line.ComponentProductId, componentCode = l.ComponentCode, componentName = l.ComponentName, l.Line.Qty, l.Line.Unit, l.Line.ValCost, status = l.Line.Status.ToString() })
    });
});

app.MapPost("/api/boms", async (BomReq r, IBomService svc) =>
{
    var lines = (r.Lines ?? new()).Select(l => new BomLineInput(l.ComponentProductId, l.Qty, l.Unit)).ToList();
    var (ok, msg, id) = await svc.CreateAsync(r.Code ?? "", r.ParentProductId, r.BomTypeId, r.IsDefault, r.Remark, lines);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/boms/{id:int}", async (int id, BomUpdateReq r, IBomService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.IsDefault, r.Remark);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapPost("/api/boms/{id:int}/approve", async (int id, IBomService svc) =>
{
    var (ok, msg) = await svc.ApproveAsync(id);
    return ok ? Results.Ok(new { ok, message = msg }) : Results.BadRequest(new { error = msg });
});

app.MapPost("/api/boms/{id:int}/finish", async (int id, IBomService svc) =>
{
    var (ok, msg) = await svc.FinishAsync(id);
    return ok ? Results.Ok(new { ok, message = msg }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/boms/{id:int}", async (int id, IBomService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapPost("/api/search-logs", async (SearchLogReq r, ISearchLogService svc) =>
{
    var log = await svc.RecordAsync(r.SearchCode ?? "", r.Type, r.Found, r.UserCode, r.VisitId);
    return Results.Ok(new { log.Id });
});

// Danh mục Đại lý (nguồn gốc thương hiệu) — port từ Mst_Dealer / Mst_DealerType của InBrand.
// Loại đại lý (Mst_DealerType).
app.MapGet("/api/dealer-types", async (string? q, bool? active, IDealerService svc) =>
    Results.Ok((await svc.ListTypesAsync(q, active)).Select(v => new
    {
        v.Type.Id, v.Type.Code, v.Type.Name, v.Type.Active, v.DealerCount
    })));

app.MapPost("/api/dealer-types", async (DealerTypeReq r, IDealerService svc) =>
{
    var (ok, msg, id) = await svc.CreateTypeAsync(r.Code ?? "", r.Name ?? "", r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/dealer-types/{id:int}", async (int id, DealerTypeReq r, IDealerService svc) =>
{
    var (ok, msg) = await svc.UpdateTypeAsync(id, r.Name ?? "", r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/dealer-types/{id:int}", async (int id, IDealerService svc) =>
{
    var (ok, msg) = await svc.DeleteTypeAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Đại lý (Mst_Dealer) — phân cấp cha–con; đại lý cấp trên phải tồn tại & đang hoạt động.
app.MapGet("/api/dealers", async (string? q, bool? active, IDealerService svc) =>
    Results.Ok((await svc.ListAsync(q, active)).Select(v => new
    {
        v.Dealer.Id, v.Dealer.Code, v.Dealer.Name, v.Dealer.ParentId, parentName = v.ParentName,
        v.Dealer.DealerTypeId, dealerTypeName = v.DealerTypeName, v.Dealer.InvCode,
        v.Dealer.MaterialTypeCode, v.Dealer.SkycicSiteID, v.Dealer.IsRoot, v.Dealer.Level,
        v.Dealer.Active, v.Dealer.Remark, v.ChildCount
    })));

app.MapGet("/api/dealers/{id:int}", async (int id, IDealerService svc) =>
{
    var v = await svc.GetAsync(id);
    if (v == null) return Results.NotFound(new { error = "Không tìm thấy đại lý." });
    return Results.Ok(new
    {
        v.Dealer.Id, v.Dealer.Code, v.Dealer.Name, v.Dealer.ParentId, parentName = v.ParentName,
        v.Dealer.DealerTypeId, dealerTypeName = v.DealerTypeName, v.Dealer.InvCode,
        v.Dealer.MaterialTypeCode, v.Dealer.SkycicSiteID, v.Dealer.IsRoot, v.Dealer.BuCode,
        v.Dealer.BuPattern, v.Dealer.Level, v.Dealer.Active, v.Dealer.Remark, v.ChildCount
    });
});

app.MapPost("/api/dealers", async (DealerReq r, IDealerService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.Code ?? "", r.Name ?? "", r.ParentId, r.DealerTypeId,
        r.InvCode, r.MaterialTypeCode, r.SkycicSiteID, r.Remark, r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/dealers/{id:int}", async (int id, DealerReq r, IDealerService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.Name ?? "", r.ParentId, r.DealerTypeId,
        r.InvCode, r.MaterialTypeCode, r.SkycicSiteID, r.Remark, r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/dealers/{id:int}", async (int id, IDealerService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Mẫu truy xuất (TemplateNWType) — port từ Mst_TemplateNWType / TplNWT_Mst_CTE / TplNWT_Mst_KDE / TplNWT_CTE_KDE của InBrand (module eTemNN).
// Một mẫu định nghĩa bộ sự kiện (CTE) + thành phần dữ liệu (KDE) + gán CTE-KDE; vòng đời PENDING → APPROVE → CANCEL.
app.MapGet("/api/trace-templates", async (string? q, TraceTemplateStatus? status, ITraceTemplateService svc) =>
    Results.Ok((await svc.ListAsync(q, status)).Select(v => new
    {
        v.Template.Id, v.Template.Code, v.Template.Name, status = v.Template.Status.ToString(),
        v.Template.Remark, v.CteCount, v.KdeCount, v.CteKdeCount, v.Template.CreatedAt
    })));

app.MapGet("/api/trace-templates/{id:int}", async (int id, ITraceTemplateService svc) =>
{
    var d = await svc.GetAsync(id);
    if (d == null) return Results.NotFound(new { error = "Không tìm thấy mẫu truy xuất." });
    return Results.Ok(new
    {
        d.Template.Id, d.Template.Code, d.Template.Name, status = d.Template.Status.ToString(),
        d.Template.Remark, d.Template.ApproveDTime, d.Template.CancelDTime,
        ctes = d.Ctes.Select(c => new { c.Code, c.Name, c.ApiLink, c.Active }),
        kdes = d.Kdes.Select(k => new { k.Code, k.Name, k.DataType, k.RefNoList, k.FlagList, k.FlagQuery, k.Active }),
        cteKdes = d.CteKdes.Select(m => new { m.CteCode, m.KdeCode, m.ApiLink, m.FlagOsOrgView, m.FlagKey })
    });
});

app.MapPost("/api/trace-templates", async (TraceTemplateReq r, ITraceTemplateService svc) =>
{
    var ctes = (r.Ctes ?? new()).Select(c => new TraceCteInput(c.Code ?? "", c.Name ?? "", c.ApiLink)).ToList();
    var kdes = (r.Kdes ?? new()).Select(k => new TraceKdeInput(k.Code ?? "", k.Name ?? "", k.DataType, k.RefNoList, k.FlagList, k.FlagQuery)).ToList();
    var maps = (r.CteKdes ?? new()).Select(m => new TraceCteKdeInput(m.CteCode ?? "", m.KdeCode ?? "", m.ApiLink, m.FlagOsOrgView, m.FlagKey)).ToList();
    var (ok, msg, id) = await svc.CreateAsync(r.Code ?? "", r.Name ?? "", r.Remark, ctes, kdes, maps);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/trace-templates/{id:int}", async (int id, TraceTemplateReq r, ITraceTemplateService svc) =>
{
    var ctes = (r.Ctes ?? new()).Select(c => new TraceCteInput(c.Code ?? "", c.Name ?? "", c.ApiLink)).ToList();
    var kdes = (r.Kdes ?? new()).Select(k => new TraceKdeInput(k.Code ?? "", k.Name ?? "", k.DataType, k.RefNoList, k.FlagList, k.FlagQuery)).ToList();
    var maps = (r.CteKdes ?? new()).Select(m => new TraceCteKdeInput(m.CteCode ?? "", m.KdeCode ?? "", m.ApiLink, m.FlagOsOrgView, m.FlagKey)).ToList();
    var (ok, msg) = await svc.UpdateAsync(id, r.Name ?? "", r.Remark, ctes, kdes, maps);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapPost("/api/trace-templates/{id:int}/approve", async (int id, ITraceTemplateService svc) =>
{
    var (ok, msg) = await svc.ApproveAsync(id);
    return ok ? Results.Ok(new { ok, message = msg }) : Results.BadRequest(new { error = msg });
});

app.MapPost("/api/trace-templates/{id:int}/cancel", async (int id, ITraceTemplateService svc) =>
{
    var (ok, msg) = await svc.CancelAsync(id);
    return ok ? Results.Ok(new { ok, message = msg }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/trace-templates/{id:int}", async (int id, ITraceTemplateService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Danh mục Kho hàng (nguồn gốc thương hiệu) — port từ Mst_Inventory / Mst_InventoryType / Mst_InventoryLevelType của InBrand.
// Loại kho (Mst_InventoryType).
app.MapGet("/api/inventory-types", async (string? q, bool? active, IInventoryService svc) =>
    Results.Ok((await svc.ListTypesAsync(q, active)).Select(v => new
    {
        v.Type.Id, v.Type.Code, v.Type.Name, v.Type.Active, v.InventoryCount
    })));

app.MapPost("/api/inventory-types", async (InventoryTypeReq r, IInventoryService svc) =>
{
    var (ok, msg, id) = await svc.CreateTypeAsync(r.Code ?? "", r.Name ?? "", r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/inventory-types/{id:int}", async (int id, InventoryTypeReq r, IInventoryService svc) =>
{
    var (ok, msg) = await svc.UpdateTypeAsync(id, r.Name ?? "", r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/inventory-types/{id:int}", async (int id, IInventoryService svc) =>
{
    var (ok, msg) = await svc.DeleteTypeAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Cấp kho (Mst_InventoryLevelType).
app.MapGet("/api/inventory-level-types", async (string? q, bool? active, IInventoryService svc) =>
    Results.Ok((await svc.ListLevelTypesAsync(q, active)).Select(v => new
    {
        v.LevelType.Id, v.LevelType.Code, v.LevelType.Name, v.LevelType.Active, v.InventoryCount
    })));

app.MapPost("/api/inventory-level-types", async (InventoryLevelTypeReq r, IInventoryService svc) =>
{
    var (ok, msg, id) = await svc.CreateLevelTypeAsync(r.Code ?? "", r.Name ?? "", r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/inventory-level-types/{id:int}", async (int id, InventoryLevelTypeReq r, IInventoryService svc) =>
{
    var (ok, msg) = await svc.UpdateLevelTypeAsync(id, r.Name ?? "", r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/inventory-level-types/{id:int}", async (int id, IInventoryService svc) =>
{
    var (ok, msg) = await svc.DeleteLevelTypeAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Kho hàng (Mst_Inventory) — phân cấp cha–con; kho cấp trên + loại kho + cấp kho phải tồn tại & đang hoạt động.
app.MapGet("/api/inventories", async (string? q, bool? active, IInventoryService svc) =>
    Results.Ok((await svc.ListAsync(q, active)).Select(v => new
    {
        v.Inventory.Id, v.Inventory.Code, v.Inventory.Name, v.Inventory.ParentId, parentName = v.ParentName,
        v.Inventory.TypeId, typeName = v.TypeName, v.Inventory.LevelTypeId, levelTypeName = v.LevelTypeName,
        v.Inventory.Address, v.Inventory.ContactName, v.Inventory.ContactPhone, v.Inventory.ContactEmail,
        v.Inventory.Level, v.Inventory.Active, v.Inventory.Remark, v.ChildCount
    })));

app.MapGet("/api/inventories/{id:int}", async (int id, IInventoryService svc) =>
{
    var v = await svc.GetAsync(id);
    if (v == null) return Results.NotFound(new { error = "Không tìm thấy kho." });
    return Results.Ok(new
    {
        v.Inventory.Id, v.Inventory.Code, v.Inventory.Name, v.Inventory.ParentId, parentName = v.ParentName,
        v.Inventory.TypeId, typeName = v.TypeName, v.Inventory.LevelTypeId, levelTypeName = v.LevelTypeName,
        v.Inventory.BuCode, v.Inventory.BuPattern, v.Inventory.Level, v.Inventory.Address,
        v.Inventory.ContactName, v.Inventory.ContactPhone, v.Inventory.ContactEmail,
        v.Inventory.Active, v.Inventory.Remark, v.ChildCount
    });
});

app.MapPost("/api/inventories", async (InventoryReq r, IInventoryService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.Code ?? "", r.Name ?? "", r.ParentId, r.TypeId, r.LevelTypeId,
        r.Address, r.ContactName, r.ContactPhone, r.ContactEmail, r.Remark, r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/inventories/{id:int}", async (int id, InventoryReq r, IInventoryService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.Name ?? "", r.ParentId, r.TypeId, r.LevelTypeId,
        r.Address, r.ContactName, r.ContactPhone, r.ContactEmail, r.Remark, r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/inventories/{id:int}", async (int id, IInventoryService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Danh mục địa lý & Đại lý uỷ quyền — port từ Mst_Province / Mst_District / Mst_Agent của InBrand.
// Cây địa lý: Tỉnh → Huyện → Đại lý uỷ quyền.
// Tỉnh/Thành (Mst_Province).
app.MapGet("/api/provinces", async (string? q, bool? active, IAgentService svc) =>
    Results.Ok((await svc.ListProvincesAsync(q, active)).Select(v => new
    {
        v.Province.Id, v.Province.Code, v.Province.Name, v.Province.Active, v.Province.Remark,
        v.DistrictCount, v.AgentCount
    })));

app.MapPost("/api/provinces", async (ProvinceReq r, IAgentService svc) =>
{
    var (ok, msg, id) = await svc.CreateProvinceAsync(r.Code ?? "", r.Name ?? "", r.Remark, r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/provinces/{id:int}", async (int id, ProvinceReq r, IAgentService svc) =>
{
    var (ok, msg) = await svc.UpdateProvinceAsync(id, r.Name ?? "", r.Remark, r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/provinces/{id:int}", async (int id, IAgentService svc) =>
{
    var (ok, msg) = await svc.DeleteProvinceAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Quận/Huyện (Mst_District) — thuộc 1 tỉnh; mã huyện duy nhất trong tỉnh.
app.MapGet("/api/districts", async (int? provinceId, string? q, bool? active, IAgentService svc) =>
    Results.Ok((await svc.ListDistrictsAsync(provinceId, q, active)).Select(v => new
    {
        v.District.Id, v.District.ProvinceId, provinceName = v.ProvinceName, v.District.Code,
        v.District.Name, v.District.Active, v.District.Remark, v.AgentCount
    })));

app.MapPost("/api/districts", async (DistrictReq r, IAgentService svc) =>
{
    var (ok, msg, id) = await svc.CreateDistrictAsync(r.ProvinceId, r.Code ?? "", r.Name ?? "", r.Remark, r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/districts/{id:int}", async (int id, DistrictReq r, IAgentService svc) =>
{
    var (ok, msg) = await svc.UpdateDistrictAsync(id, r.Name ?? "", r.Remark, r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/districts/{id:int}", async (int id, IAgentService svc) =>
{
    var (ok, msg) = await svc.DeleteDistrictAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Đại lý uỷ quyền (Mst_Agent) — thuộc 1 huyện của 1 tỉnh; tỉnh & huyện phải tồn tại & đang hoạt động.
app.MapGet("/api/agents", async (string? q, bool? active, IAgentService svc) =>
    Results.Ok((await svc.ListAgentsAsync(q, active)).Select(v => new
    {
        v.Agent.Id, v.Agent.Code, v.Agent.Name, v.Agent.ProvinceId, provinceName = v.ProvinceName,
        v.Agent.DistrictId, districtName = v.DistrictName, v.Agent.Address, v.Agent.Active
    })));

app.MapGet("/api/agents/{id:int}", async (int id, IAgentService svc) =>
{
    var v = await svc.GetAgentAsync(id);
    if (v == null) return Results.NotFound(new { error = "Không tìm thấy đại lý uỷ quyền." });
    return Results.Ok(new
    {
        v.Agent.Id, v.Agent.Code, v.Agent.Name, v.Agent.ProvinceId, provinceName = v.ProvinceName,
        v.Agent.DistrictId, districtName = v.DistrictName, v.Agent.Address, v.Agent.Active
    });
});

app.MapPost("/api/agents", async (AgentReq r, IAgentService svc) =>
{
    var (ok, msg, id) = await svc.CreateAgentAsync(r.Code ?? "", r.Name ?? "", r.ProvinceId, r.DistrictId, r.Address, r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/agents/{id:int}", async (int id, AgentReq r, IAgentService svc) =>
{
    var (ok, msg) = await svc.UpdateAgentAsync(id, r.Name ?? "", r.Address, r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/agents/{id:int}", async (int id, IAgentService svc) =>
{
    var (ok, msg) = await svc.DeleteAgentAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Danh mục Trang trại (nguồn gốc nông sản) — port từ Mst_Farm của InBrand.
app.MapGet("/api/farms", async (string? q, bool? active, IFarmService svc) =>
    Results.Ok((await svc.ListAsync(q, active)).Select(v => new
    {
        v.Farm.Id, v.Farm.Code, v.Farm.Name, v.Farm.FilePath, v.Farm.Active
    })));

app.MapGet("/api/farms/{id:int}", async (int id, IFarmService svc) =>
{
    var f = await svc.GetAsync(id);
    if (f == null) return Results.NotFound(new { error = "Không tìm thấy trang trại." });
    return Results.Ok(new { f.Id, f.Code, f.Name, f.FilePath, f.Active });
});

app.MapPost("/api/farms", async (FarmReq r, IFarmService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.Code ?? "", r.Name ?? "", r.FilePath, r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/farms/{id:int}", async (int id, FarmReq r, IFarmService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.Name ?? "", r.FilePath, r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/farms/{id:int}", async (int id, IFarmService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Danh mục Khu vực kho / Kệ hàng (master) — port từ Mst_InventoryBlock của InBrand.
// Khoá ghép (InvBlockCode, ShelfCode); kệ gắn 1 kho (ShelfCode = InvCode) phải tồn tại & đang hoạt động.
app.MapGet("/api/inventory-blocks", async (string? q, bool? active, IInventoryBlockService svc) =>
    Results.Ok((await svc.ListAsync(q, active)).Select(v => new
    {
        v.Block.Id, v.Block.Code, v.Block.ShelfCode, shelfName = v.ShelfName, v.Block.Description,
        v.Block.Length, v.Block.Width, v.Block.Height, v.Block.Remark, v.Block.Active
    })));

app.MapGet("/api/inventory-blocks/{id:int}", async (int id, IInventoryBlockService svc) =>
{
    var v = await svc.GetAsync(id);
    if (v == null) return Results.NotFound(new { error = "Không tìm thấy khu vực kho." });
    return Results.Ok(new
    {
        v.Block.Id, v.Block.Code, v.Block.ShelfCode, shelfName = v.ShelfName, v.Block.Description,
        v.Block.Length, v.Block.Width, v.Block.Height, v.Block.Remark, v.Block.Active
    });
});

app.MapPost("/api/inventory-blocks", async (InventoryBlockReq r, IInventoryBlockService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.Code ?? "", r.ShelfCode ?? "", r.Description,
        r.Length, r.Width, r.Height, r.Remark, r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/inventory-blocks/{id:int}", async (int id, InventoryBlockReq r, IInventoryBlockService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.Description, r.Length, r.Width, r.Height, r.Remark, r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/inventory-blocks/{id:int}", async (int id, IInventoryBlockService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Đơn vị quy đổi sản phẩm (UOM) — port từ Part_UOM của InBrand.
// Quy đổi 1 đơn vị tính của sản phẩm về đơn vị chuẩn, kèm hệ số + kích thước/khối lượng đóng gói.
app.MapGet("/api/part-uoms", async (string? q, bool? active, IPartUomService svc) =>
    Results.Ok((await svc.ListAsync(q, active)).Select(v => new
    {
        v.Uom.Id, v.Uom.ProductId, productCode = v.ProductCode, productName = v.ProductName,
        v.Uom.UnitCode, v.Uom.StdUnitCode, v.Uom.Qty, v.Uom.Length, v.Uom.Width, v.Uom.Height,
        v.Uom.Volume, v.Uom.Weight, v.Uom.Active
    })));

app.MapGet("/api/part-uoms/{id:int}", async (int id, IPartUomService svc) =>
{
    var v = await svc.GetAsync(id);
    if (v == null) return Results.NotFound(new { error = "Không tìm thấy đơn vị quy đổi." });
    return Results.Ok(new
    {
        v.Uom.Id, v.Uom.ProductId, productCode = v.ProductCode, productName = v.ProductName,
        v.Uom.UnitCode, v.Uom.StdUnitCode, v.Uom.Qty, v.Uom.Length, v.Uom.Width, v.Uom.Height,
        v.Uom.Volume, v.Uom.Weight, v.Uom.Active
    });
});

app.MapPost("/api/part-uoms", async (PartUomReq r, IPartUomService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.ProductId, r.UnitCode ?? "", r.StdUnitCode ?? "",
        r.Qty, r.Length, r.Width, r.Height, r.Volume, r.Weight, r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/part-uoms/{id:int}", async (int id, PartUomUpdateReq r, IPartUomService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.Qty, r.Length, r.Width, r.Height, r.Volume, r.Weight, r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/part-uoms/{id:int}", async (int id, IPartUomService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Sản phẩm thay thế (Part_PartAlter) — port từ Part_PartAlter của InBrand.
// Khai báo 1 sản phẩm có thể thay thế bằng 1 sản phẩm khác, kèm thứ tự ưu tiên (không trùng trong cùng sản phẩm gốc).
app.MapGet("/api/part-alters", async (string? q, bool? active, IPartAlterService svc) =>
    Results.Ok((await svc.ListAsync(q, active)).Select(v => new
    {
        v.Alter.Id, v.Alter.ProductId, productCode = v.ProductCode, productName = v.ProductName,
        v.Alter.AlterProductId, alterProductCode = v.AlterProductCode, alterProductName = v.AlterProductName,
        v.Alter.Seq, v.Alter.Active
    })));

app.MapGet("/api/part-alters/{id:int}", async (int id, IPartAlterService svc) =>
{
    var v = await svc.GetAsync(id);
    if (v == null) return Results.NotFound(new { error = "Không tìm thấy sản phẩm thay thế." });
    return Results.Ok(new
    {
        v.Alter.Id, v.Alter.ProductId, productCode = v.ProductCode, productName = v.ProductName,
        v.Alter.AlterProductId, alterProductCode = v.AlterProductCode, alterProductName = v.AlterProductName,
        v.Alter.Seq, v.Alter.Active
    });
});

app.MapPost("/api/part-alters", async (PartAlterReq r, IPartAlterService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.ProductId, r.AlterProductId, r.Seq, r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/part-alters/{id:int}", async (int id, PartAlterUpdateReq r, IPartAlterService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.Seq, r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/part-alters/{id:int}", async (int id, IPartAlterService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Loại xuất kho (Mst_InventoryOutType) — port từ Mst_InventoryOutType của InBrand.
// Phân loại mục đích/loại hình xuất kho; mã duy nhất theo tenant, tên bắt buộc, cờ thống kê.
app.MapGet("/api/inventory-out-types", async (string? q, bool? active, IInventoryOutTypeService svc) =>
    Results.Ok((await svc.ListAsync(q, active)).Select(t => new
    {
        t.Id, t.Code, t.Name, t.Statistic, t.Active
    })));

app.MapGet("/api/inventory-out-types/{id:int}", async (int id, IInventoryOutTypeService svc) =>
{
    var t = await svc.GetAsync(id);
    if (t == null) return Results.NotFound(new { error = "Không tìm thấy loại xuất kho." });
    return Results.Ok(new { t.Id, t.Code, t.Name, t.Statistic, t.Active });
});

app.MapPost("/api/inventory-out-types", async (InventoryOutTypeReq r, IInventoryOutTypeService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.Code, r.Name, r.Statistic, r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/inventory-out-types/{id:int}", async (int id, InventoryOutTypeUpdateReq r, IInventoryOutTypeService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.Name, r.Statistic, r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/inventory-out-types/{id:int}", async (int id, IInventoryOutTypeService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Loại nhập kho (Mst_InvInType) — port từ Mst_InvInType của InBrand.
// Phân loại mục đích/loại hình nhập kho; mã duy nhất theo tenant, tên bắt buộc.
app.MapGet("/api/inventory-in-types", async (string? q, bool? active, IInventoryInTypeService svc) =>
    Results.Ok((await svc.ListAsync(q, active)).Select(t => new
    {
        t.Id, t.Code, t.Name, t.Active
    })));

app.MapGet("/api/inventory-in-types/{id:int}", async (int id, IInventoryInTypeService svc) =>
{
    var t = await svc.GetAsync(id);
    if (t == null) return Results.NotFound(new { error = "Không tìm thấy loại nhập kho." });
    return Results.Ok(new { t.Id, t.Code, t.Name, t.Active });
});

app.MapPost("/api/inventory-in-types", async (InventoryInTypeReq r, IInventoryInTypeService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.Code, r.Name, r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/inventory-in-types/{id:int}", async (int id, InventoryInTypeUpdateReq r, IInventoryInTypeService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.Name, r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/inventory-in-types/{id:int}", async (int id, IInventoryInTypeService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

// Loại nhập kho khô (Mst_InventoryInDryType) — port từ Mst_InventoryInDryType của InBrand.
// Phân loại lô nguyên liệu nhập kho theo dạng khô; mã duy nhất theo tenant, tên bắt buộc.
app.MapGet("/api/inventory-in-dry-types", async (string? q, bool? active, IInventoryInDryTypeService svc) =>
    Results.Ok((await svc.ListAsync(q, active)).Select(t => new
    {
        t.Id, t.Code, t.Name, t.Active
    })));

app.MapGet("/api/inventory-in-dry-types/{id:int}", async (int id, IInventoryInDryTypeService svc) =>
{
    var t = await svc.GetAsync(id);
    if (t == null) return Results.NotFound(new { error = "Không tìm thấy loại nhập kho khô." });
    return Results.Ok(new { t.Id, t.Code, t.Name, t.Active });
});

app.MapPost("/api/inventory-in-dry-types", async (InventoryInDryTypeReq r, IInventoryInDryTypeService svc) =>
{
    var (ok, msg, id) = await svc.CreateAsync(r.Code, r.Name, r.Active);
    return ok ? Results.Ok(new { id }) : Results.BadRequest(new { error = msg });
});

app.MapPut("/api/inventory-in-dry-types/{id:int}", async (int id, InventoryInDryTypeUpdateReq r, IInventoryInDryTypeService svc) =>
{
    var (ok, msg) = await svc.UpdateAsync(id, r.Name, r.Active);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapDelete("/api/inventory-in-dry-types/{id:int}", async (int id, IInventoryInDryTypeService svc) =>
{
    var (ok, msg) = await svc.DeleteAsync(id);
    return ok ? Results.Ok(new { ok }) : Results.BadRequest(new { error = msg });
});

app.MapPost("/api/orgs/register", async (RegisterOrgDto dto, AppDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(dto.Name)) return Results.BadRequest(new { error = "Cần Name." });
    var org = new Org { Name = dto.Name.Trim(), ApiKey = "origin_" + Guid.NewGuid().ToString("N") };
    db.Orgs.Add(org); await db.SaveChangesAsync();
    return Results.Ok(new { orgId = org.Id, apiKey = org.ApiKey });
});

// Import địa điểm GLN thật từ Mst_Dealer (dedupe theo Code)
app.MapPost("/api/import/glns", async (List<ImportGlnDto> rows, AppDbContext db, ITenantContext tc) =>
{
    if (rows == null || rows.Count == 0) return Results.BadRequest(new { error = "Không có dữ liệu." });
    int added = 0, skipped = 0;
    var orgId = tc.OrgId;
    var existCodes = db.Glns.Where(g => g.OrgId == orgId).Select(g => g.Code).ToHashSet();
    foreach (var row in rows)
    {
        if (string.IsNullOrWhiteSpace(row.Code)) { skipped++; continue; }
        if (existCodes.Contains(row.Code.Trim())) { skipped++; continue; }
        db.Glns.Add(new Gln { OrgId = orgId, Code = row.Code.Trim(), Name = row.Name?.Trim() ?? row.Code.Trim(), Type = GlnType.Store, Address = row.Address });
        existCodes.Add(row.Code.Trim()); added++;
    }
    await db.SaveChangesAsync();
    return Results.Ok(new { added, skipped, total = added + skipped });
});

// Import sản phẩm truy xuất từ Mst_CarModel (dedupe theo Code)
app.MapPost("/api/import/products", async (List<ImportOriginProdDto> rows, AppDbContext db, ITenantContext tc) =>
{
    if (rows == null || rows.Count == 0) return Results.BadRequest(new { error = "Không có dữ liệu." });
    int added = 0, skipped = 0;
    var orgId = tc.OrgId;
    var existCodes = db.Products.Where(p => p.OrgId == orgId).Select(p => p.Code).ToHashSet();
    foreach (var row in rows)
    {
        if (string.IsNullOrWhiteSpace(row.Code)) { skipped++; continue; }
        if (existCodes.Contains(row.Code.Trim())) { skipped++; continue; }
        db.Products.Add(new Product { OrgId = orgId, Code = row.Code.Trim(), Name = row.Name?.Trim() ?? row.Code.Trim(), Unit = row.Unit });
        existCodes.Add(row.Code.Trim()); added++;
    }
    await db.SaveChangesAsync();
    return Results.Ok(new { added, skipped, total = added + skipped });
});

// Import lô hàng thật từ Car_VIN (dedupe theo Code, lookup Product+GLN theo code)
app.MapPost("/api/import/lots", async (List<ImportLotDto> rows, AppDbContext db, ITenantContext tc) =>
{
    if (rows == null || rows.Count == 0) return Results.BadRequest(new { error = "Không có dữ liệu." });
    int added = 0, skipped = 0;
    var orgId = tc.OrgId;
    var existCodes = db.Lots.Where(l => l.OrgId == orgId).Select(l => l.Code).ToHashSet();
    foreach (var row in rows)
    {
        if (string.IsNullOrWhiteSpace(row.Code)) { skipped++; continue; }
        var code = row.Code.Trim();
        if (existCodes.Contains(code)) { skipped++; continue; }
        int? prodId = null; string prodName = row.ProductName ?? code;
        if (!string.IsNullOrWhiteSpace(row.ProductCode))
        {
            var prod = db.Products.FirstOrDefault(p => p.OrgId == orgId && p.Code == row.ProductCode.Trim());
            if (prod != null) { prodId = prod.Id; prodName = prod.Name; }
        }
        int? glnId = null;
        if (!string.IsNullOrWhiteSpace(row.GlnCode))
        {
            var gln = db.Glns.FirstOrDefault(g => g.OrgId == orgId && g.Code == row.GlnCode.Trim());
            glnId = gln?.Id;
        }
        db.Lots.Add(new Lot { OrgId = orgId, Code = code, ProductId = prodId, ProductName = prodName, OriginGlnId = glnId, Quantity = 1, Unit = "chiếc", Status = LotStatus.Shipped });
        existCodes.Add(code); added++;
    }
    await db.SaveChangesAsync();
    return Results.Ok(new { added, skipped, total = added + skipped });
});

app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.Run();

record RegisterOrgDto(string Name);
record BrandReq(string? Code, string? Name, bool Active = true);
record WarrantyTypeReq(string? Code, string? Name, string? Remark, bool Active = true);
record WarrantyAssignReq(int ProductId, int? WarrantyTypeId);
record MaterialTypeReq(string? Code, string? Name, bool Active = true);
record MaterialTypeAssignReq(int ProductId, int? MaterialTypeId);
record PartTypeReq(string? Code, string? Name, bool Active = true);
record PartTypeAssignReq(int ProductId, int? PartTypeId);
record PartUnitReq(string? Code, string? Name, bool IsStandard = false, bool Active = true);
record SupplierReq(string? Code, string? Name, bool Active = true);
record ColorReq(string? Code, string? Name, string? NameVn, bool Active = true);
record ColorMapReq(int ProductId, int ColorId, bool IsDefault = false);
record ColorMapDefaultReq(bool IsDefault);
record VerifyReq(string? Serial, string? Pin);
record ActivateReq(string? Serial, string? Pin, string? CustomerName, string? Phone, string? Address);
record UnitReq(string? Serial, string? Pin, int? ProductId, int? BrandId, string? LotCode, string? Origin, int WarrantyMonths = 12);
record VerifyBatchReq(string? ProductName, string? RefNo, string? RefNoSys, string? TransportType, string? PlateNo, string? ReceivePlace, string? InvOutType, int QtyPlan);
record ScanReq(string? IdNo, string? Pin, string? BoxNo, string? CustomerName);
record BoxReq(string? Code, string? SecretNo, string? Remark);
record PackSerialReq(string? SerialNo);
record CanReq(string? Code, string? SecretNo, string? Remark);
record PackBoxReq(string? BoxCode);
record ImportGlnDto(string? Code, string? Name, string? Address);
record ImportOriginProdDto(string? Code, string? Name, string? Unit);
record ImportLotDto(string? Code, string? ProductCode, string? ProductName, string? GlnCode);
record SearchLogReq(string? SearchCode, SearchType Type, bool Found, string? UserCode, string? VisitId);
record BomTypeReq(string? Code, string? Description, bool Active = true);
record BomLineReq(int ComponentProductId, decimal Qty, string? Unit);
record BomReq(string? Code, int ParentProductId, int BomTypeId, bool IsDefault, string? Remark, List<BomLineReq>? Lines);
record BomUpdateReq(bool IsDefault, string? Remark);
record DealerTypeReq(string? Code, string? Name, bool Active = true);
record DealerReq(string? Code, string? Name, int? ParentId, int? DealerTypeId, string? InvCode, string? MaterialTypeCode, string? SkycicSiteID, string? Remark, bool Active = true);
record TraceCteReq(string? Code, string? Name, string? ApiLink);
record TraceKdeReq(string? Code, string? Name, string? DataType, string? RefNoList, bool FlagList = false, bool FlagQuery = false);
record TraceCteKdeReq(string? CteCode, string? KdeCode, string? ApiLink, bool FlagOsOrgView = false, bool FlagKey = false);
record TraceTemplateReq(string? Code, string? Name, string? Remark, List<TraceCteReq>? Ctes, List<TraceKdeReq>? Kdes, List<TraceCteKdeReq>? CteKdes);
record InventoryTypeReq(string? Code, string? Name, bool Active = true);
record InventoryLevelTypeReq(string? Code, string? Name, bool Active = true);
record InventoryReq(string? Code, string? Name, int? ParentId, int? TypeId, int? LevelTypeId, string? Address, string? ContactName, string? ContactPhone, string? ContactEmail, string? Remark, bool Active = true);
record ProvinceReq(string? Code, string? Name, string? Remark, bool Active = true);
record DistrictReq(int ProvinceId, string? Code, string? Name, string? Remark, bool Active = true);
record AgentReq(string? Code, string? Name, int ProvinceId, int DistrictId, string? Address, bool Active = true);
record FarmReq(string? Code, string? Name, string? FilePath, bool Active = true);
record InventoryBlockReq(string? Code, string? ShelfCode, string? Description, double Length, double Width, double Height, string? Remark, bool Active = true);
record PartUomReq(int ProductId, string? UnitCode, string? StdUnitCode, double Qty, double Length, double Width, double Height, double Volume, double Weight, bool Active = true);
record PartUomUpdateReq(double Qty, double Length, double Width, double Height, double Volume, double Weight, bool Active = true);
record PartAlterReq(int ProductId, int AlterProductId, int Seq, bool Active = true);
record PartAlterUpdateReq(int Seq, bool Active = true);
record InventoryOutTypeReq(string? Code, string? Name, bool Statistic = true, bool Active = true);
record InventoryOutTypeUpdateReq(string? Name, bool Statistic = true, bool Active = true);
record InventoryInTypeReq(string? Code, string? Name, bool Active = true);
record InventoryInTypeUpdateReq(string? Name, bool Active = true);
record InventoryInDryTypeReq(string? Code, string? Name, bool Active = true);
record InventoryInDryTypeUpdateReq(string? Name, bool Active = true);
