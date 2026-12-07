using System.Globalization;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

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
    byte[] ExportTableExcel(TableExportRequest req);
    byte[] ExportTablePdf(TableExportRequest req);
}

public sealed class OriginExportService(AppDbContext db, ITenantContext tenant) : IOriginExportService
{
    private static readonly string PdfFont = OperatingSystem.IsLinux() ? "DejaVu Sans" : "Arial";

    static OriginExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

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
        var lotMap = lots.ToDictionary(l => l.Id, l => l);

        using var wb = new XLWorkbook();

        // Sheet 1: Lô sản xuất (Lots/Batches)
        var wsLots = wb.Worksheets.Add("LoSanXuat");
        string[] lotHeaders = { "Mã lô", "Tên sản phẩm", "Xuất xứ (GLN)", "Mã GLN", "Số lượng", "ĐVT", "Trạng thái", "Số sự kiện", "Ngày tạo" };
        double[] lotWidths = { 22, 30, 28, 16, 12, 10, 14, 12, 18 };
        WriteHeader(wsLots, lotHeaders, lotWidths);
        for (int i = 0; i < lots.Count; i++)
        {
            var l = lots[i];
            int r = i + 2;
            wsLots.Cell(r, 1).Value = l.Code;
            wsLots.Cell(r, 2).Value = l.ProductName;
            wsLots.Cell(r, 3).Value = l.OriginGln?.Name ?? "—";
            wsLots.Cell(r, 4).Value = l.OriginGln?.Code ?? "—";
            wsLots.Cell(r, 5).Value = l.Quantity;
            wsLots.Cell(r, 5).Style.NumberFormat.Format = "#,##0.###";
            wsLots.Cell(r, 6).Value = l.Unit ?? "";
            wsLots.Cell(r, 7).Value = Ui.Lot(l.Status).text;
            wsLots.Cell(r, 8).Value = l.Events.Count;
            wsLots.Cell(r, 9).Value = l.CreatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            StyleDataRow(wsLots, r, lotHeaders.Length, i % 2 == 1);
        }

        // Sheet 2: Sự kiện CTE / KDE
        var wsEv = wb.Worksheets.Add("SuKien_CTE_KDE");
        string[] evHeaders = { "Mã lô", "Sản phẩm", "STT", "Sự kiện (CTE)", "Địa điểm (GLN)", "Thời gian", "Người thực hiện", "Ghi chú", "Dữ liệu KDE" };
        double[] evWidths = { 20, 26, 8, 22, 26, 18, 18, 24, 38 };
        WriteHeader(wsEv, evHeaders, evWidths);
        for (int i = 0; i < events.Count; i++)
        {
            var e = events[i];
            int r = i + 2;
            wsEv.Cell(r, 1).Value = e.Lot?.Code ?? $"#{e.LotId}";
            wsEv.Cell(r, 2).Value = e.Lot?.ProductName ?? "—";
            wsEv.Cell(r, 3).Value = e.Sequence;
            wsEv.Cell(r, 4).Value = e.CteName;
            wsEv.Cell(r, 5).Value = e.GlnName ?? "—";
            wsEv.Cell(r, 6).Value = e.EventTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            wsEv.Cell(r, 7).Value = e.Operator ?? "—";
            wsEv.Cell(r, 8).Value = e.Note ?? "";
            wsEv.Cell(r, 9).Value = FormatKdeInline(e.KdeJson);
            StyleDataRow(wsEv, r, evHeaders.Length, i % 2 == 1);
        }

