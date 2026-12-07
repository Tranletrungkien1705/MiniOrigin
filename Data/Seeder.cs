using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Models;
namespace MiniOrigin.Data;

public static class Seeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        await MigratePostgresAsync(db);
        if (!await db.Orgs.AnyAsync(o => o.Id == TenantContext.DefaultOrgId))
        { db.Orgs.Add(new Org { Id = TenantContext.DefaultOrgId, Name = "Demo Nguồn gốc", ApiKey = TenantContext.DefaultApiKey }); await db.SaveChangesAsync(); }

        if (!await db.Ctes.AnyAsync())
        {
            var harvest = new Cte { Code = "HARVEST", Name = "Thu hoạch", Icon = "bi-tree", Ordinal = 1 };
            var process = new Cte { Code = "PROCESS", Name = "Chế biến", Icon = "bi-gear-wide-connected", Ordinal = 2 };
            var pack = new Cte { Code = "PACK", Name = "Đóng gói", Icon = "bi-box-seam", Ordinal = 3 };
            var ship = new Cte { Code = "SHIP", Name = "Vận chuyển", Icon = "bi-truck", Ordinal = 4 };
            db.Ctes.AddRange(harvest, process, pack, ship); await db.SaveChangesAsync();
            db.Kdes.AddRange(
                new KdeDef { CteId = harvest.Id, Key = "field", Label = "Thửa ruộng", Ordinal = 1, Required = true },
                new KdeDef { CteId = harvest.Id, Key = "method", Label = "Phương thức", Ordinal = 2 },
                new KdeDef { CteId = process.Id, Key = "temperature", Label = "Nhiệt độ", Unit = "°C", Ordinal = 1 },
                new KdeDef { CteId = process.Id, Key = "line", Label = "Dây chuyền", Ordinal = 2 },
                new KdeDef { CteId = pack.Id, Key = "packsize", Label = "Quy cách", Unit = "kg", Ordinal = 1 },
                new KdeDef { CteId = ship.Id, Key = "vehicle", Label = "Biển số xe", Ordinal = 1 },
                new KdeDef { CteId = ship.Id, Key = "temp", Label = "Nhiệt độ thùng", Unit = "°C", Ordinal = 2 });
            await db.SaveChangesAsync();

            var farm = new Gln { Code = "8930000000001", Name = "Trang trại Đồng Tháp", Type = GlnType.Farm, Address = "Đồng Tháp" };
            var factory = new Gln { Code = "8930000000002", Name = "Nhà máy xay Cần Thơ", Type = GlnType.Factory, Address = "Cần Thơ" };
            var wh = new Gln { Code = "8930000000003", Name = "Kho phân phối HCM", Type = GlnType.Warehouse, Address = "TP.HCM" };
            var store = new Gln { Code = "8930000000004", Name = "Siêu thị Nông sản Xanh", Type = GlnType.Store, Address = "Quận 1, TP.HCM" };
            db.Glns.AddRange(farm, factory, wh, store); await db.SaveChangesAsync();

            // Lô nguyên liệu: lúa tươi từ trang trại
            var raw = new Lot { Code = "LUA-DT-2026-001", ProductName = "Lúa tươi ST25", Unit = "kg", Quantity = 5000, OriginGlnId = farm.Id, Status = LotStatus.Shipped };
            db.Lots.Add(raw); await db.SaveChangesAsync();
            db.Events.AddRange(
                Ev(raw.Id, harvest, farm, DateTime.Today.AddDays(-30), "Nguyễn Văn Nông", new() { ["field"] = "Thửa A3", ["method"] = "Hữu cơ" }, 1),
                Ev(raw.Id, ship, farm, DateTime.Today.AddDays(-28), "HTX Đồng Tháp", new() { ["vehicle"] = "66C-123.45" }, 2));
            await db.SaveChangesAsync();

            // Lô thành phẩm: gạo đóng túi — liên kết ngược về lô lúa
            var fin = new Lot { Code = "GAO-ST25-2026-A", ProductName = "Gạo ST25 túi 5kg", Unit = "túi", Quantity = 900, OriginGlnId = factory.Id, Status = LotStatus.Sold };
            db.Lots.Add(fin); await db.SaveChangesAsync();
            db.LotLinks.Add(new LotLink { ChildLotId = fin.Id, ParentLotId = raw.Id, Quantity = 5000 });
            db.Events.AddRange(
                Ev(fin.Id, process, factory, DateTime.Today.AddDays(-27), "QC Cần Thơ", new() { ["temperature"] = "25", ["line"] = "DC-02" }, 1),
                Ev(fin.Id, pack, factory, DateTime.Today.AddDays(-26), "Tổ đóng gói", new() { ["packsize"] = "5" }, 2),
                Ev(fin.Id, ship, wh, DateTime.Today.AddDays(-20), "Logistics", new() { ["vehicle"] = "51C-678.90", ["temp"] = "28" }, 3));

            var coffee = new Lot { Code = "CAFE-DL-2026-002", ProductName = "Cà phê Arabica Cầu Đất", Unit = "kg", Quantity = 1200, OriginGlnId = farm.Id, Status = LotStatus.Open };
            db.Lots.Add(coffee); await db.SaveChangesAsync();
            db.Events.Add(Ev(coffee.Id, harvest, farm, DateTime.Today.AddDays(-5), "Trần Minh Tuấn", new() { ["field"] = "Đồi B2", ["method"] = "Hái chín 100%" }, 1));
            await db.SaveChangesAsync();
        }

        await SeedRichEnterpriseDataAsync(db);
    }

    /// <summary>Backfill idempotent GLN xuyên biên giới, CTEs hải quan/QC, 10 lô hàng LOT-CO-2026-01..10 và 30+ sự kiện truy xuất.</summary>
    public static async Task SeedRichEnterpriseDataAsync(AppDbContext db)
    {
        var orgId = TenantContext.DefaultOrgId;

        // 1. Backfill GLN chuẩn GS1 (Trung Quốc -> Cửa khẩu/Cảng -> Kho VN)
        var glnSpecs = new (string Code, string Name, GlnType Type, string Address)[]
        {
            ("6901000000001", "Xưởng Thâm Quyến — Chiếu sáng & Desk Setup", GlnType.Factory, "Khu CN Bảo An, Thâm Quyến, Quảng Đông"),
            ("6901000000002", "Xưởng Ninh Ba — Linh kiện Hub USB-C & Arm", GlnType.Factory, "Khu chế xuất Bắc Luân, Ninh Ba, Chiết Giang"),
            ("8936000000101", "Cửa khẩu Quốc tế Hữu Nghị", GlnType.Transport, "Cao Lộc, Lạng Sơn, Việt Nam"),
            ("8936000000102", "Cảng Cát Lái — Terminal B", GlnType.Transport, "TP. Thủ Đức, TP. Hồ Chí Minh"),
            ("8936000000201", "Kho Thủ Đức — Trung tâm Fulfillment Miền Nam", GlnType.Warehouse, "Khu Công nghệ cao, TP. Thủ Đức, TP.HCM"),
            ("8936000000202", "Kho Long Biên — Trung tâm Fulfillment Miền Bắc", GlnType.Warehouse, "KCN Sài Đồng B, Long Biên, Hà Nội"),
            ("8936000000301", "Xưởng Dịch vụ & Showroom Giải Phóng", GlnType.Store, "Km8 Giải Phóng, Hoàng Mai, Hà Nội")
        };

        var glnMap = (await db.Glns.IgnoreQueryFilters().Where(g => g.OrgId == orgId).ToListAsync())
            .GroupBy(g => g.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var glnAdded = false;
        foreach (var (code, name, type, addr) in glnSpecs)
        {
            if (!glnMap.ContainsKey(code))
            {
                var g = new Gln { OrgId = orgId, Code = code, Name = name, Type = type, Address = addr };
                db.Glns.Add(g);
                glnMap[code] = g;
                glnAdded = true;
            }
        }
        if (glnAdded) await db.SaveChangesAsync();

        // 2. Backfill CTEs & KDEs cho chuỗi cung ứng chính ngạch + QC + Kho VN
        var cteSpecs = new (string Code, string Name, string Icon, int Ordinal, (string Key, string Label, string? Unit)[] Kdes)[]
        {
            ("FACTORY_OUT", "Xuất xưởng", "bi-building-check", 5, new (string, string, string?)[] { ("batch_qc", "Phiếu xuất xưởng", null), ("inspector", "KCS nhà máy", null) }),
            ("CO_FORM_E", "C/O Form E", "bi-file-earmark-check", 6, new (string, string, string?)[] { ("co_number", "Số chứng nhận C/O", null), ("hs_code", "Mã HS Code", null) }),
            ("VNACCS", "Thông quan VNACCS", "bi-shield-check", 7, new (string, string, string?)[] { ("decl_no", "Số tờ khai hải quan", null), ("tax_rate", "Thuế suất NK", "%") }),
            ("QC_CHECK", "Kiểm định QC", "bi-clipboard2-check", 8, new (string, string, string?)[] { ("pass_rate", "Tỷ lệ đạt QC", "%"), ("standard", "Tiêu chuẩn", null) }),
            ("WAREHOUSE_IN", "Nhập kho VN", "bi-box-arrow-in-down", 9, new (string, string, string?)[] { ("zone", "Khu vực lưu kho", null), ("bin", "Vị trí kệ", null) })
        };

        var cteMap = (await db.Ctes.IgnoreQueryFilters().Where(c => c.OrgId == orgId).ToListAsync())
            .GroupBy(c => c.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var cteAdded = false;
        foreach (var (code, name, icon, ord, _) in cteSpecs)
        {
            if (!cteMap.ContainsKey(code))
            {
                var c = new Cte { OrgId = orgId, Code = code, Name = name, Icon = icon, Ordinal = ord };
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
        foreach (var (code, _, _, _, kdes) in cteSpecs)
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

        // 3. Backfill Products
        var prodSpecs = new (string Code, string Name, string Unit)[]
        {
            ("SP-DEN-01", "Đèn treo màn hình LED Asymmetric Pro", "cái"),
            ("SP-HUB-02", "Hub USB-C 8-in-1 Aluminum 4K60Hz", "cái"),
            ("SP-GIFT-03", "Bộ Quà tặng Doanh nghiệp B2B Tech Kit", "bộ"),
            ("SP-PT-04", "Bộ Má phanh gốm chính hãng Hyundai Tucson/Creta", "bộ"),
            ("SP-PT-05", "Lọc gió động cơ & Lọc nhớt Hyundai SantaFe OEM", "cái"),
            ("SP-NS-06", "Cà phê Arabica Cầu Đất rang mộc xuất khẩu", "kg"),
            ("SP-NS-07", "Thanh long ruột đỏ Bình Thuận GlobalGAP", "kg"),
            ("SP-ARM-08", "Giá đỡ màn hình công thái học Dual Arm", "bộ"),
            ("SP-ACQ-09", "Bình ắc quy AGM 60Ah chính hãng nhập khẩu", "bình"),
            ("SP-BGN-10", "Bình giữ nhiệt khắc logo Quà tặng B2B 500ml", "cái")
        };

        var prodMap = (await db.Products.IgnoreQueryFilters().Where(p => p.OrgId == orgId).ToListAsync())
            .GroupBy(p => p.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var prodAdded = false;
        foreach (var (code, name, unit) in prodSpecs)
        {
            if (!prodMap.ContainsKey(code))
            {
                var p = new Product { OrgId = orgId, Code = code, Name = name, Unit = unit };
                db.Products.Add(p);
                prodMap[code] = p;
                prodAdded = true;
            }
        }
        if (prodAdded) await db.SaveChangesAsync();

        // 4. Backfill 10 Lots xuyên biên giới & nội địa (LOT-CO-2026-01..10)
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
            if (!lotMap.ContainsKey(code))
            {
                var prod = prodMap[prodCode];
                var gln = glnMap[glnCode];
                var lot = new Lot
                {
                    OrgId = orgId,
                    Code = code,
                    ProductId = prod.Id,
                    ProductName = prod.Name,
                    OriginGlnId = gln.Id,
                    Quantity = qty,
                    Unit = prod.Unit,
                    Status = status,
                    CreatedAt = DateTime.UtcNow.AddDays(-daysAgo)
                };
                db.Lots.Add(lot);
                lotMap[code] = lot;
                lotAdded = true;
            }
        }
        if (lotAdded) await db.SaveChangesAsync();

        // 5. Phả hệ lô: Bộ Quà tặng B2B (LOT-CO-2026-03) đóng gói từ Đèn màn hình + Hub USB-C + Bình giữ nhiệt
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
                db.LotLinks.Add(new LotLink { OrgId = orgId, ChildLotId = cId, ParentLotId = pId, Quantity = qty });
                existingLinks.Add($"{cId}|{pId}");
                linkAdded = true;
            }
        }
        if (linkAdded) await db.SaveChangesAsync();

        // 6. Backfill 34 TraceEvents (idempotent theo cặp LotId + Sequence)
        var existingEventKeys = (await db.Events.IgnoreQueryFilters().Where(e => e.OrgId == orgId)
            .Select(e => new { e.LotId, e.Sequence }).ToListAsync())
            .Select(e => $"{e.LotId}|{e.Sequence}")
            .ToHashSet();

        TraceEvent MakeEv(string lotCode, string cteCode, string glnCode, DateTime when, string op, string note, Dictionary<string, string> kde, int seq)
        {
            var cte = cteMap[cteCode];
            var gln = glnMap[glnCode];
            return new TraceEvent
            {
                OrgId = orgId,
                LotId = lotMap[lotCode].Id,
                CteId = cte.Id,
                CteName = cte.Name,
                CteIcon = cte.Icon,
                GlnId = gln.Id,
                GlnName = gln.Name,
                EventTime = when,
                Operator = op,
                Note = note,
                KdeJson = JsonSerializer.Serialize(kde),
                Sequence = seq
            };
        }

        var richEvents = new List<TraceEvent>
        {
            // LOT-CO-2026-01: Đèn màn hình
            MakeEv("LOT-CO-2026-01", "FACTORY_OUT", "6901000000001", t.AddDays(-26), "Shenzhen QC Team", "Xuất xưởng đợt 1", new() { ["batch_qc"] = "SZ-QC-2601", ["inspector"] = "Lin Wei" }, 1),
            MakeEv("LOT-CO-2026-01", "CO_FORM_E", "8936000000101", t.AddDays(-23), "CCPIT Shenzhen", "Cấp C/O Form E hưởng thuế NK 0%", new() { ["co_number"] = "E26440301882", ["hs_code"] = "9405.21.90" }, 2),
            MakeEv("LOT-CO-2026-01", "VNACCS", "8936000000101", t.AddDays(-22), "VietLog Hải quan", "Thông quan luồng xanh", new() { ["decl_no"] = "106884201920", ["tax_rate"] = "0" }, 3),
            MakeEv("LOT-CO-2026-01", "WAREHOUSE_IN", "8936000000201", t.AddDays(-20), "Thủ kho Thủ Đức", "Nhập kho sẵn sàng phân phối TikTok/Shopee", new() { ["zone"] = "Z-LED-01", ["bin"] = "A12-03" }, 4),

            // LOT-CO-2026-02: Hub USB-C
            MakeEv("LOT-CO-2026-02", "FACTORY_OUT", "6901000000002", t.AddDays(-24), "Ningbo KCS", "Hoàn tất burn-in test 48h", new() { ["batch_qc"] = "NB-QC-8812", ["inspector"] = "Zhang Min" }, 1),
            MakeEv("LOT-CO-2026-02", "CO_FORM_E", "8936000000102", t.AddDays(-21), "CCPIT Ningbo", "Chứng nhận xuất xứ Form E", new() { ["co_number"] = "E26330209115", ["hs_code"] = "8517.62.49" }, 2),
            MakeEv("LOT-CO-2026-02", "VNACCS", "8936000000102", t.AddDays(-19), "Hải quan Cát Lái", "Thông quan container 20ft", new() { ["decl_no"] = "106891104450", ["tax_rate"] = "0" }, 3),
            MakeEv("LOT-CO-2026-02", "WAREHOUSE_IN", "8936000000202", t.AddDays(-17), "Thủ kho Long Biên", "Nhập kho miền Bắc", new() { ["zone"] = "Z-ACC-02", ["bin"] = "B04-08" }, 4),

            // LOT-CO-2026-03: Quà tặng B2B
            MakeEv("LOT-CO-2026-03", "QC_CHECK", "8936000000201", t.AddDays(-12), "Phạm Lan Anh (QC)", "Kiểm tra in UV logo & test bộ sản phẩm", new() { ["pass_rate"] = "99.6", ["standard"] = "ISO-2859-1" }, 1),
            MakeEv("LOT-CO-2026-03", "WAREHOUSE_IN", "8936000000201", t.AddDays(-11), "Kho Thủ Đức", "Đóng hộp cứng nam châm B2B", new() { ["zone"] = "Z-B2B-01", ["bin"] = "G01-01" }, 2),
            MakeEv("LOT-CO-2026-03", "QC_CHECK", "8936000000202", t.AddDays(-9), "Kho Long Biên", "Đối soát bàn giao đơn khách hàng DN", new() { ["pass_rate"] = "100", ["standard"] = "B2B-SLA" }, 3),

            // LOT-CO-2026-04: Má phanh ô tô
            MakeEv("LOT-CO-2026-04", "FACTORY_OUT", "6901000000002", t.AddDays(-20), "OEM Auto Parts", "Xuất lô phụ tùng chính hãng", new() { ["batch_qc"] = "OEM-BRK-401", ["inspector"] = "Chen Hao" }, 1),
            MakeEv("LOT-CO-2026-04", "VNACCS", "8936000000102", t.AddDays(-17), "Hải quan Cát Lái", "Thông quan phụ tùng ô tô", new() { ["decl_no"] = "106902331180", ["tax_rate"] = "5" }, 2),
            MakeEv("LOT-CO-2026-04", "QC_CHECK", "8936000000301", t.AddDays(-14), "KTV Trưởng Giải Phóng", "Đo độ cứng & kiểm tra tem chống giả", new() { ["pass_rate"] = "100", ["standard"] = "ECE-R90" }, 3),
            MakeEv("LOT-CO-2026-04", "WAREHOUSE_IN", "8936000000301", t.AddDays(-13), "Kho Phụ tùng Giải Phóng", "Nhập kho phục vụ lệnh RO", new() { ["zone"] = "PT-PHANH", ["bin"] = "R03-05" }, 4),

            // LOT-CO-2026-05: Lọc gió & Lọc nhớt SantaFe
            MakeEv("LOT-CO-2026-05", "FACTORY_OUT", "6901000000001", t.AddDays(-15), "OEM Filter Plant", "Đóng kiện pallet xuất khẩu", new() { ["batch_qc"] = "FLT-2605", ["inspector"] = "Wu Tang" }, 1),
            MakeEv("LOT-CO-2026-05", "CO_FORM_E", "8936000000101", t.AddDays(-13), "CCPIT", "Kèm C/O Form E bộ chứng từ", new() { ["co_number"] = "E26450112209", ["hs_code"] = "8421.23.19" }, 2),
            MakeEv("LOT-CO-2026-05", "VNACCS", "8936000000101", t.AddDays(-11), "VietLog Chính ngạch", "Chờ kiểm hóa tại Hữu Nghị", new() { ["decl_no"] = "106915509810", ["tax_rate"] = "0" }, 3),

            // LOT-CO-2026-06: Cà phê Arabica xuất khẩu
            MakeEv("LOT-CO-2026-06", "QC_CHECK", "8936000000201", t.AddDays(-18), "Trung tâm Kiểm nghiệm", "Kiểm dư lượng thuốc BVTV & độ ẩm 11.5%", new() { ["pass_rate"] = "100", ["standard"] = "UTZ-Export" }, 1),
            MakeEv("LOT-CO-2026-06", "WAREHOUSE_IN", "8936000000201", t.AddDays(-16), "Kho Thủ Đức", "Đóng bao van 1 chiều 25kg", new() { ["zone"] = "Z-AGRI-01", ["bin"] = "N02-04" }, 2),
            MakeEv("LOT-CO-2026-06", "VNACCS", "8936000000102", t.AddDays(-14), "Hải quan Xuất khẩu", "Mở tờ khai xuất khẩu đi Nhật Bản", new() { ["decl_no"] = "306889910020", ["tax_rate"] = "0" }, 3),

            // LOT-CO-2026-07: Thanh long Bình Thuận GlobalGAP
            MakeEv("LOT-CO-2026-07", "QC_CHECK", "8936000000201", t.AddDays(-10), "Chi cục Kiểm dịch TV", "Cấp chứng thư kiểm dịch thực vật", new() { ["pass_rate"] = "98.5", ["standard"] = "GlobalGAP" }, 1),
            MakeEv("LOT-CO-2026-07", "WAREHOUSE_IN", "8936000000201", t.AddDays(-9), "Kho lạnh Thủ Đức", "Làm lạnh sơ bộ 5°C trước đóng cont", new() { ["zone"] = "COLD-01", ["bin"] = "C01-02" }, 2),
            MakeEv("LOT-CO-2026-07", "VNACCS", "8936000000102", t.AddDays(-8), "Cảng Cát Lái", "Hạ bãi cont lạnh xuất khẩu", new() { ["decl_no"] = "306901122330", ["tax_rate"] = "0" }, 3),

            // LOT-CO-2026-08: Giá đỡ màn hình Dual Arm
            MakeEv("LOT-CO-2026-08", "FACTORY_OUT", "6901000000002", t.AddDays(-14), "Ningbo Ergo", "Test tải trọng piston khí nén 12kg", new() { ["batch_qc"] = "ARM-2608", ["inspector"] = "Zhou Jie" }, 1),
            MakeEv("LOT-CO-2026-08", "CO_FORM_E", "8936000000102", t.AddDays(-11), "CCPIT Ningbo", "Chứng nhận xuất xứ Form E", new() { ["co_number"] = "E26330209440", ["hs_code"] = "7326.90.99" }, 2),
            MakeEv("LOT-CO-2026-08", "WAREHOUSE_IN", "8936000000202", t.AddDays(-7), "Kho Long Biên", "Nhập kho miền Bắc", new() { ["zone"] = "Z-DESK-01", ["bin"] = "D05-02" }, 3),

            // LOT-CO-2026-09: Bình ắc quy AGM
            MakeEv("LOT-CO-2026-09", "FACTORY_OUT", "6901000000002", t.AddDays(-9), "Battery Plant", "Đo điện áp mở mạch 12.8V & CCA", new() { ["batch_qc"] = "AGM-2609", ["inspector"] = "Li Na" }, 1),
            MakeEv("LOT-CO-2026-09", "VNACCS", "8936000000102", t.AddDays(-6), "Cảng Cát Lái", "Thông quan lô hàng nguy hiểm cấp độ 9", new() { ["decl_no"] = "106933445510", ["tax_rate"] = "10" }, 2),
            MakeEv("LOT-CO-2026-09", "WAREHOUSE_IN", "8936000000301", t.AddDays(-4), "Xưởng Giải Phóng", "Nhập kho bảo hành & thay thế", new() { ["zone"] = "PT-DIEN", ["bin"] = "E02-01" }, 3),

            // LOT-CO-2026-10: Bình giữ nhiệt B2B
            MakeEv("LOT-CO-2026-10", "FACTORY_OUT", "6901000000001", t.AddDays(-22), "Shenzhen Inox", "Kiểm định inox 304 đạt chuẩn an toàn thực phẩm", new() { ["batch_qc"] = "BGN-2610", ["inspector"] = "Huang Lei" }, 1),
            MakeEv("LOT-CO-2026-10", "CO_FORM_E", "8936000000101", t.AddDays(-19), "CCPIT", "C/O Form E giảm thuế nhập khẩu", new() { ["co_number"] = "E26440301990", ["hs_code"] = "9617.00.10" }, 2),
            MakeEv("LOT-CO-2026-10", "VNACCS", "8936000000101", t.AddDays(-18), "VietLog Hải quan", "Thông quan cửa khẩu Hữu Nghị", new() { ["decl_no"] = "106887766510", ["tax_rate"] = "0" }, 3),
            MakeEv("LOT-CO-2026-10", "WAREHOUSE_IN", "8936000000201", t.AddDays(-16), "Kho Thủ Đức", "Chuyển vào dây chuyền ghép bộ B2B", new() { ["zone"] = "Z-B2B-02", ["bin"] = "G02-04" }, 4)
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
    }

    private static TraceEvent Ev(int lotId, Cte cte, Gln gln, DateTime when, string op, Dictionary<string, string> kde, int seq) =>
        new()
        {
            LotId = lotId, CteId = cte.Id, CteName = cte.Name, CteIcon = cte.Icon,
            GlnId = gln.Id, GlnName = gln.Name, EventTime = when, Operator = op,
            KdeJson = JsonSerializer.Serialize(kde), Sequence = seq
        };

    private static async Task MigratePostgresAsync(AppDbContext db)
    {
        if (!db.Database.IsNpgsql()) return;
        var def = TenantContext.DefaultOrgId;
        var tables = new[] { "Glns", "Ctes", "Kdes", "Products", "Lots", "LotLinks", "Events" };
        var sql = new List<string> {
            "CREATE TABLE IF NOT EXISTS miniorigin.\"Orgs\" (\"Id\" uuid PRIMARY KEY, \"Name\" text NOT NULL DEFAULT '', \"ApiKey\" text NOT NULL DEFAULT '', \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Orgs_ApiKey\" ON miniorigin.\"Orgs\" (\"ApiKey\")" };
        foreach (var t in tables) sql.Add($"ALTER TABLE miniorigin.\"{t}\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'");
        foreach (var s in sql)
        {
            try { await db.Database.ExecuteSqlRawAsync(s); }
            catch (Exception ex) { Serilog.Log.Debug("MigratePostgresAsync skipped statement: {Msg}", ex.Message); }
        }
    }
}
