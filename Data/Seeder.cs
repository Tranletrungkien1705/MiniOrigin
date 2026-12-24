using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Models;
using MiniOrigin.Services;

namespace MiniOrigin.Data;

public static class Seeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        await VinaCore.Data.VinaEfSchemaHealer.EnsureSchemaAsync(db);
        await MigrateSqliteAutoAsync(db);
        await MigratePostgresAsync(db);
        if (!await db.Orgs.AnyAsync(o => o.Id == TenantContext.DefaultOrgId))
        {
            db.Orgs.Add(new Org
            {
                Id = TenantContext.DefaultOrgId,
                Code = "VNC-ORIGIN",
                Name = "Demo Nguồn gốc",
                TaxCode = "0108998877",
                ExporterRegNo = "VN-ECOSYS-010899",
                DefaultCurrency = "USD",
                ApiKey = TenantContext.SeedKey(TenantContext.DefaultApiKey),
                IsActive = true
            });
            await db.SaveChangesAsync();
        }
        else
        {
            var defOrg = await db.Orgs.FirstAsync(o => o.Id == TenantContext.DefaultOrgId);
            if (string.IsNullOrWhiteSpace(defOrg.Code))
            {
                defOrg.Code = "VNC-ORIGIN";
                defOrg.TaxCode ??= "0108998877";
                defOrg.ExporterRegNo ??= "VN-ECOSYS-010899";
                await db.SaveChangesAsync();
            }
        }

        if (!await db.Ctes.AnyAsync())
        {
            var harvest = new Cte { Code = "HARVEST", Name = "Thu hoạch", Icon = "bi-tree", Ordinal = 1, BizStepUri = "urn:epcglobal:cbv:bizstep:commissioning", IsSystemDefault = true };
            var process = new Cte { Code = "PROCESS", Name = "Chế biến", Icon = "bi-gear-wide-connected", Ordinal = 2, BizStepUri = "urn:epcglobal:cbv:bizstep:commissioning", IsSystemDefault = true };
            var pack = new Cte { Code = "PACK", Name = "Đóng gói", Icon = "bi-box-seam", Ordinal = 3, BizStepUri = "urn:epcglobal:cbv:bizstep:packing", IsSystemDefault = true };
            var ship = new Cte { Code = "SHIP", Name = "Vận chuyển", Icon = "bi-truck", Ordinal = 4, BizStepUri = "urn:epcglobal:cbv:bizstep:shipping", IsSystemDefault = true };
            db.Ctes.AddRange(harvest, process, pack, ship); await db.SaveChangesAsync();
            db.Kdes.AddRange(
                new KdeDef { CteId = harvest.Id, Key = "field", Label = "Thửa ruộng", Ordinal = 1, Required = true },
                new KdeDef { CteId = harvest.Id, Key = "method", Label = "Phương thức", Ordinal = 2 },
                new KdeDef { CteId = process.Id, Key = "temperature", Label = "Nhiệt độ", DataType = "number", Unit = "°C", Ordinal = 1 },
                new KdeDef { CteId = process.Id, Key = "line", Label = "Dây chuyền", Ordinal = 2 },
                new KdeDef { CteId = pack.Id, Key = "packsize", Label = "Quy cách", DataType = "number", Unit = "kg", Ordinal = 1 },
                new KdeDef { CteId = ship.Id, Key = "vehicle", Label = "Biển số xe", Ordinal = 1 },
                new KdeDef { CteId = ship.Id, Key = "temp", Label = "Nhiệt độ thùng", DataType = "number", Unit = "°C", Ordinal = 2 });
            await db.SaveChangesAsync();

            var farm = new Gln { Code = "8930000000001", Name = "Trang trại Đồng Tháp", Type = GlnType.Farm, CountryCode = "VN", ProvinceCity = "Đồng Tháp", Address = "Đồng Tháp", Latitude = 10.4938, Longitude = 105.6882, CertStandard = "VietGAP" };
            var factory = new Gln { Code = "8930000000002", Name = "Nhà máy xay Cần Thơ", Type = GlnType.Factory, CountryCode = "VN", ProvinceCity = "Cần Thơ", Address = "Cần Thơ", Latitude = 10.0452, Longitude = 105.7469, CertStandard = "ISO 22000" };
            var wh = new Gln { Code = "8930000000003", Name = "Kho phân phối HCM", Type = GlnType.Warehouse, CountryCode = "VN", ProvinceCity = "TP.HCM", Address = "TP.HCM", Latitude = 10.8231, Longitude = 106.6297 };
            var store = new Gln { Code = "8930000000004", Name = "Siêu thị Nông sản Xanh", Type = GlnType.Store, CountryCode = "VN", ProvinceCity = "TP.HCM", Address = "Quận 1, TP.HCM" };
            db.Glns.AddRange(farm, factory, wh, store); await db.SaveChangesAsync();

            var raw = new Lot { Code = "LUA-DT-2026-001", ProductName = "Lúa tươi ST25", HsCode = "1006.10.90", Unit = "kg", Quantity = 5000, FobUnitValue = 0.45m, OriginGlnId = farm.Id, Status = LotStatus.Shipped };
            db.Lots.Add(raw); await db.SaveChangesAsync();
            db.Events.AddRange(
                Ev(raw.Id, harvest, farm, DateTime.Today.AddDays(-30), "Nguyễn Văn Nông", "Commissioning", new() { ["field"] = "Thửa A3", ["method"] = "Hữu cơ" }, 1),
                Ev(raw.Id, ship, farm, DateTime.Today.AddDays(-28), "HTX Đồng Tháp", "Shipping", new() { ["vehicle"] = "66C-123.45" }, 2));
            await db.SaveChangesAsync();

            var fin = new Lot { Code = "GAO-ST25-2026-A", ProductName = "Gạo ST25 túi 5kg", HsCode = "1006.30.99", Unit = "túi", Quantity = 900, FobUnitValue = 6.20m, OriginGlnId = factory.Id, Status = LotStatus.Sold };
            db.Lots.Add(fin); await db.SaveChangesAsync();
            db.LotLinks.Add(new LotLink { ChildLotId = fin.Id, ParentLotId = raw.Id, Quantity = 5000, YieldPct = 90m });
            db.Events.AddRange(
                Ev(fin.Id, process, factory, DateTime.Today.AddDays(-27), "QC Cần Thơ", "Commissioning", new() { ["temperature"] = "25", ["line"] = "DC-02" }, 1),
                Ev(fin.Id, pack, factory, DateTime.Today.AddDays(-26), "Tổ đóng gói", "Packing", new() { ["packsize"] = "5" }, 2),
                Ev(fin.Id, ship, wh, DateTime.Today.AddDays(-20), "Logistics", "Shipping", new() { ["vehicle"] = "51C-678.90", ["temp"] = "28" }, 3));

            var coffee = new Lot { Code = "CAFE-DL-2026-002", ProductName = "Cà phê Arabica Cầu Đất", HsCode = "0901.11.10", Unit = "kg", Quantity = 1200, FobUnitValue = 5.80m, OriginGlnId = farm.Id, Status = LotStatus.Open };
            db.Lots.Add(coffee); await db.SaveChangesAsync();
            db.Events.Add(Ev(coffee.Id, harvest, farm, DateTime.Today.AddDays(-5), "Trần Minh Tuấn", "Commissioning", new() { ["field"] = "Đồi B2", ["method"] = "Hái chín 100%" }, 1));
            await db.SaveChangesAsync();
        }

        await SeedRichEnterpriseDataAsync(db);
    }

    public static async Task SeedRichEnterpriseDataAsync(AppDbContext db)
    {
        var orgId = TenantContext.DefaultOrgId;

        var glnSpecs = new (string Code, string Name, GlnType Type, string Country, string Province, string Address, double? Lat, double? Lng, string? Std)[]
        {
            ("6901000000001", "Xưởng Thâm Quyến — Chiếu sáng & Desk Setup", GlnType.Factory, "CN", "Thâm Quyến", "Khu CN Bảo An, Thâm Quyến, Quảng Đông", 22.5533, 113.8840, "ISO 9001"),
            ("6901000000002", "Xưởng Ninh Ba — Linh kiện Hub USB-C & Arm", GlnType.Factory, "CN", "Ninh Ba", "Khu chế xuất Bắc Luân, Ninh Ba, Chiết Giang", 29.8990, 121.8440, "CE/RoHS"),
            ("8936000000101", "Cửa khẩu Quốc tế Hữu Nghị", GlnType.CustomsGate, "VN", "Lạng Sơn", "Cao Lộc, Lạng Sơn, Việt Nam", 21.9739, 106.7103, "VNACCS"),
            ("8936000000102", "Cảng Cát Lái — Terminal B", GlnType.Port, "VN", "TP.HCM", "TP. Thủ Đức, TP. Hồ Chí Minh", 10.7611, 106.7878, "ISPS"),
            ("8936000000201", "Kho Thủ Đức — Trung tâm Fulfillment Miền Nam", GlnType.Warehouse, "VN", "TP.HCM", "Khu Công nghệ cao, TP. Thủ Đức, TP.HCM", 10.8412, 106.8099, "GS1-WMS"),
            ("8936000000202", "Kho Long Biên — Trung tâm Fulfillment Miền Bắc", GlnType.Warehouse, "VN", "Hà Nội", "KCN Sài Đồng B, Long Biên, Hà Nội", 21.0365, 105.9102, "GS1-WMS"),
            ("8936000000301", "Xưởng Dịch vụ & Showroom Giải Phóng", GlnType.Store, "VN", "Hà Nội", "Km8 Giải Phóng, Hoàng Mai, Hà Nội", 20.9712, 105.8415, "3S-Auto")
        };

        var glnMap = (await db.Glns.IgnoreQueryFilters().Where(g => g.OrgId == orgId).ToListAsync())
            .GroupBy(g => g.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var glnAdded = false;
        foreach (var (code, name, type, ctry, prov, addr, lat, lng, std) in glnSpecs)
        {
            if (!glnMap.TryGetValue(code, out var existingGln))
            {
                var g = new Gln { OrgId = orgId, Code = code, Name = name, Type = type, CountryCode = ctry, ProvinceCity = prov, Address = addr, Latitude = lat, Longitude = lng, CertStandard = std };
                db.Glns.Add(g);
                glnMap[code] = g;
                glnAdded = true;
            }
            else if (string.IsNullOrWhiteSpace(existingGln.ProvinceCity))
            {
                existingGln.CountryCode = ctry;
                existingGln.ProvinceCity = prov;
                existingGln.Latitude = lat;
                existingGln.Longitude = lng;
                existingGln.CertStandard = std;
                glnAdded = true;
            }
        }
        if (glnAdded) await db.SaveChangesAsync();

        var cteSpecs = new (string Code, string Name, string Icon, int Ordinal, string BizStep, (string Key, string Label, string? Unit)[] Kdes)[]
        {
            ("FACTORY_OUT", "Xuất xưởng", "bi-building-check", 5, "Commissioning", new (string, string, string?)[] { ("batch_qc", "Phiếu xuất xưởng", null), ("inspector", "KCS nhà máy", null) }),
            ("CO_FORM_E", "C/O Form E", "bi-file-earmark-check", 6, "Customs", new (string, string, string?)[] { ("co_number", "Số chứng nhận C/O", null), ("hs_code", "Mã HS Code", null) }),
            ("VNACCS", "Thông quan VNACCS", "bi-shield-check", 7, "Customs", new (string, string, string?)[] { ("decl_no", "Số tờ khai hải quan", null), ("tax_rate", "Thuế suất NK", "%") }),
            ("QC_CHECK", "Kiểm định QC", "bi-clipboard2-check", 8, "Inspecting", new (string, string, string?)[] { ("pass_rate", "Tỷ lệ đạt QC", "%"), ("standard", "Tiêu chuẩn", null) }),
            ("WAREHOUSE_IN", "Nhập kho VN", "bi-box-arrow-in-down", 9, "Receiving", new (string, string, string?)[] { ("zone", "Khu vực lưu kho", null), ("bin", "Vị trí kệ", null) })
        };

        var cteMap = (await db.Ctes.IgnoreQueryFilters().Where(c => c.OrgId == orgId).ToListAsync())
            .GroupBy(c => c.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var cteAdded = false;
        foreach (var (code, name, icon, ord, biz, _) in cteSpecs)
        {
            if (!cteMap.ContainsKey(code))
            {
                var c = new Cte { OrgId = orgId, Code = code, Name = name, Icon = icon, Ordinal = ord, BizStepUri = $"urn:epcglobal:cbv:bizstep:{biz.ToLowerInvariant()}", IsSystemDefault = true };
                db.Ctes.Add(c);
                cteMap[code] = c;
                cteAdded = true;
            }
        }
        if (cteAdded) await db.SaveChangesAsync();

        var existingKdes = (await db.Kdes.IgnoreQueryFilters().Where(k => k.OrgId == orgId).ToListAsync())
            .Select(k => $"{k.CteId}|{k.Key.ToUpperInvariant()}")
            .ToHashSet();

        var kdeAdded = false;
        foreach (var (code, _, _, _, _, kdes) in cteSpecs)
        {
            var cte = cteMap[code];
            var i = 1;
            foreach (var (key, label, unit) in kdes)
            {
                var k = $"{cte.Id}|{key.ToUpperInvariant()}";
                if (!existingKdes.Contains(k))
                {
                    db.Kdes.Add(new KdeDef { OrgId = orgId, CteId = cte.Id, Key = key, Label = label, Unit = unit, Ordinal = i });
                    existingKdes.Add(k);
                    kdeAdded = true;
                }
                i++;
            }
        }
        if (kdeAdded) await db.SaveChangesAsync();

        // Backfill FTA Agreements
        var ftaSpecs = new (string Code, string Name, string Form, decimal Rvc, decimal DeMinimis, int Months, string Members)[]
        {
            ("ACFTA", "Hiệp định Thương mại Hàng hóa ASEAN - Trung Quốc", "Form E", 40m, 10m, 12, "VN,CN,TH,MY,ID,SG,PH,KH,LA,MM,BN"),
            ("ATIGA", "Hiệp định Thương mại Hàng hóa ASEAN", "Form D", 40m, 10m, 12, "VN,TH,MY,ID,SG,PH,KH,LA,MM,BN"),
            ("AKFTA", "Hiệp định Thương mại Tự do ASEAN - Hàn Quốc", "Form AK", 40m, 10m, 12, "VN,KR,TH,MY,ID,SG,PH,KH,LA,MM,BN"),
            ("RCEP", "Hiệp định Đối tác Kinh tế Toàn diện Khu vực", "Form RCEP", 40m, 10m, 12, "VN,CN,JP,KR,AU,NZ,ASEAN"),
            ("EVFTA", "Hiệp định Thương mại Tự do Việt Nam - EU", "EUR.1 / REX", 45m, 10m, 12, "VN,EU-27"),
            ("VKFTA", "Hiệp định Thương mại Tự do Việt Nam - Hàn Quốc", "Form VK", 40m, 10m, 12, "VN,KR")
        };
        var ftaMap = (await db.FtaAgreements.IgnoreQueryFilters().Where(f => f.OrgId == orgId).ToListAsync())
            .ToDictionary(f => f.Code, StringComparer.OrdinalIgnoreCase);
        bool ftaAdded = false;
        foreach (var (code, name, form, rvc, dm, m, mem) in ftaSpecs)
        {
            if (!ftaMap.ContainsKey(code))
            {
                db.FtaAgreements.Add(new FtaAgreement { OrgId = orgId, Code = code, Name = name, CoFormName = form, DefaultRvcThresholdPct = rvc, DeMinimisPct = dm, CoValidityMonths = m, MemberCountries = mem });
                ftaAdded = true;
            }
        }
        if (ftaAdded) await db.SaveChangesAsync();

        // Backfill HS Codes + Multi-FTA Tariffs & Quota
        var hsSpecs = new (string Code, string Desc, decimal Mfn, decimal Fta, decimal Atiga, decimal Acfta, decimal Akfta, decimal Evfta, bool Quota, decimal QuotaVol, decimal QuotaUsed, string? Note, string Psr, decimal RvcMin)[]
        {
            ("9405.21.90", "Đèn điện LED gắn bàn/màn hình", 15m, 0m, 0m, 0m, 0m, 3.7m, false, 0m, 0m, "Kiểm tra hiệu suất năng lượng TCVN", "RVC(40%) or CTH", 40m),
            ("8517.62.49", "Thiết bị chuyển mạch / Hub USB-C truyền dữ liệu", 12m, 0m, 0m, 0m, 0m, 0m, false, 0m, 0m, "Hợp quy ICT Bộ TT&TT (nếu có RF)", "RVC(40%) or CTSH", 40m),
            ("9617.00.10", "Bình giữ nhiệt chân không inox", 25m, 0m, 0m, 0m, 0m, 5m, false, 0m, 0m, "ATTP tiếp xúc thực phẩm QCVN 12-3", "RVC(40%)", 40m),
            ("8708.30.90", "Bộ má phanh gốm & cụm phanh ô tô", 20m, 5m, 0m, 5m, 0m, 4.5m, false, 0m, 0m, "ECE-R90 / QCVN phụ tùng an toàn", "RVC(40%) or CTH", 40m),
            ("8421.23.19", "Bộ lọc dầu / lọc gió động cơ đốt trong", 15m, 0m, 0m, 0m, 0m, 2.5m, false, 0m, 0m, null, "RVC(40%)", 40m),
            ("0901.11.10", "Cà phê Arabica chưa rang, chưa khử caffeine", 15m, 0m, 0m, 0m, 0m, 0m, false, 0m, 0m, "Kiểm dịch thực vật + EUDR Geolocation", "WO (Xuất xứ thuần túy)", 40m),
            ("0810.90.92", "Thanh long tươi xuất khẩu", 20m, 0m, 0m, 0m, 5m, 0m, false, 0m, 0m, "Kiểm dịch thực vật GlobalGAP", "WO (Xuất xứ thuần túy)", 40m),
            ("7326.90.99", "Giá đỡ kim loại công thái học", 18m, 0m, 0m, 0m, 0m, 2.7m, true, 12000m, 7850m, "Theo dõi hạn ngạch thép gia công EU Safeguard", "RVC(40%) or CTH", 40m),
            ("8507.10.95", "Bình ắc quy chì-axit / AGM khởi động", 20m, 5m, 0m, 5m, 5m, 5m, false, 0m, 0m, "Hàng nguy hiểm UN2794 / MSDS", "RVC(40%)", 40m),
            ("1006.30.99", "Gạo thơm ST25 xát trắng đóng túi", 40m, 0m, 0m, 5m, 5m, 0m, true, 80000m, 54200m, "Hạn ngạch TRQ EU 80.000 tấn/năm (thuế 0%)", "WO (Xuất xứ thuần túy)", 40m)
        };
        var hsMap = (await db.HsCodes.IgnoreQueryFilters().Where(h => h.OrgId == orgId).ToListAsync())
            .ToDictionary(h => h.HsCode, StringComparer.OrdinalIgnoreCase);
        bool hsAdded = false;
        foreach (var (code, desc, mfn, fta, atiga, acfta, akfta, evfta, quota, qVol, qUsed, ctrlNote, psr, rvcMin) in hsSpecs)
        {
            if (!hsMap.TryGetValue(code, out var exHs))
            {
                var d = new string(code.Where(char.IsDigit).ToArray());
                db.HsCodes.Add(new HsCodeMaster
                {
                    OrgId = orgId, HsCode = code, DescriptionVi = desc, Chapter2 = d[..2], Heading4 = d[..4],
                    MfnTaxRatePct = mfn, FtaTaxRatePct = fta, AtigaTaxPct = atiga, AcftaTaxPct = acfta, AkftaTaxPct = akfta, EvftaTaxPct = evfta,
                    HasTariffQuota = quota, QuotaVolumeTon = qVol, QuotaUsedTon = qUsed, ImportControlNote = ctrlNote,
                    PsrRule = psr, RvcMinPct = rvcMin
                });
                hsAdded = true;
            }
            else if (exHs.EvftaTaxPct == 5m && evfta != 5m || exHs.ImportControlNote == null && ctrlNote != null || (quota && !exHs.HasTariffQuota))
            {
                exHs.AtigaTaxPct = atiga; exHs.AcftaTaxPct = acfta; exHs.AkftaTaxPct = akfta; exHs.EvftaTaxPct = evfta;
                exHs.HasTariffQuota = quota; exHs.QuotaVolumeTon = qVol; exHs.QuotaUsedTon = qUsed;
                exHs.ImportControlNote = ctrlNote;
                hsAdded = true;
            }
        }
        if (hsAdded) await db.SaveChangesAsync();

        // Backfill Products with HS, GTIN-14, FOB
        var prodSpecs = new (string Code, string Name, string Unit, string HsCode, string Cat, decimal Weight, decimal Yield, string Rule, decimal Fob)[]
        {
            ("SP-DEN-01", "Đèn treo màn hình LED Asymmetric Pro", "cái", "9405.21.90", "Điện tử", 0.55m, 98m, "RVC(40%)", 18.50m),
            ("SP-HUB-02", "Hub USB-C 8-in-1 Aluminum 4K60Hz", "cái", "8517.62.49", "Điện tử", 0.18m, 99m, "RVC(40%) or CTSH", 14.20m),
            ("SP-GIFT-03", "Bộ Quà tặng Doanh nghiệp B2B Tech Kit", "bộ", "9405.21.90", "Quà tặng B2B", 1.25m, 97m, "RVC(40%)", 42.00m),
            ("SP-PT-04", "Bộ Má phanh gốm chính hãng Hyundai Tucson/Creta", "bộ", "8708.30.90", "Phụ tùng Ô tô", 2.10m, 99m, "RVC(40%)", 34.00m),
            ("SP-PT-05", "Lọc gió động cơ & Lọc nhớt Hyundai SantaFe OEM", "cái", "8421.23.19", "Phụ tùng Ô tô", 0.45m, 99m, "RVC(40%)", 11.50m),
            ("SP-NS-06", "Cà phê Arabica Cầu Đất rang mộc xuất khẩu", "kg", "0901.11.10", "Nông sản", 1.00m, 82m, "WO", 6.80m),
            ("SP-NS-07", "Thanh long ruột đỏ Bình Thuận GlobalGAP", "kg", "0810.90.92", "Nông sản", 1.00m, 94m, "WO", 2.40m),
            ("SP-ARM-08", "Giá đỡ màn hình công thái học Dual Arm", "bộ", "7326.90.99", "Phụ kiện Setup", 3.40m, 98m, "RVC(40%)", 26.00m),
            ("SP-ACQ-09", "Bình ắc quy AGM 60Ah chính hãng nhập khẩu", "bình", "8507.10.95", "Phụ tùng Ô tô", 14.50m, 99m, "RVC(40%)", 68.00m),
            ("SP-BGN-10", "Bình giữ nhiệt khắc logo Quà tặng B2B 500ml", "cái", "9617.00.10", "Quà tặng B2B", 0.35m, 98m, "RVC(40%)", 7.50m)
        };

        var prodMap = (await db.Products.IgnoreQueryFilters().Where(p => p.OrgId == orgId).ToListAsync())
            .GroupBy(p => p.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var prodAdded = false;
        int gtinSeq = 1;
        foreach (var (code, name, unit, hs, cat, wt, yld, rule, fob) in prodSpecs)
        {
            var svgImg = BuildProductSvgDataUrl(code, name);
            if (!prodMap.TryGetValue(code, out var p))
            {
                p = new Product
                {
                    OrgId = orgId, Code = code, Name = name, Unit = unit,
                    Gtin14 = "0" + OriginService.ComputeGs1WithCheckDigit("893500" + gtinSeq.ToString("D6")),
                    HsCode = hs, Category = cat, NetWeightKg = wt, StandardYieldPct = yld, DefaultOriginRule = rule, FobUnitPrice = fob,
                    ImageUrl = svgImg
                };
                db.Products.Add(p);
                prodMap[code] = p;
                prodAdded = true;
            }
            else if (string.IsNullOrWhiteSpace(p.HsCode) || string.IsNullOrWhiteSpace(p.ImageUrl))
            {
                p.Gtin14 ??= "0" + OriginService.ComputeGs1WithCheckDigit("893500" + gtinSeq.ToString("D6"));
                if (string.IsNullOrWhiteSpace(p.HsCode))
                {
                    p.HsCode = hs; p.Category = cat; p.NetWeightKg = wt; p.StandardYieldPct = yld; p.DefaultOriginRule = rule; p.FobUnitPrice = fob;
                }
                p.ImageUrl ??= svgImg;
                prodAdded = true;
            }
            gtinSeq++;
        }
        if (prodAdded) await db.SaveChangesAsync();

        static string BuildProductSvgDataUrl(string code, string name)
        {
            var c = System.Security.SecurityElement.Escape(code.Length > 12 ? code[..12] : code) ?? "SP";
            var n = System.Security.SecurityElement.Escape(name.Length > 22 ? name[..22] : name) ?? "GS1";
            var svg = $"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 160 100'><defs><linearGradient id='g' x1='0' y1='0' x2='1' y2='1'><stop offset='0%' stop-color='#ecfdf5'/><stop offset='100%' stop-color='#a7f3d0'/></linearGradient></defs><rect width='160' height='100' rx='12' fill='url(#g)' stroke='#065f46' stroke-opacity='0.35'/><text x='14' y='40' font-family='Segoe UI,Arial,sans-serif' font-size='15' font-weight='800' fill='#065f46'>{c}</text><text x='14' y='64' font-family='Segoe UI,Arial,sans-serif' font-size='10.5' font-weight='600' fill='#1e293b'>{n}</text></svg>";
            return "data:image/svg+xml;utf8," + Uri.EscapeDataString(svg);
        }

        // Backfill BOM items for key products (idempotent per product)
        var existingBomProdIds = (await db.BomItems.IgnoreQueryFilters().Where(b => b.OrgId == orgId).Select(b => b.ProductId).Distinct().ToListAsync()).ToHashSet();
        var bomSeeds = new List<ProductBomItem>();
        if (prodMap.TryGetValue("SP-GIFT-03", out var giftProd) && !existingBomProdIds.Contains(giftProd.Id))
        {
            bomSeeds.AddRange([
                new ProductBomItem { OrgId = orgId, ProductId = giftProd.Id, ComponentName = "Đèn LED Asymmetric (Nội địa hóa/Form E)", ComponentHsCode = "9405.21.90", OriginCountryCode = "VN", IsOriginating = true, QtyPerUnit = 1, UnitCost = 14.00m },
                new ProductBomItem { OrgId = orgId, ProductId = giftProd.Id, ComponentName = "Hộp cứng nam châm & Khắc UV (VN)", ComponentHsCode = "4819.10.00", OriginCountryCode = "VN", IsOriginating = true, QtyPerUnit = 1, UnitCost = 4.50m },
                new ProductBomItem { OrgId = orgId, ProductId = giftProd.Id, ComponentName = "Chipset Controller Hub USB-C (Ngoài khối)", ComponentHsCode = "8542.31.00", OriginCountryCode = "TW", IsOriginating = false, QtyPerUnit = 1, UnitCost = 11.20m },
                new ProductBomItem { OrgId = orgId, ProductId = giftProd.Id, ComponentName = "Phôi bình Inox 304 (CN Form E)", ComponentHsCode = "9617.00.10", OriginCountryCode = "CN", IsOriginating = false, QtyPerUnit = 1, UnitCost = 5.30m }
            ]);
        }
        if (prodMap.TryGetValue("SP-DEN-01", out var denProd) && !existingBomProdIds.Contains(denProd.Id))
        {
            bomSeeds.AddRange([
                new ProductBomItem { OrgId = orgId, ProductId = denProd.Id, ComponentName = "Thanh nhôm tản nhiệt ép đùn (VN)", ComponentHsCode = "7604.29.10", OriginCountryCode = "VN", IsOriginating = true, QtyPerUnit = 1, UnitCost = 6.20m },
                new ProductBomItem { OrgId = orgId, ProductId = denProd.Id, ComponentName = "Mảng LED Driver IC (CN - Cộng gộp Form E)", ComponentHsCode = "8541.41.00", OriginCountryCode = "CN", IsOriginating = false, QtyPerUnit = 1, UnitCost = 4.80m },
                new ProductBomItem { OrgId = orgId, ProductId = denProd.Id, ComponentName = "Kẹp màn hình & Cáp USB-C (VN)", ComponentHsCode = "8544.42.90", OriginCountryCode = "VN", IsOriginating = true, QtyPerUnit = 1, UnitCost = 2.90m }
            ]);
        }
        if (prodMap.TryGetValue("SP-PT-04", out var ptProd) && !existingBomProdIds.Contains(ptProd.Id))
        {
            bomSeeds.AddRange([
                new ProductBomItem { OrgId = orgId, ProductId = ptProd.Id, ComponentName = "Má phanh composite gốm ép nóng (KR - Form AK)", ComponentHsCode = "6813.81.00", OriginCountryCode = "KR", IsOriginating = false, QtyPerUnit = 1, UnitCost = 11.00m },
                new ProductBomItem { OrgId = orgId, ProductId = ptProd.Id, ComponentName = "Xương thép dập khuôn & Sơn tĩnh điện (VN)", ComponentHsCode = "7326.90.99", OriginCountryCode = "VN", IsOriginating = true, QtyPerUnit = 1, UnitCost = 8.40m },
                new ProductBomItem { OrgId = orgId, ProductId = ptProd.Id, ComponentName = "Cảm biến mòn phanh điện tử (DE)", ComponentHsCode = "9031.80.90", OriginCountryCode = "DE", IsOriginating = false, QtyPerUnit = 1, UnitCost = 6.50m }
            ]);
        }
        if (prodMap.TryGetValue("SP-HUB-02", out var hubProd) && !existingBomProdIds.Contains(hubProd.Id))
        {
            bomSeeds.AddRange([
                new ProductBomItem { OrgId = orgId, ProductId = hubProd.Id, ComponentName = "Vỏ nhôm CNC Anodized (VN)", ComponentHsCode = "7616.99.90", OriginCountryCode = "VN", IsOriginating = true, QtyPerUnit = 1, UnitCost = 3.60m },
                new ProductBomItem { OrgId = orgId, ProductId = hubProd.Id, ComponentName = "Bo mạch PCB & Hàn SMT (TH - Cộng gộp ATIGA)", ComponentHsCode = "8534.00.10", OriginCountryCode = "TH", IsOriginating = false, QtyPerUnit = 1, UnitCost = 4.10m },
                new ProductBomItem { OrgId = orgId, ProductId = hubProd.Id, ComponentName = "Vi mạch IC PD 100W (TW)", ComponentHsCode = "8542.31.00", OriginCountryCode = "TW", IsOriginating = false, QtyPerUnit = 1, UnitCost = 3.20m }
            ]);
        }
        if (prodMap.TryGetValue("SP-ARM-08", out var armProd) && !existingBomProdIds.Contains(armProd.Id))
        {
            bomSeeds.AddRange([
                new ProductBomItem { OrgId = orgId, ProductId = armProd.Id, ComponentName = "Khung hợp kim nhôm đúc áp lực (VN)", ComponentHsCode = "7616.99.90", OriginCountryCode = "VN", IsOriginating = true, QtyPerUnit = 1, UnitCost = 9.80m },
                new ProductBomItem { OrgId = orgId, ProductId = armProd.Id, ComponentName = "Xy-lanh khí nén piston (CN - Form E)", ComponentHsCode = "8412.31.00", OriginCountryCode = "CN", IsOriginating = false, QtyPerUnit = 1, UnitCost = 5.60m },
                new ProductBomItem { OrgId = orgId, ProductId = armProd.Id, ComponentName = "Bộ ốc vít VESA & Đệm cao su (VN)", ComponentHsCode = "7318.15.90", OriginCountryCode = "VN", IsOriginating = true, QtyPerUnit = 1, UnitCost = 2.10m }
            ]);
        }
        if (bomSeeds.Count > 0)
        {
            db.BomItems.AddRange(bomSeeds);
            await db.SaveChangesAsync();
        }

        // Backfill 10 Lots (LOT-CO-2026-01..10)
        var t = DateTime.Today;
        var lotSpecs = new (string Code, string ProdCode, string GlnCode, decimal Qty, LotStatus Status, int DaysAgo)[]
        {
            ("LOT-CO-2026-01", "SP-DEN-01", "6901000000001", 1200, LotStatus.Shipped, 26),
            ("LOT-CO-2026-02", "SP-HUB-02", "6901000000002", 2000, LotStatus.Shipped, 24),
            ("LOT-CO-2026-03", "SP-GIFT-03", "8936000000201", 500, LotStatus.Sold, 12),
            ("LOT-CO-2026-04", "SP-PT-04", "8936000000102", 400, LotStatus.Shipped, 20),
            ("LOT-CO-2026-05", "SP-PT-05", "8936000000101", 850, LotStatus.Open, 15),
            ("LOT-CO-2026-06", "SP-NS-06", "8936000000201", 3000, LotStatus.Shipped, 18),
            ("LOT-CO-2026-07", "SP-NS-07", "8936000000102", 4500, LotStatus.Shipped, 10),
            ("LOT-CO-2026-08", "SP-ARM-08", "6901000000002", 600, LotStatus.Open, 14),
            ("LOT-CO-2026-09", "SP-ACQ-09", "8936000000102", 250, LotStatus.Shipped, 9),
            ("LOT-CO-2026-10", "SP-BGN-10", "6901000000001", 1500, LotStatus.Sold, 22)
        };

        var lotMap = (await db.Lots.IgnoreQueryFilters().ToListAsync())
            .GroupBy(l => l.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var lotAdded = false;
        foreach (var (code, prodCode, glnCode, qty, status, daysAgo) in lotSpecs)
        {
            var prod = prodMap[prodCode];
            var gln = glnMap[glnCode];
            if (!lotMap.TryGetValue(code, out var lot))
            {
                lot = new Lot
                {
                    OrgId = orgId, Code = code, BatchNumber = $"B-{code[^2..]}",
                    ProductId = prod.Id, ProductName = prod.Name, HsCode = prod.HsCode,
                    OriginGlnId = gln.Id, Quantity = qty, Unit = prod.Unit,
                    FobUnitValue = prod.FobUnitPrice, Currency = "USD",
                    Status = status, CreatedAt = DateTime.UtcNow.AddDays(-daysAgo)
                };
                db.Lots.Add(lot);
                lotMap[code] = lot;
                lotAdded = true;
            }
            else if (string.IsNullOrWhiteSpace(lot.HsCode))
            {
                lot.HsCode = prod.HsCode;
                lot.FobUnitValue = prod.FobUnitPrice;
                lot.BatchNumber ??= $"B-{code[^2..]}";
                lotAdded = true;
            }
        }
        if (lotAdded) await db.SaveChangesAsync();

        var linkSpecs = new (string Child, string Parent, decimal Qty)[]
        {
            ("LOT-CO-2026-03", "LOT-CO-2026-01", 500),
            ("LOT-CO-2026-03", "LOT-CO-2026-02", 500),
            ("LOT-CO-2026-03", "LOT-CO-2026-10", 500)
        };
        var existingLinks = (await db.LotLinks.IgnoreQueryFilters().ToListAsync())
            .Select(x => $"{x.ChildLotId}|{x.ParentLotId}")
            .ToHashSet();
        var linkAdded = false;
        foreach (var (childCode, parentCode, qty) in linkSpecs)
        {
            var cId = lotMap[childCode].Id;
            var pId = lotMap[parentCode].Id;
            if (!existingLinks.Contains($"{cId}|{pId}"))
            {
                db.LotLinks.Add(new LotLink { OrgId = orgId, ChildLotId = cId, ParentLotId = pId, Quantity = qty, YieldPct = 100m });
                existingLinks.Add($"{cId}|{pId}");
                linkAdded = true;
            }
        }
        if (linkAdded) await db.SaveChangesAsync();

        // Backfill 34 TraceEvents
        var existingEventKeys = (await db.Events.IgnoreQueryFilters().Where(e => e.OrgId == orgId)
            .Select(e => new { e.LotId, e.Sequence }).ToListAsync())
            .Select(e => $"{e.LotId}|{e.Sequence}")
            .ToHashSet();

        TraceEvent MakeEv(string lotCode, string cteCode, string glnCode, DateTime when, string op, string note, string bizStep, Dictionary<string, string> kde, int seq)
        {
            var cte = cteMap[cteCode];
            var gln = glnMap[glnCode];
            var kj = JsonSerializer.Serialize(kde);
            var h = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{lotCode}|{seq}|{cte.Id}|{kj}"))).ToLowerInvariant()[..24];
            return new TraceEvent
            {
                OrgId = orgId, LotId = lotMap[lotCode].Id, CteId = cte.Id, CteName = cte.Name, CteIcon = cte.Icon,
                BizStep = bizStep, Disposition = "active", GlnId = gln.Id, GlnName = gln.Name,
                EventTime = when, Operator = op, Note = note, KdeJson = kj, Sequence = seq, EventHash = h
            };
        }

        var richEvents = new List<TraceEvent>
        {
            MakeEv("LOT-CO-2026-01", "FACTORY_OUT", "6901000000001", t.AddDays(-26), "Shenzhen QC Team", "Xuất xưởng đợt 1", "Commissioning", new() { ["batch_qc"] = "SZ-QC-2601", ["inspector"] = "Lin Wei" }, 1),
            MakeEv("LOT-CO-2026-01", "CO_FORM_E", "8936000000101", t.AddDays(-23), "CCPIT Shenzhen", "Cấp C/O Form E hưởng thuế NK 0%", "Customs", new() { ["co_number"] = "E26440301882", ["hs_code"] = "9405.21.90" }, 2),
            MakeEv("LOT-CO-2026-01", "VNACCS", "8936000000101", t.AddDays(-22), "VietLog Hải quan", "Thông quan luồng xanh", "Customs", new() { ["decl_no"] = "106884201920", ["tax_rate"] = "0" }, 3),
            MakeEv("LOT-CO-2026-01", "WAREHOUSE_IN", "8936000000201", t.AddDays(-20), "Thủ kho Thủ Đức", "Nhập kho sẵn sàng phân phối TikTok/Shopee", "Receiving", new() { ["zone"] = "Z-LED-01", ["bin"] = "A12-03" }, 4),

            MakeEv("LOT-CO-2026-02", "FACTORY_OUT", "6901000000002", t.AddDays(-24), "Ningbo KCS", "Hoàn tất burn-in test 48h", "Commissioning", new() { ["batch_qc"] = "NB-QC-8812", ["inspector"] = "Zhang Min" }, 1),
            MakeEv("LOT-CO-2026-02", "CO_FORM_E", "8936000000102", t.AddDays(-21), "CCPIT Ningbo", "Chứng nhận xuất xứ Form E", "Customs", new() { ["co_number"] = "E26330209115", ["hs_code"] = "8517.62.49" }, 2),
            MakeEv("LOT-CO-2026-02", "VNACCS", "8936000000102", t.AddDays(-19), "Hải quan Cát Lái", "Thông quan container 20ft", "Customs", new() { ["decl_no"] = "106891104450", ["tax_rate"] = "0" }, 3),
            MakeEv("LOT-CO-2026-02", "WAREHOUSE_IN", "8936000000202", t.AddDays(-17), "Thủ kho Long Biên", "Nhập kho miền Bắc", "Receiving", new() { ["zone"] = "Z-ACC-02", ["bin"] = "B04-08" }, 4),

            MakeEv("LOT-CO-2026-03", "QC_CHECK", "8936000000201", t.AddDays(-12), "Phạm Lan Anh (QC)", "Kiểm tra in UV logo & test bộ sản phẩm", "Packing", new() { ["pass_rate"] = "99.6", ["standard"] = "ISO-2859-1" }, 1),
            MakeEv("LOT-CO-2026-03", "WAREHOUSE_IN", "8936000000201", t.AddDays(-11), "Kho Thủ Đức", "Đóng hộp cứng nam châm B2B", "Packing", new() { ["zone"] = "Z-B2B-01", ["bin"] = "G01-01" }, 2),
            MakeEv("LOT-CO-2026-03", "QC_CHECK", "8936000000202", t.AddDays(-9), "Kho Long Biên", "Đối soát bàn giao đơn khách hàng DN", "Receiving", new() { ["pass_rate"] = "100", ["standard"] = "B2B-SLA" }, 3),

            MakeEv("LOT-CO-2026-04", "FACTORY_OUT", "6901000000002", t.AddDays(-20), "OEM Auto Parts", "Xuất lô phụ tùng chính hãng", "Commissioning", new() { ["batch_qc"] = "OEM-BRK-401", ["inspector"] = "Chen Hao" }, 1),
            MakeEv("LOT-CO-2026-04", "VNACCS", "8936000000102", t.AddDays(-17), "Hải quan Cát Lái", "Thông quan phụ tùng ô tô", "Customs", new() { ["decl_no"] = "106902331180", ["tax_rate"] = "5" }, 2),
            MakeEv("LOT-CO-2026-04", "QC_CHECK", "8936000000301", t.AddDays(-14), "KTV Trưởng Giải Phóng", "Đo độ cứng & kiểm tra tem chống giả", "Inspecting", new() { ["pass_rate"] = "100", ["standard"] = "ECE-R90" }, 3),
            MakeEv("LOT-CO-2026-04", "WAREHOUSE_IN", "8936000000301", t.AddDays(-13), "Kho Phụ tùng Giải Phóng", "Nhập kho phục vụ lệnh RO", "Receiving", new() { ["zone"] = "PT-PHANH", ["bin"] = "R03-05" }, 4),

            MakeEv("LOT-CO-2026-05", "FACTORY_OUT", "6901000000001", t.AddDays(-15), "OEM Filter Plant", "Đóng kiện pallet xuất khẩu", "Packing", new() { ["batch_qc"] = "FLT-2605", ["inspector"] = "Wu Tang" }, 1),
            MakeEv("LOT-CO-2026-05", "CO_FORM_E", "8936000000101", t.AddDays(-13), "CCPIT", "Kèm C/O Form E bộ chứng từ", "Customs", new() { ["co_number"] = "E26450112209", ["hs_code"] = "8421.23.19" }, 2),
            MakeEv("LOT-CO-2026-05", "VNACCS", "8936000000101", t.AddDays(-11), "VietLog Chính ngạch", "Chờ kiểm hóa tại Hữu Nghị", "Customs", new() { ["decl_no"] = "106915509810", ["tax_rate"] = "0" }, 3),

            MakeEv("LOT-CO-2026-06", "QC_CHECK", "8936000000201", t.AddDays(-18), "Trung tâm Kiểm nghiệm", "Kiểm dư lượng thuốc BVTV & độ ẩm 11.5%", "Commissioning", new() { ["pass_rate"] = "100", ["standard"] = "UTZ-Export" }, 1),
            MakeEv("LOT-CO-2026-06", "WAREHOUSE_IN", "8936000000201", t.AddDays(-16), "Kho Thủ Đức", "Đóng bao van 1 chiều 25kg", "Packing", new() { ["zone"] = "Z-AGRI-01", ["bin"] = "N02-04" }, 2),
            MakeEv("LOT-CO-2026-06", "VNACCS", "8936000000102", t.AddDays(-14), "Hải quan Xuất khẩu", "Mở tờ khai xuất khẩu đi Nhật Bản", "Customs", new() { ["decl_no"] = "306889910020", ["tax_rate"] = "0" }, 3),

            MakeEv("LOT-CO-2026-07", "QC_CHECK", "8936000000201", t.AddDays(-10), "Chi cục Kiểm dịch TV", "Cấp chứng thư kiểm dịch thực vật", "Commissioning", new() { ["pass_rate"] = "98.5", ["standard"] = "GlobalGAP" }, 1),
            MakeEv("LOT-CO-2026-07", "WAREHOUSE_IN", "8936000000201", t.AddDays(-9), "Kho lạnh Thủ Đức", "Làm lạnh sơ bộ 5°C trước đóng cont", "Packing", new() { ["zone"] = "COLD-01", ["bin"] = "C01-02" }, 2),
            MakeEv("LOT-CO-2026-07", "VNACCS", "8936000000102", t.AddDays(-8), "Cảng Cát Lái", "Hạ bãi cont lạnh xuất khẩu", "Shipping", new() { ["decl_no"] = "306901122330", ["tax_rate"] = "0" }, 3),

            MakeEv("LOT-CO-2026-08", "FACTORY_OUT", "6901000000002", t.AddDays(-14), "Ningbo Ergo", "Test tải trọng piston khí nén 12kg", "Commissioning", new() { ["batch_qc"] = "ARM-2608", ["inspector"] = "Zhou Jie" }, 1),
            MakeEv("LOT-CO-2026-08", "CO_FORM_E", "8936000000102", t.AddDays(-11), "CCPIT Ningbo", "Chứng nhận xuất xứ Form E", "Customs", new() { ["co_number"] = "E26330209440", ["hs_code"] = "7326.90.99" }, 2),
            MakeEv("LOT-CO-2026-08", "WAREHOUSE_IN", "8936000000202", t.AddDays(-7), "Kho Long Biên", "Nhập kho miền Bắc", "Receiving", new() { ["zone"] = "Z-DESK-01", ["bin"] = "D05-02" }, 3),

            MakeEv("LOT-CO-2026-09", "FACTORY_OUT", "6901000000002", t.AddDays(-9), "Battery Plant", "Đo điện áp mở mạch 12.8V & CCA", "Commissioning", new() { ["batch_qc"] = "AGM-2609", ["inspector"] = "Li Na" }, 1),
            MakeEv("LOT-CO-2026-09", "VNACCS", "8936000000102", t.AddDays(-6), "Cảng Cát Lái", "Thông quan lô hàng nguy hiểm cấp độ 9", "Customs", new() { ["decl_no"] = "106933445510", ["tax_rate"] = "10" }, 2),
            MakeEv("LOT-CO-2026-09", "WAREHOUSE_IN", "8936000000301", t.AddDays(-4), "Xưởng Giải Phóng", "Nhập kho bảo hành & thay thế", "Receiving", new() { ["zone"] = "PT-DIEN", ["bin"] = "E02-01" }, 3),

            MakeEv("LOT-CO-2026-10", "FACTORY_OUT", "6901000000001", t.AddDays(-22), "Shenzhen Inox", "Kiểm định inox 304 đạt chuẩn an toàn thực phẩm", "Commissioning", new() { ["batch_qc"] = "BGN-2610", ["inspector"] = "Huang Lei" }, 1),
            MakeEv("LOT-CO-2026-10", "CO_FORM_E", "8936000000101", t.AddDays(-19), "CCPIT", "C/O Form E giảm thuế nhập khẩu", "Customs", new() { ["co_number"] = "E26440301990", ["hs_code"] = "9617.00.10" }, 2),
            MakeEv("LOT-CO-2026-10", "VNACCS", "8936000000101", t.AddDays(-18), "VietLog Hải quan", "Thông quan cửa khẩu Hữu Nghị", "Customs", new() { ["decl_no"] = "106887766510", ["tax_rate"] = "0" }, 3),
            MakeEv("LOT-CO-2026-10", "WAREHOUSE_IN", "8936000000201", t.AddDays(-16), "Kho Thủ Đức", "Chuyển vào dây chuyền ghép bộ B2B", "Receiving", new() { ["zone"] = "Z-B2B-02", ["bin"] = "G02-04" }, 4)
        };

        var evAdded = false;
        foreach (var ev in richEvents)
        {
            var key = $"{ev.LotId}|{ev.Sequence}";
            if (!existingEventKeys.Contains(key))
            {
                db.Events.Add(ev);
                existingEventKeys.Add(key);
                evAdded = true;
            }
        }
        if (evAdded) await db.SaveChangesAsync();

        // Backfill CoCertificates across all 5 states
        if (!await db.CoCertificates.IgnoreQueryFilters().AnyAsync(c => c.OrgId == orgId))
        {
            var now = DateTime.UtcNow;
            var coSpecs = new[]
            {
                new CoCertificate
                {
                    OrgId = orgId, CoNumber = "E26440301882", FormType = "Form E", FtaCode = "ACFTA",
                    LotId = lotMap["LOT-CO-2026-01"].Id, LotCode = "LOT-CO-2026-01", ProductId = prodMap["SP-DEN-01"].Id,
                    ProductName = prodMap["SP-DEN-01"].Name, HsCode = "9405.21.90", DestinationCountry = "VN",
                    FobTotalValue = 22200m, VnmTotalValue = 8160m, VomTotalValue = 11400m, CalculatedRvcPct = 63.24m,
                    RvcThresholdPct = 40m, CriterionUsed = "RVC", MfnDutyRatePct = 15m, FtaDutyRatePct = 0m, DutySavedAmount = 3330m,
                    Status = CoCertStatus.Issued, VerifiedBy = "Nguyễn Minh Anh", VerifiedAt = now.AddDays(-24),
                    ApprovedBy = "Trần Bảo Ngọc", ApprovedAt = now.AddDays(-23), IssuedAt = now.AddDays(-23),
                    Notes = "Thông quan luồng xanh Hữu Nghị — ưu đãi Form E 0%."
                },
                new CoCertificate
                {
                    OrgId = orgId, CoNumber = "E26330209115", FormType = "Form E", FtaCode = "ACFTA",
                    LotId = lotMap["LOT-CO-2026-02"].Id, LotCode = "LOT-CO-2026-02", ProductId = prodMap["SP-HUB-02"].Id,
                    ProductName = prodMap["SP-HUB-02"].Name, HsCode = "8517.62.49", DestinationCountry = "VN",
                    FobTotalValue = 28400m, VnmTotalValue = 13600m, VomTotalValue = 12800m, CalculatedRvcPct = 52.11m,
                    RvcThresholdPct = 40m, CriterionUsed = "RVC", MfnDutyRatePct = 12m, FtaDutyRatePct = 0m, DutySavedAmount = 3408m,
                    Status = CoCertStatus.Issued, VerifiedBy = "Nguyễn Minh Anh", VerifiedAt = now.AddDays(-22),
                    ApprovedBy = "Trần Bảo Ngọc", ApprovedAt = now.AddDays(-21), IssuedAt = now.AddDays(-21),
                    Notes = "Container 20ft Cát Lái đã thông quan."
                },
                new CoCertificate
                {
                    OrgId = orgId, CoNumber = "VN-FD-2026-0003", FormType = "Form D", FtaCode = "ATIGA",
                    LotId = lotMap["LOT-CO-2026-03"].Id, LotCode = "LOT-CO-2026-03", ProductId = prodMap["SP-GIFT-03"].Id,
                    ProductName = prodMap["SP-GIFT-03"].Name, HsCode = "9405.21.90", DestinationCountry = "TH",
                    FobTotalValue = 21000m, VnmTotalValue = 5600m, VomTotalValue = 11900m, CalculatedRvcPct = 73.33m,
                    RvcThresholdPct = 40m, CriterionUsed = "RVC", MfnDutyRatePct = 15m, FtaDutyRatePct = 0m, DutySavedAmount = 3150m,
                    Status = CoCertStatus.Approved, VerifiedBy = "Lê Hoàng Nam", VerifiedAt = now.AddDays(-5),
                    ApprovedBy = "Trần Bảo Ngọc", ApprovedAt = now.AddDays(-2),
                    Notes = "Chờ bấm phát hành XML ECOSYS / e-Form D."
                },
                new CoCertificate
                {
                    OrgId = orgId, CoNumber = "DRAFT-CO-2606", FormType = "Form D", FtaCode = "ATIGA",
                    LotId = lotMap["LOT-CO-2026-06"].Id, LotCode = "LOT-CO-2026-06", ProductId = prodMap["SP-NS-06"].Id,
                    ProductName = prodMap["SP-NS-06"].Name, HsCode = "0901.11.10", DestinationCountry = "SG",
                    FobTotalValue = 20400m, VnmTotalValue = 0m, VomTotalValue = 16200m, CalculatedRvcPct = 100.00m,
                    RvcThresholdPct = 40m, CriterionUsed = "WO", MfnDutyRatePct = 15m, FtaDutyRatePct = 0m, DutySavedAmount = 3060m,
                    Status = CoCertStatus.RvcCalculated, VerifiedBy = "Lê Hoàng Nam", VerifiedAt = now.AddDays(-3),
                    Notes = "Xuất xứ thuần túy WO Cầu Đất — chờ Compliance phê duyệt."
                },
                new CoCertificate
                {
                    OrgId = orgId, CoNumber = "DRAFT-CO-2604", FormType = "Form VK", FtaCode = "VKFTA",
                    LotId = lotMap["LOT-CO-2026-04"].Id, LotCode = "LOT-CO-2026-04", ProductId = prodMap["SP-PT-04"].Id,
                    ProductName = prodMap["SP-PT-04"].Name, HsCode = "8708.30.90", DestinationCountry = "MY",
                    FobTotalValue = 13600m, VnmTotalValue = 7880m, VomTotalValue = 5000m, CalculatedRvcPct = 42.06m,
                    RvcThresholdPct = 40m, CriterionUsed = "RVC", MfnDutyRatePct = 20m, FtaDutyRatePct = 5m, DutySavedAmount = 2040m,
                    Status = CoCertStatus.HsCodeVerified, VerifiedBy = "Nguyễn Minh Anh", VerifiedAt = now.AddDays(-1),
                    Notes = "Đã kiểm tra HS Code 8708.30.90 — biên độ RVC sát ngưỡng (+2.06%), chờ tính lại."
                },
                new CoCertificate
                {
                    OrgId = orgId, CoNumber = "DRAFT-CO-2608", FormType = "Form E", FtaCode = "ACFTA",
                    LotId = lotMap["LOT-CO-2026-08"].Id, LotCode = "LOT-CO-2026-08", ProductId = prodMap["SP-ARM-08"].Id,
                    ProductName = prodMap["SP-ARM-08"].Name, HsCode = "7326.90.99", DestinationCountry = "VN",
                    FobTotalValue = 15600m, VnmTotalValue = 0m, VomTotalValue = 0m, CalculatedRvcPct = 0m,
                    RvcThresholdPct = 40m, CriterionUsed = "RVC", MfnDutyRatePct = 18m, FtaDutyRatePct = 0m, DutySavedAmount = 0m,
                    Status = CoCertStatus.Draft,
                    Notes = "Hồ sơ mới khởi tạo — cần xác minh HS Code và tính RVC >=40%."
                }
            };
            db.CoCertificates.AddRange(coSpecs);
            await db.SaveChangesAsync();
        }

        // Backfill Dossier Checklist & Verification Hash on CoCertificates
        var existingCos = await db.CoCertificates.IgnoreQueryFilters().Where(c => c.OrgId == orgId).ToListAsync();
        bool coUpdated = false;
        foreach (var c in existingCos)
        {
            if (string.IsNullOrWhiteSpace(c.VerificationHash) || c.DossierChecklistJson == "{}")
            {
                var ready = c.Status >= CoCertStatus.Approved;
                c.DossierChecklistJson = JsonSerializer.Serialize(new Dictionary<string, bool>
                {
                    ["commercialInvoice"] = true,
                    ["packingList"] = true,
                    ["billOfLading"] = c.Status >= CoCertStatus.RvcCalculated,
                    ["bomRvcTable"] = c.Status >= CoCertStatus.RvcCalculated,
                    ["supplierDeclaration"] = ready,
                    ["processFlowchart"] = ready
                });
                c.RvcBuildUpPct = c.FobTotalValue > 0 ? Math.Round((c.VomTotalValue / c.FobTotalValue) * 100m, 2) : 0m;
                c.CumulationApplied = c.FtaCode is "ACFTA" or "ATIGA" or "AKFTA" or "RCEP";
                c.VerificationHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{c.CoNumber}|{c.HsCode}|{c.FobTotalValue}|{c.CalculatedRvcPct:0.00}|{c.Status}"))).ToLowerInvariant()[..24];
                coUpdated = true;
            }
        }
        if (coUpdated) await db.SaveChangesAsync();

        // Backfill Customs Declarations (VNACCS) & 30-day C/O Debt Tracking
        if (!await db.CustomsDeclarations.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            var coByNum = existingCos.ToDictionary(c => c.CoNumber, StringComparer.OrdinalIgnoreCase);
            int? CoId(string num) => coByNum.TryGetValue(num, out var c) ? c.Id : null;
            var now = DateTime.UtcNow;
            db.CustomsDeclarations.AddRange(
                new CustomsDeclaration
                {
                    OrgId = orgId, DeclNo = "106884201920", PortName = "Cửa khẩu Quốc tế Hữu Nghị", ChannelColor = "Green",
                    CoCertificateId = CoId("E26440301882"), CoNumber = "E26440301882", HsCode = "9405.21.90",
                    ProductSummary = "Đèn treo màn hình LED Asymmetric Pro (1.200 cái)", FobValueUsd = 22200m,
                    MfnDutyUsd = 3330m, FtaDutyUsd = 0m, DutySavedUsd = 3330m,
                    CoDebtStatus = "Cleared", RegisteredAt = now.AddDays(-22), ClearedAt = now.AddDays(-22),
                    Notes = "Thông quan luồng xanh tự động — miễn kiểm tra hồ sơ giấy."
                },
                new CustomsDeclaration
                {
                    OrgId = orgId, DeclNo = "106891104450", PortName = "Cảng Cát Lái — Terminal B", ChannelColor = "Green",
                    CoCertificateId = CoId("E26330209115"), CoNumber = "E26330209115", HsCode = "8517.62.49",
                    ProductSummary = "Hub USB-C 8-in-1 Aluminum 4K60Hz (2.000 cái)", FobValueUsd = 28400m,
                    MfnDutyUsd = 3408m, FtaDutyUsd = 0m, DutySavedUsd = 3408m,
                    CoDebtStatus = "Cleared", RegisteredAt = now.AddDays(-19), ClearedAt = now.AddDays(-19),
                    Notes = "Container 20ft đã xuất trình bản gốc Form E."
                },
                new CustomsDeclaration
                {
                    OrgId = orgId, DeclNo = "106902331180", PortName = "Cảng Cát Lái — Terminal B", ChannelColor = "Yellow",
                    CoCertificateId = CoId("DRAFT-CO-2604"), CoNumber = "DRAFT-CO-2604", HsCode = "8708.30.90",
                    ProductSummary = "Bộ Má phanh gốm Hyundai Tucson/Creta (400 bộ)", FobValueUsd = 13600m,
                    MfnDutyUsd = 2720m, FtaDutyUsd = 680m, DutySavedUsd = 2040m,
                    CoDebtStatus = "PendingCO", CoDueDate = now.AddDays(12), RegisteredAt = now.AddDays(-18), ClearedAt = now.AddDays(-17),
                    Notes = "Giải phóng hàng có bảo lãnh — bổ sung bản gốc Form VK trong hạn 30 ngày (TT 33/2023/TT-BTC)."
                },
                new CustomsDeclaration
                {
                    OrgId = orgId, DeclNo = "106915509810", PortName = "Cửa khẩu Quốc tế Hữu Nghị", ChannelColor = "Red",
                    CoNumber = "E26450112209", HsCode = "8421.23.19",
                    ProductSummary = "Lọc gió động cơ & Lọc nhớt SantaFe (850 cái)", FobValueUsd = 9775m,
                    MfnDutyUsd = 1466.25m, FtaDutyUsd = 0m, DutySavedUsd = 1466.25m,
                    CoDebtStatus = "PendingCO", CoDueDate = now.AddDays(6), RegisteredAt = now.AddDays(-24),
                    Notes = "Luồng Đỏ kiểm hóa thực tế 10% + chờ hoàn tất đối chiếu chứng từ C/O."
                },
                new CustomsDeclaration
                {
                    OrgId = orgId, DeclNo = "106933445510", PortName = "Cảng Cát Lái — Terminal B", ChannelColor = "Yellow",
                    CoCertificateId = CoId("DRAFT-CO-2608"), CoNumber = "DRAFT-CO-2608", HsCode = "7326.90.99",
                    ProductSummary = "Giá đỡ màn hình công thái học Dual Arm (600 bộ)", FobValueUsd = 15600m,
                    MfnDutyUsd = 2808m, FtaDutyUsd = 0m, DutySavedUsd = 2808m,
                    CoDebtStatus = "Overdue", CoDueDate = now.AddDays(-3), RegisteredAt = now.AddDays(-33), ClearedAt = now.AddDays(-32),
                    Notes = "Cảnh báo quá hạn nợ C/O 30 ngày — cần nộp Form E ngay để tránh truy thu MFN $2,808."
                },
                new CustomsDeclaration
                {
                    OrgId = orgId, DeclNo = "306889910020", PortName = "Cảng Cát Lái — Xuất khẩu", ChannelColor = "Green",
                    CoCertificateId = CoId("VN-FD-2026-0003"), CoNumber = "VN-FD-2026-0003", HsCode = "9405.21.90",
                    ProductSummary = "Bộ Quà tặng Doanh nghiệp B2B Tech Kit (500 bộ)", FobValueUsd = 21000m,
                    MfnDutyUsd = 3150m, FtaDutyUsd = 0m, DutySavedUsd = 3150m,
                    CoDebtStatus = "Cleared", RegisteredAt = now.AddDays(-5), ClearedAt = now.AddDays(-5),
                    Notes = "Tờ khai xuất khẩu đi Thái Lan — áp dụng e-Form D ATIGA."
                }
            );
            await db.SaveChangesAsync();
        }
    }

    private static TraceEvent Ev(int lotId, Cte cte, Gln gln, DateTime when, string op, string bizStep, Dictionary<string, string> kde, int seq)
    {
        var kj = JsonSerializer.Serialize(kde);
        var h = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{lotId}|{seq}|{cte.Id}|{kj}"))).ToLowerInvariant()[..24];
        return new TraceEvent
        {
            LotId = lotId, CteId = cte.Id, CteName = cte.Name, CteIcon = cte.Icon,
            BizStep = bizStep, Disposition = "active",
            GlnId = gln.Id, GlnName = gln.Name, EventTime = when, Operator = op,
            KdeJson = kj, Sequence = seq, EventHash = h
        };
    }

    private static async Task MigrateSqliteAutoAsync(AppDbContext db)
    {
        if (!db.Database.IsSqlite()) return;
        var sql = new[]
        {
            "ALTER TABLE \"Orgs\" ADD COLUMN \"Code\" TEXT NOT NULL DEFAULT ''",
            "ALTER TABLE \"Orgs\" ADD COLUMN \"TaxCode\" TEXT NULL",
            "ALTER TABLE \"Orgs\" ADD COLUMN \"ExporterRegNo\" TEXT NULL",
            "ALTER TABLE \"Orgs\" ADD COLUMN \"DefaultCurrency\" TEXT NOT NULL DEFAULT 'USD'",
            "ALTER TABLE \"Orgs\" ADD COLUMN \"IsActive\" INTEGER NOT NULL DEFAULT 1",
            "ALTER TABLE \"Orgs\" ADD COLUMN \"Address\" TEXT NULL",
            "ALTER TABLE \"Orgs\" ADD COLUMN \"LegalRepresentative\" TEXT NULL",
            "ALTER TABLE \"Orgs\" ADD COLUMN \"Phone\" TEXT NULL",
            "ALTER TABLE \"Orgs\" ADD COLUMN \"Email\" TEXT NULL",
            "ALTER TABLE \"Glns\" ADD COLUMN \"CountryCode\" TEXT NOT NULL DEFAULT 'VN'",
            "ALTER TABLE \"Glns\" ADD COLUMN \"ProvinceCity\" TEXT NULL",
            "ALTER TABLE \"Glns\" ADD COLUMN \"Latitude\" REAL NULL",
            "ALTER TABLE \"Glns\" ADD COLUMN \"Longitude\" REAL NULL",
            "ALTER TABLE \"Glns\" ADD COLUMN \"CertStandard\" TEXT NULL",
            "ALTER TABLE \"Glns\" ADD COLUMN \"IsActive\" INTEGER NOT NULL DEFAULT 1",
            "ALTER TABLE \"Glns\" ADD COLUMN \"UpdatedAt\" TEXT NOT NULL DEFAULT '2026-01-01'",
            "ALTER TABLE \"Products\" ADD COLUMN \"Gtin14\" TEXT NULL",
            "ALTER TABLE \"Products\" ADD COLUMN \"HsCode\" TEXT NULL",
            "ALTER TABLE \"Products\" ADD COLUMN \"Category\" TEXT NOT NULL DEFAULT 'Tổng hợp'",
            "ALTER TABLE \"Products\" ADD COLUMN \"NetWeightKg\" REAL NOT NULL DEFAULT 1",
            "ALTER TABLE \"Products\" ADD COLUMN \"StandardYieldPct\" REAL NOT NULL DEFAULT 95",
            "ALTER TABLE \"Products\" ADD COLUMN \"DefaultOriginRule\" TEXT NOT NULL DEFAULT 'RVC(40%)'",
            "ALTER TABLE \"Products\" ADD COLUMN \"FobUnitPrice\" REAL NOT NULL DEFAULT 0",
            "ALTER TABLE \"Products\" ADD COLUMN \"IsActive\" INTEGER NOT NULL DEFAULT 1",
            "ALTER TABLE \"Products\" ADD COLUMN \"UpdatedAt\" TEXT NOT NULL DEFAULT '2026-01-01'",
            "ALTER TABLE \"Ctes\" ADD COLUMN \"EpcisEventType\" TEXT NOT NULL DEFAULT 'ObjectEvent'",
            "ALTER TABLE \"Ctes\" ADD COLUMN \"BizStepUri\" TEXT NOT NULL DEFAULT ''",
            "ALTER TABLE \"Ctes\" ADD COLUMN \"IsSystemDefault\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Kdes\" ADD COLUMN \"DataType\" TEXT NOT NULL DEFAULT 'text'",
            "ALTER TABLE \"Kdes\" ADD COLUMN \"MinValue\" REAL NULL",
            "ALTER TABLE \"Kdes\" ADD COLUMN \"MaxValue\" REAL NULL",
            "ALTER TABLE \"Lots\" ADD COLUMN \"BatchNumber\" TEXT NULL",
            "ALTER TABLE \"Lots\" ADD COLUMN \"HsCode\" TEXT NULL",
            "ALTER TABLE \"Lots\" ADD COLUMN \"FobUnitValue\" REAL NOT NULL DEFAULT 0",
            "ALTER TABLE \"Lots\" ADD COLUMN \"Currency\" TEXT NOT NULL DEFAULT 'USD'",
            "ALTER TABLE \"Lots\" ADD COLUMN \"ParentRecallFlag\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Lots\" ADD COLUMN \"RecallReason\" TEXT NULL",
            "ALTER TABLE \"LotLinks\" ADD COLUMN \"YieldPct\" REAL NULL",
            "ALTER TABLE \"Events\" ADD COLUMN \"BizStep\" TEXT NOT NULL DEFAULT 'Commissioning'",
            "ALTER TABLE \"Events\" ADD COLUMN \"Disposition\" TEXT NOT NULL DEFAULT 'active'",
            "ALTER TABLE \"Events\" ADD COLUMN \"PrevEventHash\" TEXT NULL",
            "ALTER TABLE \"Events\" ADD COLUMN \"EventHash\" TEXT NULL",
            "ALTER TABLE \"HsCodes\" ADD COLUMN \"AtigaTaxPct\" REAL NOT NULL DEFAULT 0",
            "ALTER TABLE \"HsCodes\" ADD COLUMN \"AcftaTaxPct\" REAL NOT NULL DEFAULT 0",
            "ALTER TABLE \"HsCodes\" ADD COLUMN \"AkftaTaxPct\" REAL NOT NULL DEFAULT 0",
            "ALTER TABLE \"HsCodes\" ADD COLUMN \"EvftaTaxPct\" REAL NOT NULL DEFAULT 5",
            "ALTER TABLE \"HsCodes\" ADD COLUMN \"HasTariffQuota\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"HsCodes\" ADD COLUMN \"QuotaVolumeTon\" REAL NOT NULL DEFAULT 0",
            "ALTER TABLE \"HsCodes\" ADD COLUMN \"QuotaUsedTon\" REAL NOT NULL DEFAULT 0",
            "ALTER TABLE \"HsCodes\" ADD COLUMN \"ImportControlNote\" TEXT NULL",
            "ALTER TABLE \"CoCertificates\" ADD COLUMN \"DossierChecklistJson\" TEXT NOT NULL DEFAULT '{}'",
            "ALTER TABLE \"CoCertificates\" ADD COLUMN \"VerificationHash\" TEXT NULL",
            "ALTER TABLE \"CoCertificates\" ADD COLUMN \"RvcBuildUpPct\" REAL NOT NULL DEFAULT 0",
            "ALTER TABLE \"CoCertificates\" ADD COLUMN \"CumulationApplied\" INTEGER NOT NULL DEFAULT 0",
            "CREATE TABLE IF NOT EXISTS \"CustomsDeclarations\" (\"Id\" INTEGER PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"DeclNo\" TEXT NOT NULL DEFAULT '', \"PortName\" TEXT NOT NULL DEFAULT '', \"ChannelColor\" TEXT NOT NULL DEFAULT 'Green', \"CoCertificateId\" INTEGER NULL, \"CoNumber\" TEXT NULL, \"HsCode\" TEXT NOT NULL DEFAULT '', \"ProductSummary\" TEXT NOT NULL DEFAULT '', \"FobValueUsd\" REAL NOT NULL DEFAULT 0, \"MfnDutyUsd\" REAL NOT NULL DEFAULT 0, \"FtaDutyUsd\" REAL NOT NULL DEFAULT 0, \"DutySavedUsd\" REAL NOT NULL DEFAULT 0, \"CoDebtStatus\" TEXT NOT NULL DEFAULT 'Cleared', \"CoDueDate\" TEXT NULL, \"RegisteredAt\" TEXT NOT NULL, \"ClearedAt\" TEXT NULL, \"Notes\" TEXT NULL)"
        };
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != System.Data.ConnectionState.Open;
        if (shouldClose) await conn.OpenAsync();
        try
        {
            foreach (var s in sql)
            {
                try
                {
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = s;
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (Exception ex) { Serilog.Log.Debug("MigrateSqliteAutoAsync skipped: {Msg}", ex.Message); }
            }
        }
        finally
        {
            if (shouldClose) await conn.CloseAsync();
        }
    }

    private static async Task MigratePostgresAsync(AppDbContext db)
    {
        if (!db.Database.IsNpgsql()) return;
        var def = TenantContext.DefaultOrgId;
        var tables = new[] { "Glns", "Ctes", "Kdes", "Products", "Lots", "LotLinks", "Events", "FtaAgreements", "HsCodes", "BomItems", "CoCertificates", "CustomsDeclarations" };
        var sql = new List<string>
        {
            "CREATE TABLE IF NOT EXISTS miniorigin.\"Orgs\" (\"Id\" uuid PRIMARY KEY, \"Code\" text NOT NULL DEFAULT '', \"Name\" text NOT NULL DEFAULT '', \"TaxCode\" text NULL, \"ExporterRegNo\" text NULL, \"DefaultCurrency\" text NOT NULL DEFAULT 'USD', \"ApiKey\" text NOT NULL DEFAULT '', \"IsActive\" boolean NOT NULL DEFAULT true, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "ALTER TABLE miniorigin.\"Orgs\" ADD COLUMN IF NOT EXISTS \"Code\" text NOT NULL DEFAULT ''",
            "ALTER TABLE miniorigin.\"Orgs\" ADD COLUMN IF NOT EXISTS \"TaxCode\" text NULL",
            "ALTER TABLE miniorigin.\"Orgs\" ADD COLUMN IF NOT EXISTS \"ExporterRegNo\" text NULL",
            "ALTER TABLE miniorigin.\"Orgs\" ADD COLUMN IF NOT EXISTS \"DefaultCurrency\" text NOT NULL DEFAULT 'USD'",
            "ALTER TABLE miniorigin.\"Orgs\" ADD COLUMN IF NOT EXISTS \"IsActive\" boolean NOT NULL DEFAULT true",
            "ALTER TABLE miniorigin.\"Orgs\" ADD COLUMN IF NOT EXISTS \"Address\" text NULL",
            "ALTER TABLE miniorigin.\"Orgs\" ADD COLUMN IF NOT EXISTS \"LegalRepresentative\" text NULL",
            "ALTER TABLE miniorigin.\"Orgs\" ADD COLUMN IF NOT EXISTS \"Phone\" text NULL",
            "ALTER TABLE miniorigin.\"Orgs\" ADD COLUMN IF NOT EXISTS \"Email\" text NULL",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Orgs_ApiKey\" ON miniorigin.\"Orgs\" (\"ApiKey\")",
            "ALTER TABLE miniorigin.\"Glns\" ADD COLUMN IF NOT EXISTS \"CountryCode\" text NOT NULL DEFAULT 'VN'",
            "ALTER TABLE miniorigin.\"Glns\" ADD COLUMN IF NOT EXISTS \"ProvinceCity\" text NULL",
            "ALTER TABLE miniorigin.\"Glns\" ADD COLUMN IF NOT EXISTS \"Latitude\" double precision NULL",
            "ALTER TABLE miniorigin.\"Glns\" ADD COLUMN IF NOT EXISTS \"Longitude\" double precision NULL",
            "ALTER TABLE miniorigin.\"Glns\" ADD COLUMN IF NOT EXISTS \"CertStandard\" text NULL",
            "ALTER TABLE miniorigin.\"Glns\" ADD COLUMN IF NOT EXISTS \"IsActive\" boolean NOT NULL DEFAULT true",
            "ALTER TABLE miniorigin.\"Glns\" ADD COLUMN IF NOT EXISTS \"UpdatedAt\" timestamp NOT NULL DEFAULT now()",
            "ALTER TABLE miniorigin.\"Products\" ADD COLUMN IF NOT EXISTS \"Gtin14\" text NULL",
            "ALTER TABLE miniorigin.\"Products\" ADD COLUMN IF NOT EXISTS \"HsCode\" text NULL",
            "ALTER TABLE miniorigin.\"Products\" ADD COLUMN IF NOT EXISTS \"Category\" text NOT NULL DEFAULT 'Tổng hợp'",
            "ALTER TABLE miniorigin.\"Products\" ADD COLUMN IF NOT EXISTS \"NetWeightKg\" numeric(18,3) NOT NULL DEFAULT 1",
            "ALTER TABLE miniorigin.\"Products\" ADD COLUMN IF NOT EXISTS \"StandardYieldPct\" numeric(9,2) NOT NULL DEFAULT 95",
            "ALTER TABLE miniorigin.\"Products\" ADD COLUMN IF NOT EXISTS \"DefaultOriginRule\" text NOT NULL DEFAULT 'RVC(40%)'",
            "ALTER TABLE miniorigin.\"Products\" ADD COLUMN IF NOT EXISTS \"FobUnitPrice\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniorigin.\"Products\" ADD COLUMN IF NOT EXISTS \"IsActive\" boolean NOT NULL DEFAULT true",
            "ALTER TABLE miniorigin.\"Products\" ADD COLUMN IF NOT EXISTS \"UpdatedAt\" timestamp NOT NULL DEFAULT now()",
            "ALTER TABLE miniorigin.\"Ctes\" ADD COLUMN IF NOT EXISTS \"EpcisEventType\" text NOT NULL DEFAULT 'ObjectEvent'",
            "ALTER TABLE miniorigin.\"Ctes\" ADD COLUMN IF NOT EXISTS \"BizStepUri\" text NOT NULL DEFAULT ''",
            "ALTER TABLE miniorigin.\"Ctes\" ADD COLUMN IF NOT EXISTS \"IsSystemDefault\" boolean NOT NULL DEFAULT false",
            "ALTER TABLE miniorigin.\"Kdes\" ADD COLUMN IF NOT EXISTS \"DataType\" text NOT NULL DEFAULT 'text'",
            "ALTER TABLE miniorigin.\"Kdes\" ADD COLUMN IF NOT EXISTS \"MinValue\" numeric(18,3) NULL",
            "ALTER TABLE miniorigin.\"Kdes\" ADD COLUMN IF NOT EXISTS \"MaxValue\" numeric(18,3) NULL",
            "ALTER TABLE miniorigin.\"Lots\" ADD COLUMN IF NOT EXISTS \"BatchNumber\" text NULL",
            "ALTER TABLE miniorigin.\"Lots\" ADD COLUMN IF NOT EXISTS \"HsCode\" text NULL",
            "ALTER TABLE miniorigin.\"Lots\" ADD COLUMN IF NOT EXISTS \"FobUnitValue\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniorigin.\"Lots\" ADD COLUMN IF NOT EXISTS \"Currency\" text NOT NULL DEFAULT 'USD'",
            "ALTER TABLE miniorigin.\"Lots\" ADD COLUMN IF NOT EXISTS \"ParentRecallFlag\" boolean NOT NULL DEFAULT false",
            "ALTER TABLE miniorigin.\"Lots\" ADD COLUMN IF NOT EXISTS \"RecallReason\" text NULL",
            "ALTER TABLE miniorigin.\"LotLinks\" ADD COLUMN IF NOT EXISTS \"YieldPct\" numeric(9,2) NULL",
            "ALTER TABLE miniorigin.\"Events\" ADD COLUMN IF NOT EXISTS \"BizStep\" text NOT NULL DEFAULT 'Commissioning'",
            "ALTER TABLE miniorigin.\"Events\" ADD COLUMN IF NOT EXISTS \"Disposition\" text NOT NULL DEFAULT 'active'",
            "ALTER TABLE miniorigin.\"Events\" ADD COLUMN IF NOT EXISTS \"PrevEventHash\" text NULL",
            "ALTER TABLE miniorigin.\"Events\" ADD COLUMN IF NOT EXISTS \"EventHash\" text NULL",
            $"CREATE TABLE IF NOT EXISTS miniorigin.\"FtaAgreements\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"Code\" text NOT NULL DEFAULT '', \"Name\" text NOT NULL DEFAULT '', \"CoFormName\" text NOT NULL DEFAULT '', \"DefaultRvcThresholdPct\" numeric(9,2) NOT NULL DEFAULT 40, \"DeMinimisPct\" numeric(9,2) NOT NULL DEFAULT 10, \"CoValidityMonths\" integer NOT NULL DEFAULT 12, \"MemberCountries\" text NOT NULL DEFAULT '', \"IsActive\" boolean NOT NULL DEFAULT true)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_FtaAgreements_OrgId_Code\" ON miniorigin.\"FtaAgreements\" (\"OrgId\", \"Code\")",
            $"CREATE TABLE IF NOT EXISTS miniorigin.\"HsCodes\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"HsCode\" text NOT NULL DEFAULT '', \"DescriptionVi\" text NOT NULL DEFAULT '', \"Chapter2\" text NOT NULL DEFAULT '', \"Heading4\" text NOT NULL DEFAULT '', \"MfnTaxRatePct\" numeric(9,2) NOT NULL DEFAULT 15, \"FtaTaxRatePct\" numeric(9,2) NOT NULL DEFAULT 0, \"AtigaTaxPct\" numeric(9,2) NOT NULL DEFAULT 0, \"AcftaTaxPct\" numeric(9,2) NOT NULL DEFAULT 0, \"AkftaTaxPct\" numeric(9,2) NOT NULL DEFAULT 0, \"EvftaTaxPct\" numeric(9,2) NOT NULL DEFAULT 5, \"HasTariffQuota\" boolean NOT NULL DEFAULT false, \"QuotaVolumeTon\" numeric(18,2) NOT NULL DEFAULT 0, \"QuotaUsedTon\" numeric(18,2) NOT NULL DEFAULT 0, \"ImportControlNote\" text NULL, \"PsrRule\" text NOT NULL DEFAULT '', \"RvcMinPct\" numeric(9,2) NOT NULL DEFAULT 40, \"IsActive\" boolean NOT NULL DEFAULT true)",
            "ALTER TABLE miniorigin.\"HsCodes\" ADD COLUMN IF NOT EXISTS \"AtigaTaxPct\" numeric(9,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniorigin.\"HsCodes\" ADD COLUMN IF NOT EXISTS \"AcftaTaxPct\" numeric(9,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniorigin.\"HsCodes\" ADD COLUMN IF NOT EXISTS \"AkftaTaxPct\" numeric(9,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniorigin.\"HsCodes\" ADD COLUMN IF NOT EXISTS \"EvftaTaxPct\" numeric(9,2) NOT NULL DEFAULT 5",
            "ALTER TABLE miniorigin.\"HsCodes\" ADD COLUMN IF NOT EXISTS \"HasTariffQuota\" boolean NOT NULL DEFAULT false",
            "ALTER TABLE miniorigin.\"HsCodes\" ADD COLUMN IF NOT EXISTS \"QuotaVolumeTon\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniorigin.\"HsCodes\" ADD COLUMN IF NOT EXISTS \"QuotaUsedTon\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniorigin.\"HsCodes\" ADD COLUMN IF NOT EXISTS \"ImportControlNote\" text NULL",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_HsCodes_OrgId_HsCode\" ON miniorigin.\"HsCodes\" (\"OrgId\", \"HsCode\")",
            $"CREATE TABLE IF NOT EXISTS miniorigin.\"BomItems\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"ProductId\" integer NOT NULL, \"ComponentName\" text NOT NULL DEFAULT '', \"ComponentHsCode\" text NOT NULL DEFAULT '', \"OriginCountryCode\" text NOT NULL DEFAULT 'VN', \"IsOriginating\" boolean NOT NULL DEFAULT true, \"QtyPerUnit\" numeric(18,4) NOT NULL DEFAULT 1, \"UnitCost\" numeric(18,2) NOT NULL DEFAULT 0, \"Currency\" text NOT NULL DEFAULT 'USD')",
            $"CREATE TABLE IF NOT EXISTS miniorigin.\"CoCertificates\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"CoNumber\" text NOT NULL DEFAULT '', \"FormType\" text NOT NULL DEFAULT 'Form E', \"FtaCode\" text NOT NULL DEFAULT 'ACFTA', \"LotId\" integer NULL, \"LotCode\" text NOT NULL DEFAULT '', \"ProductId\" integer NULL, \"ProductName\" text NOT NULL DEFAULT '', \"HsCode\" text NOT NULL DEFAULT '', \"DestinationCountry\" text NOT NULL DEFAULT 'CN', \"FobTotalValue\" numeric(18,2) NOT NULL DEFAULT 0, \"VnmTotalValue\" numeric(18,2) NOT NULL DEFAULT 0, \"VomTotalValue\" numeric(18,2) NOT NULL DEFAULT 0, \"CalculatedRvcPct\" numeric(9,2) NOT NULL DEFAULT 0, \"RvcThresholdPct\" numeric(9,2) NOT NULL DEFAULT 40, \"CriterionUsed\" text NOT NULL DEFAULT 'RVC', \"MfnDutyRatePct\" numeric(9,2) NOT NULL DEFAULT 15, \"FtaDutyRatePct\" numeric(9,2) NOT NULL DEFAULT 0, \"DutySavedAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"Status\" integer NOT NULL DEFAULT 0, \"VerifiedBy\" text NULL, \"VerifiedAt\" timestamp NULL, \"ApprovedBy\" text NULL, \"ApprovedAt\" timestamp NULL, \"IssuedAt\" timestamp NULL, \"RejectionReason\" text NULL, \"Notes\" text NULL, \"DossierChecklistJson\" text NOT NULL DEFAULT '{{}}', \"VerificationHash\" text NULL, \"RvcBuildUpPct\" numeric(9,2) NOT NULL DEFAULT 0, \"CumulationApplied\" boolean NOT NULL DEFAULT false, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "ALTER TABLE miniorigin.\"CoCertificates\" ADD COLUMN IF NOT EXISTS \"DossierChecklistJson\" text NOT NULL DEFAULT '{}'",
            "ALTER TABLE miniorigin.\"CoCertificates\" ADD COLUMN IF NOT EXISTS \"VerificationHash\" text NULL",
            "ALTER TABLE miniorigin.\"CoCertificates\" ADD COLUMN IF NOT EXISTS \"RvcBuildUpPct\" numeric(9,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniorigin.\"CoCertificates\" ADD COLUMN IF NOT EXISTS \"CumulationApplied\" boolean NOT NULL DEFAULT false",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_CoCertificates_OrgId_CoNumber\" ON miniorigin.\"CoCertificates\" (\"OrgId\", \"CoNumber\")",
            $"CREATE TABLE IF NOT EXISTS miniorigin.\"CustomsDeclarations\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"DeclNo\" text NOT NULL DEFAULT '', \"PortName\" text NOT NULL DEFAULT 'Cảng Cát Lái', \"ChannelColor\" text NOT NULL DEFAULT 'Green', \"CoCertificateId\" integer NULL, \"CoNumber\" text NULL, \"HsCode\" text NOT NULL DEFAULT '', \"ProductSummary\" text NOT NULL DEFAULT '', \"FobValueUsd\" numeric(18,2) NOT NULL DEFAULT 0, \"MfnDutyUsd\" numeric(18,2) NOT NULL DEFAULT 0, \"FtaDutyUsd\" numeric(18,2) NOT NULL DEFAULT 0, \"DutySavedUsd\" numeric(18,2) NOT NULL DEFAULT 0, \"CoDebtStatus\" text NOT NULL DEFAULT 'Cleared', \"CoDueDate\" timestamp NULL, \"RegisteredAt\" timestamp NOT NULL DEFAULT now(), \"ClearedAt\" timestamp NULL, \"Notes\" text NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_CustomsDeclarations_OrgId_DeclNo\" ON miniorigin.\"CustomsDeclarations\" (\"OrgId\", \"DeclNo\")"
        };
        foreach (var t in tables) sql.Add($"ALTER TABLE miniorigin.\"{t}\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'");

        // Dùng ADO.NET DbCommand trực tiếp (tránh EF Core ExecuteSqlRawAsync hiểu nhầm dấu {} trong DEFAULT '{}')
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != System.Data.ConnectionState.Open;
        if (shouldClose) await conn.OpenAsync();
        try
        {
            foreach (var s in sql)
            {
                try
                {
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = s;
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (Exception ex) { Serilog.Log.Debug("MigratePostgresAsync skipped statement: {Msg}", ex.Message); }
            }
        }
        finally
        {
            if (shouldClose) await conn.CloseAsync();
        }
    }
}