        // Sheet 3: Hồ sơ Chứng nhận Xuất xứ & Phả hệ
        var wsCert = wb.Worksheets.Add("ChungNhan_XuatXu");
        string[] certHeaders = { "Mã lô", "Sản phẩm", "Xuất xứ GLN", "Địa chỉ GLN", "Chuỗi CTE đã ghi", "Lô nguyên liệu cha", "Tình trạng chứng nhận" };
        double[] certWidths = { 22, 28, 26, 30, 18, 26, 20 };
        WriteHeader(wsCert, certHeaders, certWidths);
        for (int i = 0; i < lots.Count; i++)
        {
            var l = lots[i];
            int r = i + 2;
            var parentCodes = links
                .Where(x => x.ChildLotId == l.Id && lotMap.ContainsKey(x.ParentLotId))
                .Select(x => lotMap[x.ParentLotId].Code);
            var certStatus = l.Status == LotStatus.Recalled
                ? "Thu hồi / Cảnh báo"
                : l.Events.Count > 0 ? "Đủ điều kiện cấp" : "Chưa có sự kiện";

            wsCert.Cell(r, 1).Value = l.Code;
            wsCert.Cell(r, 2).Value = l.ProductName;
            wsCert.Cell(r, 3).Value = l.OriginGln?.Name ?? "—";
            wsCert.Cell(r, 4).Value = l.OriginGln?.Address ?? "—";
            wsCert.Cell(r, 5).Value = l.Events.Count;
            wsCert.Cell(r, 6).Value = string.Join(", ", parentCodes);
            wsCert.Cell(r, 7).Value = certStatus;
            StyleDataRow(wsCert, r, certHeaders.Length, i % 2 == 1);
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> ExportOriginPdfAsync()
    {
        var orgName = await ResolveOrgNameAsync();
        var lots = await db.Lots
            .Include(l => l.OriginGln)
            .Include(l => l.Events)
            .OrderByDescending(l => l.Id)
            .ToListAsync();
        var ctes = await db.Ctes.Include(c => c.Kdes).OrderBy(c => c.Ordinal).ToListAsync();
        var glns = await db.Glns.OrderBy(g => g.Name).ToListAsync();
        var events = await db.Events.Include(e => e.Lot).OrderByDescending(e => e.EventTime).Take(50).ToListAsync();

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(22);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(8.5f).FontColor("#1E293B"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("BÁO CÁO TRUY XUẤT XUẤT XỨ & CHUỖI CUNG ỨNG CTE/KDE").FontSize(14).Bold().FontColor("#0F766E");
                            c.Item().Text($"Đơn vị: {orgName}  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}").FontSize(8.5f).FontColor("#475569");
                        });
                        row.ConstantItem(240).AlignRight().Column(c =>
                        {
                            c.Item().AlignRight().Text("MiniOrigin GS1 Traceability").FontSize(9).Bold().FontColor("#0F766E");
                            c.Item().AlignRight().Text($"Lô: {lots.Count}  |  CTE: {ctes.Count}  |  GLN: {glns.Count}  |  Sự kiện: {events.Count}").FontSize(8).FontColor("#64748B");
                        });
                    });
                    col.Item().PaddingTop(6).LineHorizontal(1.2f).LineColor("#0F766E");
                });

                page.Content().PaddingTop(8).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Text("1. Danh sách Lô sản xuất & Xuất xứ GS1 (GLN)").FontSize(10).Bold().FontColor("#0F766E");
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(110);
                            cols.RelativeColumn(2f);
                            cols.RelativeColumn(1.8f);
                            cols.ConstantColumn(75);
                            cols.ConstantColumn(55);
                            cols.ConstantColumn(75);
                        });
                        table.Header(h =>
                        {
                            foreach (var t in new[] { "Mã lô", "Sản phẩm", "Xuất xứ GLN", "Số lượng", "Sự kiện", "Trạng thái" })
                                h.Cell().Background("#0F766E").Padding(5).Text(t).FontColor("#FFFFFF").Bold().FontSize(8);
                        });
                        for (int i = 0; i < lots.Count; i++)
                        {
                            var l = lots[i];
                            var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(l.Code).Bold();
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(l.ProductName);
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(l.OriginGln?.Name ?? "—");
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).AlignRight().Text($"{l.Quantity:0.###} {l.Unit}");
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).AlignRight().Text(l.Events.Count.ToString());
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(Ui.Lot(l.Status).text);
                        }
                    });

                    if (events.Count > 0)
                    {
                        col.Item().PaddingTop(6).Text($"2. Nhật ký sự kiện chuỗi cung ứng CTE/KDE ({events.Count} gần nhất)").FontSize(10).Bold().FontColor("#0F766E");
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(95);
                                cols.RelativeColumn(1.2f);
                                cols.RelativeColumn(1.4f);
                                cols.ConstantColumn(85);
                                cols.RelativeColumn(2f);
                            });
                            table.Header(h =>
                            {
                                foreach (var t in new[] { "Mã lô", "Sự kiện (CTE)", "Địa điểm (GLN)", "Thời gian", "Dữ liệu KDE" })
                                    h.Cell().Background("#0F766E").Padding(5).Text(t).FontColor("#FFFFFF").Bold().FontSize(8);
                            });
                            for (int i = 0; i < events.Count; i++)
                            {
                                var e = events[i];
                                var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(e.Lot?.Code ?? $"#{e.LotId}");
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(e.CteName).Bold();
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(e.GlnName ?? "—");
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(e.EventTime.ToString("dd/MM/yyyy HH:mm"));
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(FormatKdeInline(e.KdeJson));
                            }
                        });
                    }
                });

                page.Footer().Row(r =>
                {
                    r.RelativeItem().Text("Hệ thống Truy xuất Xuất xứ GS1 MiniOrigin").FontSize(7.5f).FontColor("#64748B");
                    r.ConstantItem(120).AlignRight().Text(x =>
                    {
                        x.Span("Trang ").FontSize(7.5f).FontColor("#64748B");
                        x.CurrentPageNumber().FontSize(7.5f).FontColor("#64748B");
                        x.Span(" / ").FontSize(7.5f).FontColor("#64748B");
                        x.TotalPages().FontSize(7.5f).FontColor("#64748B");
                    });
                });
            });
        });

        return doc.GeneratePdf();
    }

    public async Task<byte[]?> ExportLotCertificatePdfAsync(int lotId)
    {
        var lot = await db.Lots
            .Include(l => l.OriginGln)
            .Include(l => l.Events)
            .FirstOrDefaultAsync(l => l.Id == lotId);

        if (lot == null) return null;

        var orgName = await ResolveOrgNameAsync();
        var parentIds = await db.LotLinks.Where(x => x.ChildLotId == lotId).Select(x => x.ParentLotId).ToListAsync();
        var parents = await db.Lots.Include(p => p.OriginGln).Where(p => parentIds.Contains(p.Id)).ToListAsync();
        var orderedEvents = lot.Events.OrderBy(e => e.Sequence).ThenBy(e => e.EventTime).ToList();

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(9).FontColor("#1E293B"));

                page.Header().Column(col =>
                {
                    col.Item().Text("HỒ SƠ CHỨNG NHẬN XUẤT XỨ & CHUỖI SỰ KIỆN LÔ HÀNG").FontSize(13.5f).Bold().FontColor("#0F766E");
                    col.Item().Text($"Mã lô GS1: {lot.Code}  |  Sản phẩm: {lot.ProductName}").FontSize(10.5f).Bold().FontColor("#0F172A");
                    col.Item().Text($"Đơn vị quản lý: {orgName}  |  Ngày cấp hồ sơ: {DateTime.Now:dd/MM/yyyy HH:mm}").FontSize(8).FontColor("#64748B");
                    col.Item().PaddingTop(6).LineHorizontal(1.2f).LineColor("#0F766E");
                });

                page.Content().PaddingTop(10).Column(col =>
                {
                    col.Spacing(10);

                    col.Item().Text("I. Thông tin định danh Lô hàng & Xuất xứ GS1").FontSize(10).Bold().FontColor("#0F766E");
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(110);
                            cols.RelativeColumn();
                            cols.ConstantColumn(110);
                            cols.RelativeColumn();
                        });
                        AddKvPair(table, "Mã lô GS1", lot.Code, "Trạng thái lô", Ui.Lot(lot.Status).text);
                        AddKvPair(table, "Tên sản phẩm", lot.ProductName, "Số lượng", $"{lot.Quantity:0.###} {lot.Unit}");
                        AddKvPair(table, "Địa điểm GLN", lot.OriginGln?.Name ?? "—", "Mã GLN-13", lot.OriginGln?.Code ?? "—");
                        AddKvPair(table, "Địa chỉ xuất xứ", lot.OriginGln?.Address ?? "—", "Ngày khởi tạo", lot.CreatedAt.ToString("dd/MM/yyyy HH:mm"));
                    });

                    col.Item().Text($"II. Phả hệ nguyên liệu đầu vào ({parents.Count})").FontSize(10).Bold().FontColor("#0F766E");
                    if (parents.Count == 0)
                    {
                        col.Item().Text("Lô nguyên liệu gốc (không có lô đầu vào).").Italic().FontColor("#64748B");
                    }
                    else
                    {
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(120);
                                cols.RelativeColumn(1.8f);
                                cols.RelativeColumn(1.6f);
                                cols.ConstantColumn(80);
                            });
                            table.Header(h =>
                            {
                                foreach (var t in new[] { "Mã lô cha", "Sản phẩm đầu vào", "Xuất xứ GLN", "Trạng thái" })
                                    h.Cell().Background("#0F766E").Padding(5).Text(t).FontColor("#FFFFFF").Bold().FontSize(8);
                            });
                            foreach (var p in parents)
                            {
                                table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(p.Code).Bold();
                                table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(p.ProductName);
                                table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(p.OriginGln?.Name ?? "—");
                                table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(Ui.Lot(p.Status).text);
                            }
                        });
                    }

                    col.Item().Text($"III. Chuỗi sự kiện kiểm soát trọng yếu CTE & KDE ({orderedEvents.Count})").FontSize(10).Bold().FontColor("#0F766E");
                    if (orderedEvents.Count == 0)
                    {
                        col.Item().Text("Chưa ghi nhận sự kiện chuỗi cung ứng cho lô này.").Italic().FontColor("#64748B");
                    }
                    else
                    {
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(28);
                                cols.RelativeColumn(1.3f);
                                cols.RelativeColumn(1.3f);
                                cols.ConstantColumn(82);
                                cols.RelativeColumn(2.1f);
                            });
                            table.Header(h =>
                            {
                                foreach (var t in new[] { "#", "Sự kiện CTE", "Địa điểm GLN", "Thời gian", "Thông số KDE & Ghi chú" })
                                    h.Cell().Background("#0F766E").Padding(5).Text(t).FontColor("#FFFFFF").Bold().FontSize(8);
                            });
                            for (int i = 0; i < orderedEvents.Count; i++)
                            {
                                var e = orderedEvents[i];
                                var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                                var kdeText = FormatKdeInline(e.KdeJson);
                                var detail = string.IsNullOrWhiteSpace(e.Note) ? kdeText : $"{kdeText} ({e.Note})";
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text((i + 1).ToString());
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(e.CteName).Bold();
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(e.GlnName ?? "—");
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(e.EventTime.ToString("dd/MM/yyyy HH:mm"));
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(string.IsNullOrWhiteSpace(detail) ? "—" : detail);
                            }
                        });
                    }
                });

                page.Footer().Row(r =>
                {
                    r.RelativeItem().Text("Chứng nhận Truy xuất Nguồn gốc GS1 — MiniOrigin").FontSize(7.5f).FontColor("#64748B");
                    r.ConstantItem(120).AlignRight().Text(x =>
                    {
                        x.Span("Trang ").FontSize(7.5f).FontColor("#64748B");
                        x.CurrentPageNumber().FontSize(7.5f).FontColor("#64748B");
                        x.Span(" / ").FontSize(7.5f).FontColor("#64748B");
                        x.TotalPages().FontSize(7.5f).FontColor("#64748B");
                    });
                });
            });
        });

        return doc.GeneratePdf();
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
            ? $"Tổng số dòng: {rows.Count}  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}"
            : req.Subtitle.Trim();

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(headers.Count > 6 ? PageSizes.A4.Landscape() : PageSizes.A4);
                page.Margin(22);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(8.5f).FontColor("#1E293B"));

                page.Header().Column(col =>
                {
                    col.Item().Text(title).FontSize(13).Bold().FontColor("#0F766E");
                    col.Item().Text(subtitle).FontSize(8).FontColor("#64748B");
                    col.Item().PaddingTop(5).LineHorizontal(1.2f).LineColor("#0F766E");
                });

                page.Content().PaddingTop(8).Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        for (int i = 0; i < headers.Count; i++)
                        {
                            if (req.ColumnWidths != null && i < req.ColumnWidths.Count && req.ColumnWidths[i] > 0)
                                cols.RelativeColumn((float)req.ColumnWidths[i]);
                            else
                                cols.RelativeColumn();
                        }
                    });
                    table.Header(h =>
                    {
                        foreach (var hdr in headers)
                            h.Cell().Background("#0F766E").Padding(5).Text(hdr).FontColor("#FFFFFF").Bold().FontSize(8);
                    });
                    for (int r = 0; r < rows.Count; r++)
                    {
                        var row = rows[r];
                        var bg = r % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                        for (int c = 0; c < headers.Count; c++)
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(Stringify(c < row.Count ? row[c] : null));
                    }
                });

                page.Footer().Row(r =>
                {
                    r.RelativeItem().Text("Hệ thống Truy xuất Xuất xứ GS1 MiniOrigin").FontSize(7.5f).FontColor("#64748B");
                    r.ConstantItem(120).AlignRight().Text(x =>
                    {
                        x.Span("Trang ").FontSize(7.5f).FontColor("#64748B");
                        x.CurrentPageNumber().FontSize(7.5f).FontColor("#64748B");
                        x.Span(" / ").FontSize(7.5f).FontColor("#64748B");
                        x.TotalPages().FontSize(7.5f).FontColor("#64748B");
                    });
                });
            });
        });

        return doc.GeneratePdf();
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

    private static void AddKvPair(TableDescriptor table, string k1, string v1, string k2, string v2)
    {
        table.Cell().Background("#F1F5F9").Border(0.5f).BorderColor("#CBD5E1").Padding(4).Text(k1).Bold().FontSize(8);
        table.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(4).Text(v1).FontSize(8.5f);
        table.Cell().Background("#F1F5F9").Border(0.5f).BorderColor("#CBD5E1").Padding(4).Text(k2).Bold().FontSize(8);
        table.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(4).Text(v2).FontSize(8.5f);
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
                case JsonValueKind.Number when je.TryGetDecimal(out var dec):
                    cell.Value = dec;
                    return;
                case JsonValueKind.True:
                    cell.Value = true;
                    return;
                case JsonValueKind.False:
                    cell.Value = false;
                    return;
                case JsonValueKind.Null:
                case JsonValueKind.Undefined:
                    cell.Value = "";
                    return;
                default:
                    cell.Value = je.ToString();
                    return;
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
