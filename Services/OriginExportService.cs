using System.Globalization;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;

namespace MiniOrigin.Services;

public sealed record TableExportRequest(
    string? Title,
    string? Subtitle,
    string? FileName,
    List<string>? Headers,
    List<List<object?>>? Rows,
    List<double>? ColumnWidths);

public interface IOriginExportService
{
    Task<byte[]> ExportOriginExcelAsync();
    Task<byte[]> ExportOriginPdfAsync();
    Task<byte[]?> ExportLotCertificatePdfAsync(int lotId);
    Task<byte[]?> ExportCoCertificatePdfAsync(int coId);
    Task<byte[]> ExportOriginBiExcelAsync();
    Task<byte[]> ExportOriginBiPdfAsync();
    byte[] ExportTableExcel(TableExportRequest req);
    byte[] ExportTablePdf(TableExportRequest req);
}

public sealed class OriginExportService(AppDbContext db, ITenantContext tenant) : IOriginExportService
{
    public async Task<byte[]> ExportOriginExcelAsync()
    {
        var lots = await db.Lots
            .Include(l => l.OriginGln)
            .Include(l => l.Events)
            .OrderByDescending(l => l.Id)
            .ToListAsync();

        var events = await db.Events
            .Include(e => e.Lot)
            .OrderBy(e => e.LotId)
            .ThenBy(e => e.Sequence)
            .ThenBy(e => e.EventTime)
            .ToListAsync();

        var links = await db.LotLinks.ToListAsync();
        var cos = await db.CoCertificates.ToListAsync();
        var lotMap = lots.ToDictionary(l => l.Id, l => l);

        using var wb = new XLWorkbook();

        // Sheet 1: Lô sản xuất (Lots/Batches)
        var wsLots = wb.Worksheets.Add("LoSanXuat");
        string[] lotHeaders = { "Mã lô", "Tên sản phẩm", "HS Code", "Xuất xứ (GLN)", "Mã GLN", "Số lượng", "ĐVT", "FOB/ĐV ($)", "Trạng thái", "Số sự kiện", "Ngày tạo" };
        double[] lotWidths = { 22, 30, 14, 28, 16, 12, 10, 13, 14, 12, 18 };
        WriteHeader(wsLots, lotHeaders, lotWidths);
        for (int i = 0; i < lots.Count; i++)
        {
            var l = lots[i];
            int r = i + 2;
            wsLots.Cell(r, 1).Value = l.Code;
            wsLots.Cell(r, 2).Value = l.ProductName;
            wsLots.Cell(r, 3).Value = l.HsCode ?? "—";
            wsLots.Cell(r, 4).Value = l.OriginGln?.Name ?? "—";
            wsLots.Cell(r, 5).Value = l.OriginGln?.Code ?? "—";
            wsLots.Cell(r, 6).Value = l.Quantity;
            wsLots.Cell(r, 6).Style.NumberFormat.Format = "#,##0.###";
            wsLots.Cell(r, 7).Value = l.Unit ?? "";
            wsLots.Cell(r, 8).Value = l.FobUnitValue;
            wsLots.Cell(r, 8).Style.NumberFormat.Format = "#,##0.00";
            wsLots.Cell(r, 9).Value = Ui.Lot(l.Status).text;
            wsLots.Cell(r, 10).Value = l.Events.Count;
            wsLots.Cell(r, 11).Value = l.CreatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            StyleDataRow(wsLots, r, lotHeaders.Length, i % 2 == 1);
        }

        // Sheet 2: Sự kiện CTE / KDE & EPCIS BizStep
        var wsEv = wb.Worksheets.Add("SuKien_CTE_KDE");
        string[] evHeaders = { "Mã lô", "Sản phẩm", "STT", "EPCIS Stage", "Sự kiện (CTE)", "Địa điểm (GLN)", "Thời gian", "Người thực hiện", "Ghi chú", "Dữ liệu KDE" };
        double[] evWidths = { 20, 26, 8, 16, 22, 26, 18, 18, 24, 38 };
        WriteHeader(wsEv, evHeaders, evWidths);
        for (int i = 0; i < events.Count; i++)
        {
            var e = events[i];
            int r = i + 2;
            wsEv.Cell(r, 1).Value = e.Lot?.Code ?? $"#{e.LotId}";
            wsEv.Cell(r, 2).Value = e.Lot?.ProductName ?? "—";
            wsEv.Cell(r, 3).Value = e.Sequence;
            wsEv.Cell(r, 4).Value = e.BizStep;
            wsEv.Cell(r, 5).Value = e.CteName;
            wsEv.Cell(r, 6).Value = e.GlnName ?? "—";
            wsEv.Cell(r, 7).Value = e.EventTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            wsEv.Cell(r, 8).Value = e.Operator ?? "—";
            wsEv.Cell(r, 9).Value = e.Note ?? "";
            wsEv.Cell(r, 10).Value = FormatKdeInline(e.KdeJson);
            StyleDataRow(wsEv, r, evHeaders.Length, i % 2 == 1);
        }

        // Sheet 3: Hồ sơ Chứng nhận Xuất xứ C/O & Phả hệ
        var wsCert = wb.Worksheets.Add("ChungNhan_XuatXu");
        string[] certHeaders = { "Mã lô", "Sản phẩm", "Xuất xứ GLN", "Số C/O", "Mẫu C/O", "RVC (%)", "Tiết kiệm thuế ($)", "Chuỗi CTE", "Lô cha", "Tình trạng chứng nhận" };
        double[] certWidths = { 22, 28, 26, 20, 12, 12, 16, 12, 24, 20 };
        WriteHeader(wsCert, certHeaders, certWidths);
        for (int i = 0; i < lots.Count; i++)
        {
            var l = lots[i];
            int r = i + 2;
            var parentCodes = links
                .Where(x => x.ChildLotId == l.Id && lotMap.ContainsKey(x.ParentLotId))
                .Select(x => lotMap[x.ParentLotId].Code);
            var co = cos.FirstOrDefault(c => c.LotId == l.Id || c.LotCode == l.Code);
            var certStatus = l.Status == LotStatus.Recalled
                ? "Thu hồi / Cảnh báo"
                : co != null ? Ui.CoStatus(co.Status).text : l.Events.Count > 0 ? "Đủ dữ kiện EPCIS" : "Chưa có sự kiện";

            wsCert.Cell(r, 1).Value = l.Code;
            wsCert.Cell(r, 2).Value = l.ProductName;
            wsCert.Cell(r, 3).Value = l.OriginGln?.Name ?? "—";
            wsCert.Cell(r, 4).Value = co?.CoNumber ?? "—";
            wsCert.Cell(r, 5).Value = co?.FormType ?? "—";
            wsCert.Cell(r, 6).Value = co?.CalculatedRvcPct ?? 0m;
            wsCert.Cell(r, 6).Style.NumberFormat.Format = "0.00";
            wsCert.Cell(r, 7).Value = co?.DutySavedAmount ?? 0m;
            wsCert.Cell(r, 7).Style.NumberFormat.Format = "#,##0.00";
            wsCert.Cell(r, 8).Value = l.Events.Count;
            wsCert.Cell(r, 9).Value = string.Join(", ", parentCodes);
            wsCert.Cell(r, 10).Value = certStatus;
            StyleDataRow(wsCert, r, certHeaders.Length, i % 2 == 1);
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> ExportOriginPdfAsync()
    {
        var orgName = await ResolveOrgNameAsync();
        var lots = await db.Lots.Include(l => l.OriginGln).Include(l => l.Events).OrderByDescending(l => l.Id).ToListAsync();
        var ctes = await db.Ctes.OrderBy(c => c.Ordinal).ToListAsync();
        var glns = await db.Glns.OrderBy(g => g.Name).ToListAsync();
        var cos = await db.CoCertificates.OrderByDescending(c => c.Id).ToListAsync();
        var events = await db.Events.Include(e => e.Lot).OrderByDescending(e => e.EventTime).Take(30).ToListAsync();

        using var pdf = new LowMemPdfWriter(
            "MINIORIGIN GS1 · TRUY XUẤT NGUỒN GỐC & CHỨNG NHẬN XUẤT XỨ C/O",
            "BÁO CÁO CHUỖI CUNG ỨNG EPCIS & HỒ SƠ C/O FORM E / FORM D",
            $"Đơn vị: {orgName} · Lô: {lots.Count} · C/O: {cos.Count} · GLN: {glns.Count}",
            $"Xuất lúc: {DateTime.Now:dd/MM/yyyy HH:mm}",
            "Hệ thống Truy xuất Xuất xứ GS1 MiniOrigin — Managed PdfSharpCore",
            landscape: true);

        pdf.AddKpiRow(
        [
            ("Tổng lô sản xuất", lots.Count.ToString()),
            ("Sự kiện EPCIS/CTE", events.Count.ToString()),
            ("Hồ sơ C/O", cos.Count.ToString()),
            ("C/O Đã cấp", cos.Count(c => c.Status == CoCertStatus.Issued).ToString()),
            ("Tiết kiệm thuế FTA", $"${cos.Where(c => c.Status == CoCertStatus.Issued).Sum(c => c.DutySavedAmount):N0}")
        ]);

        pdf.AddSectionHeading("1. DANH SÁCH LÔ SẢN XUẤT & XUẤT XỨ GS1 (GLN)");
        pdf.AddTable(
            ["Mã lô", "Sản phẩm", "HS Code", "Xuất xứ GLN", "Số lượng", "CTE", "Trạng thái"],
            [1.3, 2.2, 1.0, 2.0, 1.0, 0.5, 1.0],
            lots.Select(l => (IReadOnlyList<string>)new[]
            {
                l.Code, l.ProductName, l.HsCode ?? "—", l.OriginGln?.Name ?? "—",
                $"{l.Quantity:0.###} {l.Unit}", l.Events.Count.ToString(), Ui.Lot(l.Status).text
            }).ToList());

        if (cos.Count > 0)
        {
            pdf.AddSectionHeading("2. TỔNG HỢP HỒ SƠ CHỨNG NHẬN XUẤT XỨ C/O (FORM E / FORM D)");
            pdf.AddTable(
                ["Số C/O", "Mẫu", "Mã lô", "HS Code", "FOB ($)", "RVC (%)", "Tiết kiệm ($)", "Trạng thái"],
                [1.4, 0.8, 1.3, 1.0, 1.0, 0.8, 1.0, 1.2],
                cos.Select(c => (IReadOnlyList<string>)new[]
                {
                    c.CoNumber, c.FormType, c.LotCode, c.HsCode,
                    $"${c.FobTotalValue:N0}", $"{c.CalculatedRvcPct:0.0}%",
                    $"${c.DutySavedAmount:N0}", Ui.CoStatus(c.Status).text
                }).ToList());
        }

        if (events.Count > 0)
        {
            pdf.AddSectionHeading($"3. NHẬT KÝ SỰ KIỆN EPCIS 2.0 ({events.Count} GẦN NHẤT)");
            pdf.AddTable(
                ["Mã lô", "Stage", "Sự kiện CTE", "Địa điểm GLN", "Thời gian", "Thông số KDE"],
                [1.2, 1.0, 1.3, 1.6, 1.1, 2.0],
                events.Select(e => (IReadOnlyList<string>)new[]
                {
                    e.Lot?.Code ?? $"#{e.LotId}", e.BizStep, e.CteName, e.GlnName ?? "—",
                    e.EventTime.ToString("dd/MM/yyyy HH:mm"), FormatKdeInline(e.KdeJson)
                }).ToList());
        }

        return pdf.Finish();
    }

    public async Task<byte[]?> ExportLotCertificatePdfAsync(int lotId)
    {
        var lot = await db.Lots.Include(l => l.OriginGln).Include(l => l.Events).FirstOrDefaultAsync(l => l.Id == lotId);
        if (lot == null) return null;

        var orgName = await ResolveOrgNameAsync();
        var parentIds = await db.LotLinks.Where(x => x.ChildLotId == lotId).Select(x => x.ParentLotId).ToListAsync();
        var parents = await db.Lots.Include(p => p.OriginGln).Where(p => parentIds.Contains(p.Id)).ToListAsync();
        var orderedEvents = lot.Events.OrderBy(e => e.Sequence).ThenBy(e => e.EventTime).ToList();

        using var pdf = new LowMemPdfWriter(
            "CHỨNG NHẬN TRUY XUẤT NGUỒN GỐC GS1 · EPCIS 2.0",
            $"HỒ SƠ LÔ HÀNG {lot.Code}",
            $"Sản phẩm: {lot.ProductName} · Đơn vị: {orgName}",
            $"Ngày cấp: {DateTime.Now:dd/MM/yyyy HH:mm}",
            $"MiniOrigin GS1 Digital Link · {lot.Code}",
            landscape: false);

        pdf.AddSectionHeading("I. THÔNG TIN ĐỊNH DANH LÔ HÀNG & MÃ QR TRA CỨU");
        pdf.AddKeyValueGridWithQr(
        [
            ("Mã lô GS1", lot.Code),
            ("Trạng thái lô", Ui.Lot(lot.Status).text),
            ("Tên sản phẩm", lot.ProductName),
            ("Số lượng", $"{lot.Quantity:0.###} {lot.Unit}"),
            ("Địa điểm GLN", lot.OriginGln?.Name ?? "—"),
            ("Mã GLN-13", lot.OriginGln?.Code ?? "—"),
            ("Mã HS Code", lot.HsCode ?? "—"),
            ("Ngày khởi tạo", lot.CreatedAt.ToString("dd/MM/yyyy HH:mm"))
        ], $"https://miniorigin.app/trace/{lot.Code}", $"QR {lot.Code}");

        pdf.AddSectionHeading($"II. PHẢ HỆ NGUYÊN LIỆU ĐẦU VÀO ({parents.Count})");
        pdf.AddTable(
            ["Mã lô cha", "Sản phẩm đầu vào", "Xuất xứ GLN", "Trạng thái"],
            [1.4, 2.0, 1.8, 1.0],
            parents.Select(p => (IReadOnlyList<string>)new[] { p.Code, p.ProductName, p.OriginGln?.Name ?? "—", Ui.Lot(p.Status).text }).ToList(),
            "Lô nguyên liệu gốc (không có lô đầu vào).");

        pdf.AddSectionHeading($"III. CHUỖI SỰ KIỆN KIỂM SOÁT TRỌNG YẾU CTE & KDE ({orderedEvents.Count})");
        pdf.AddTable(
            ["#", "Stage", "Sự kiện CTE", "Địa điểm GLN", "Thời gian", "Thông số KDE & Ghi chú"],
            [0.4, 1.0, 1.2, 1.4, 1.0, 2.0],
            orderedEvents.Select((e, i) =>
            {
                var kdeText = FormatKdeInline(e.KdeJson);
                var detail = string.IsNullOrWhiteSpace(e.Note) ? kdeText : $"{kdeText} ({e.Note})";
                return (IReadOnlyList<string>)new[]
                {
                    (i + 1).ToString(), e.BizStep, e.CteName, e.GlnName ?? "—",
                    e.EventTime.ToString("dd/MM/yyyy HH:mm"), string.IsNullOrWhiteSpace(detail) ? "—" : detail
                };
            }).ToList(),
            "Chưa ghi nhận sự kiện chuỗi cung ứng cho lô này.");

        pdf.AddSignatureRow("ĐẠI DIỆN SẢN XUẤT / KCS", orgName, "BỘ PHẬN TUÂN THỦ XUẤT XỨ", "Quản lý Chất lượng GS1");
        return pdf.Finish();
    }

    public async Task<byte[]?> ExportCoCertificatePdfAsync(int coId)
    {
        var co = await db.CoCertificates.Include(c => c.Lot).FirstOrDefaultAsync(c => c.Id == coId);
        if (co == null) return null;
        var orgName = await ResolveOrgNameAsync();

        using var pdf = new LowMemPdfWriter(
            $"CERTIFICATE OF ORIGIN · {co.FormType.ToUpperInvariant()} ({co.FtaCode})",
            $"CHỨNG NHẬN XUẤT XỨ {co.CoNumber}",
            $"Đơn vị xuất khẩu: {orgName} · Nước nhập khẩu: {co.DestinationCountry}",
            $"Ngày cấp: {(co.IssuedAt ?? co.CreatedAt):dd/MM/yyyy}",
            $"MiniOrigin C/O Engine · {co.CoNumber}",
            landscape: false);

        pdf.AddKeyValueGridWithQr(
        [
            ("Số C/O", co.CoNumber),
            ("Trạng thái hồ sơ", Ui.CoStatus(co.Status).text),
            ("Mẫu C/O / FTA", $"{co.FormType} ({co.FtaCode})"),
            ("Mã lô / Sản phẩm", $"{co.LotCode} — {co.ProductName}"),
            ("Mã HS Code", co.HsCode),
            ("Tiêu chí xuất xứ", $"{co.CriterionUsed} (Ngưỡng >= {co.RvcThresholdPct:0.#}%)"),
            ("Giá trị FOB", $"${co.FobTotalValue:N2}"),
            ("RVC thực tính", $"{co.CalculatedRvcPct:0.00}%")
        ], $"https://miniorigin.app/trace/{co.LotCode}", co.CoNumber);

        pdf.AddSectionHeading("CHI TIẾT TÍNH TOÁN RVC & HIỆU QUẢ ƯU ĐÃI THUẾ QUAN");
        pdf.AddTable(
            ["Chỉ tiêu", "Giá trị", "Diễn giải pháp lý (TT 05/2018/TT-BCT)"],
            [2.0, 1.2, 3.0],
            [
                ["Tổng trị giá FOB lô hàng", $"${co.FobTotalValue:N2}", "Giá trị giao tại cảng xuất khẩu"],
                ["Nguyên liệu có xuất xứ (VOM)", $"${co.VomTotalValue:N2}", "Nguyên liệu nội địa / có C/O cộng gộp"],
                ["Nguyên liệu không xuất xứ (VNM)", $"${co.VnmTotalValue:N2}", "Linh kiện nhập khẩu ngoài khối FTA"],
                ["Tỷ lệ RVC Build-Down", $"{co.CalculatedRvcPct:0.00}%", $"Công thức ((FOB - VNM)/FOB) x 100 >= {co.RvcThresholdPct:0.#}%"],
                ["Thuế suất MFN vs FTA", $"{co.MfnDutyRatePct:0.#}% -> {co.FtaDutyRatePct:0.#}%", $"Tiết kiệm thuế dự kiến: ${co.DutySavedAmount:N2}"]
            ]);

        pdf.AddNoteBox("Xác nhận kiểm định & phê duyệt 4-mắt",
            $"Kiểm HS Code: {co.VerifiedBy ?? "—"} ({co.VerifiedAt?.ToString("dd/MM/yyyy HH:mm") ?? "—"})\nPhê duyệt xuất xứ: {co.ApprovedBy ?? "—"} ({co.ApprovedAt?.ToString("dd/MM/yyyy HH:mm") ?? "—"})\nGhi chú: {co.Notes ?? "Đạt quy tắc xuất xứ ưu đãi."}");
        pdf.AddSignatureRow("NGƯỜI KHAI XUẤT KHẨU", orgName, "CƠ QUAN CẤP C/O / COMPLIANCE", co.ApprovedBy ?? "Phòng QLXNK");
        return pdf.Finish();
    }

    public async Task<byte[]> ExportOriginBiExcelAsync()
    {
        var cos = await db.CoCertificates.OrderByDescending(c => c.Id).ToListAsync();
        var lots = await db.Lots.Include(l => l.Events).ToListAsync();
        using var wb = new XLWorkbook();

        var ws1 = wb.Worksheets.Add("ThongKe_CO_RVC");
        WriteHeader(ws1, ["Số C/O", "Mẫu C/O", "FTA", "Mã lô", "Sản phẩm", "HS Code", "FOB ($)", "VNM ($)", "RVC (%)", "Ngưỡng (%)", "Thuế MFN%", "Thuế FTA%", "Tiết kiệm ($)", "Trạng thái"],
            [18, 12, 10, 18, 28, 14, 14, 14, 10, 10, 11, 11, 15, 18]);
        for (int i = 0; i < cos.Count; i++)
        {
            var c = cos[i]; int r = i + 2;
            ws1.Cell(r, 1).Value = c.CoNumber;
            ws1.Cell(r, 2).Value = c.FormType;
            ws1.Cell(r, 3).Value = c.FtaCode;
            ws1.Cell(r, 4).Value = c.LotCode;
            ws1.Cell(r, 5).Value = c.ProductName;
            ws1.Cell(r, 6).Value = c.HsCode;
            ws1.Cell(r, 7).Value = c.FobTotalValue;
            ws1.Cell(r, 8).Value = c.VnmTotalValue;
            ws1.Cell(r, 9).Value = c.CalculatedRvcPct;
            ws1.Cell(r, 10).Value = c.RvcThresholdPct;
            ws1.Cell(r, 11).Value = c.MfnDutyRatePct;
            ws1.Cell(r, 12).Value = c.FtaDutyRatePct;
            ws1.Cell(r, 13).Value = c.DutySavedAmount;
            ws1.Cell(r, 14).Value = Ui.CoStatus(c.Status).text;
            StyleDataRow(ws1, r, 14, i % 2 == 1);
        }

        var ws2 = wb.Worksheets.Add("EPCIS_HoanThien");
        WriteHeader(ws2, ["Mã lô", "Sản phẩm", "Trạng thái lô", "Số sự kiện EPCIS", "Các giai đoạn đã ghi"],
            [20, 30, 16, 16, 48]);
        for (int i = 0; i < lots.Count; i++)
        {
            var l = lots[i]; int r = i + 2;
            ws2.Cell(r, 1).Value = l.Code;
            ws2.Cell(r, 2).Value = l.ProductName;
            ws2.Cell(r, 3).Value = Ui.Lot(l.Status).text;
            ws2.Cell(r, 4).Value = l.Events.Count;
            ws2.Cell(r, 5).Value = string.Join(" -> ", l.Events.OrderBy(e => e.Sequence).Select(e => e.BizStep).Distinct());
            StyleDataRow(ws2, r, 5, i % 2 == 1);
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> ExportOriginBiPdfAsync()
    {
        var orgName = await ResolveOrgNameAsync();
        var cos = await db.CoCertificates.OrderByDescending(c => c.Id).ToListAsync();
        var issued = cos.Where(c => c.Status == CoCertStatus.Issued).ToList();
        using var pdf = new LowMemPdfWriter(
            "MINIORIGIN BI · BÁO CÁO TUÂN THỦ XUẤT XỨ & TỐI ƯU THUẾ FTA",
            "BÁO CÁO QUẢN TRỊ C/O, ĐỘ NHẠY RVC & EPCIS COMPLIANCE",
            $"Đơn vị: {orgName} · Tổng C/O: {cos.Count} · Đã cấp: {issued.Count}",
            $"Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}",
            "MiniOrigin Compliance BI · PdfSharpCore",
            landscape: true);

        var avgRvc = cos.Where(c => c.CalculatedRvcPct > 0).Select(c => c.CalculatedRvcPct).DefaultIfEmpty(0m).Average();
        pdf.AddKpiRow(
        [
            ("Hồ sơ C/O", cos.Count.ToString()),
            ("Đã cấp chính thức", issued.Count.ToString()),
            ("RVC trung bình", $"{avgRvc:0.0}%"),
            ("Tổng FOB C/O", $"${cos.Sum(c => c.FobTotalValue):N0}"),
            ("Thuế tiết kiệm (Issued)", $"${issued.Sum(c => c.DutySavedAmount):N0}")
        ]);

        pdf.AddSectionHeading("PHÂN TÍCH ĐỘ NHẠY RVC (>=40%) & TIẾT KIỆM THUẾ THEO HỒ SƠ C/O");
        pdf.AddTable(
            ["Số C/O", "Mẫu", "Mã lô", "HS Code", "FOB ($)", "VNM ($)", "RVC (%)", "Biên độ", "Tiết kiệm ($)", "Trạng thái"],
            [1.4, 0.7, 1.3, 0.9, 0.9, 0.9, 0.7, 0.7, 0.9, 1.1],
            cos.Select(c => (IReadOnlyList<string>)new[]
            {
                c.CoNumber, c.FormType, c.LotCode, c.HsCode,
                $"${c.FobTotalValue:N0}", $"${c.VnmTotalValue:N0}",
                $"{c.CalculatedRvcPct:0.0}%", $"{c.CalculatedRvcPct - c.RvcThresholdPct:+0.0;-0.0;0.0}%",
                $"${c.DutySavedAmount:N0}", Ui.CoStatus(c.Status).text
            }).ToList());

        return pdf.Finish();
    }

    public byte[] ExportTableExcel(TableExportRequest req)
    {
        var headers = req.Headers ?? new List<string>();
        var rows = req.Rows ?? new List<List<object?>>();
        var sheetName = SanitizeSheetName(string.IsNullOrWhiteSpace(req.Title) ? "DuLieu" : req.Title);

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(sheetName);
        var widths = new double[headers.Count];
        for (int c = 0; c < headers.Count; c++)
        {
            widths[c] = req.ColumnWidths != null && c < req.ColumnWidths.Count && req.ColumnWidths[c] > 0
                ? req.ColumnWidths[c]
                : Math.Clamp((headers[c]?.Length ?? 10) + 8, 14, 40);
        }

        WriteHeader(ws, headers.ToArray(), widths);
        for (int r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            int excelRow = r + 2;
            for (int c = 0; c < headers.Count; c++)
                SetCellValue(ws.Cell(excelRow, c + 1), c < row.Count ? row[c] : null);
            StyleDataRow(ws, excelRow, headers.Count, r % 2 == 1);
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public byte[] ExportTablePdf(TableExportRequest req)
    {
        var headers = req.Headers ?? new List<string>();
        var rows = req.Rows ?? new List<List<object?>>();
        var title = string.IsNullOrWhiteSpace(req.Title) ? "BÁO CÁO DỮ LIỆU MINIORIGIN" : req.Title.Trim();
        var subtitle = string.IsNullOrWhiteSpace(req.Subtitle)
            ? $"Tổng số dòng: {rows.Count} | Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}"
            : req.Subtitle.Trim();

        using var pdf = new LowMemPdfWriter(
            "MINIORIGIN GS1 · XUẤT DỮ LIỆU BẢNG",
            title.ToUpperInvariant(),
            subtitle,
            $"Xuất lúc: {DateTime.Now:dd/MM/yyyy HH:mm}",
            "Hệ thống Truy xuất Xuất xứ GS1 MiniOrigin",
            landscape: headers.Count > 5);

        var weights = Enumerable.Range(0, headers.Count)
            .Select(i => req.ColumnWidths != null && i < req.ColumnWidths.Count && req.ColumnWidths[i] > 0 ? req.ColumnWidths[i] : 1.0)
            .ToArray();
        var strRows = rows
            .Select(r => (IReadOnlyList<string>)Enumerable.Range(0, headers.Count).Select(c => Stringify(c < r.Count ? r[c] : null)).ToArray())
            .ToList();
        pdf.AddTable(headers, weights, strRows);
        return pdf.Finish();
    }

    private async Task<string> ResolveOrgNameAsync()
    {
        var org = await db.Orgs.FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        return org?.Name ?? "MiniOrigin GS1";
    }

    private static string FormatKdeInline(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return "";
        try
        {
            var dict = JsonSerializer.Deserialize<Dictionary<string, object?>>(json);
            if (dict == null || dict.Count == 0) return "";
            return string.Join("; ", dict.Select(kv => $"{kv.Key}: {kv.Value}"));
        }
        catch
        {
            return json;
        }
    }

    private static void WriteHeader(IXLWorksheet ws, string[] headers, double[] widths)
    {
        for (int i = 0; i < headers.Length; i++)
        {
            ws.Cell(1, i + 1).Value = headers[i];
            ws.Column(i + 1).Width = i < widths.Length ? widths[i] : 18;
        }
        var range = ws.Range(1, 1, 1, headers.Length);
        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#0F766E");
        range.Style.Font.FontColor = XLColor.White;
        range.Style.Font.Bold = true;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        ws.Row(1).Height = 24;
        ws.SheetView.FreezeRows(1);
    }

    private static void StyleDataRow(IXLWorksheet ws, int rowIdx, int colCount, bool striped)
    {
        var r = ws.Range(rowIdx, 1, rowIdx, colCount);
        if (striped) r.Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
        r.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        r.Style.Border.BottomBorderColor = XLColor.FromHtml("#E2E8F0");
        r.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
    }

    private static string SanitizeSheetName(string name)
    {
        foreach (var ch in new[] { ':', '\\', '/', '?', '*', '[', ']' })
            name = name.Replace(ch, '_');
        return name.Length > 31 ? name[..31] : name;
    }

    private static void SetCellValue(IXLCell cell, object? raw)
    {
        if (raw is null) { cell.Value = ""; return; }
        if (raw is JsonElement je)
        {
            switch (je.ValueKind)
            {
                case JsonValueKind.Number when je.TryGetDecimal(out var dec): cell.Value = dec; return;
                case JsonValueKind.True: cell.Value = true; return;
                case JsonValueKind.False: cell.Value = false; return;
                case JsonValueKind.Null or JsonValueKind.Undefined: cell.Value = ""; return;
                default: cell.Value = je.ToString(); return;
            }
        }
        switch (raw)
        {
            case decimal d: cell.Value = d; break;
            case double dbl: cell.Value = dbl; break;
            case int i: cell.Value = i; break;
            case long l: cell.Value = l; break;
            case bool b: cell.Value = b; break;
            default: cell.Value = raw.ToString() ?? ""; break;
        }
    }

    private static string Stringify(object? raw)
    {
        if (raw is null) return "";
        if (raw is JsonElement je)
        {
            return je.ValueKind switch
            {
                JsonValueKind.Null or JsonValueKind.Undefined => "",
                JsonValueKind.True => "Có",
                JsonValueKind.False => "Không",
                _ => je.ToString()
            };
        }
        return raw.ToString() ?? "";
    }
}
