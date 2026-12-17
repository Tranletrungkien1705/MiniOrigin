using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniOrigin.Services;

namespace MiniOrigin.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/export")]
public class ExportController(IOriginExportService svc) : ControllerBase
{
    private const string XlsxMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string PdfMime = "application/pdf";

    [HttpGet("origin.xlsx")]
    public async Task<IActionResult> ExportOriginExcel()
    {
        var bytes = await svc.ExportOriginExcelAsync();
        return File(bytes, XlsxMime, $"MiniOrigin-Traceability-{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet("origin.pdf")]
    public async Task<IActionResult> ExportOriginPdf()
    {
        var bytes = await svc.ExportOriginPdfAsync();
        return File(bytes, PdfMime, $"MiniOrigin-Traceability-{DateTime.Now:yyyyMMdd}.pdf");
    }

    [HttpGet("lots/{id:int}/certificate.pdf")]
    public async Task<IActionResult> ExportLotCertificatePdf(int id)
    {
        var bytes = await svc.ExportLotCertificatePdfAsync(id);
        if (bytes == null) return NotFound(new { error = "Không tìm thấy lô sản xuất." });
        return File(bytes, PdfMime, $"MiniOrigin-Certificate-{id}.pdf");
    }

    [HttpGet("co/{id:int}/certificate.pdf")]
    public async Task<IActionResult> ExportCoCertificatePdf(int id)
    {
        var bytes = await svc.ExportCoCertificatePdfAsync(id);
        if (bytes == null) return NotFound(new { error = "Không tìm thấy hồ sơ C/O." });
        return File(bytes, PdfMime, $"MiniOrigin-CO-{id}.pdf");
    }

    [HttpGet("co/{id:int}/dossier.pdf")]
    public async Task<IActionResult> ExportCoDossierPdf(int id)
    {
        var bytes = await svc.ExportCoDossierPdfAsync(id);
        if (bytes == null) return NotFound(new { error = "Không tìm thấy hồ sơ C/O." });
        return File(bytes, PdfMime, $"MiniOrigin-CO-Dossier-{id}.pdf");
    }

    [HttpGet("co/{id:int}/ecosys.xml")]
    public async Task<IActionResult> ExportCoEcosysXml(int id)
    {
        var xml = await svc.ExportCoEcosysXmlAsync(id);
        if (xml == null) return NotFound(new { error = "Không tìm thấy hồ sơ C/O." });
        return Content(xml, "application/xml; charset=utf-8");
    }

    [HttpGet("customs.xlsx")]
    public async Task<IActionResult> ExportCustomsExcel()
    {
        var bytes = await svc.ExportCustomsExcelAsync();
        return File(bytes, XlsxMime, $"MiniOrigin-Customs-{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet("bi.xlsx")]
    public async Task<IActionResult> ExportBiExcel()
    {
        var bytes = await svc.ExportOriginBiExcelAsync();
        return File(bytes, XlsxMime, $"MiniOrigin-BI-{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet("bi.pdf")]
    public async Task<IActionResult> ExportBiPdf()
    {
        var bytes = await svc.ExportOriginBiPdfAsync();
        return File(bytes, PdfMime, $"MiniOrigin-BI-{DateTime.Now:yyyyMMdd}.pdf");
    }

    [HttpPost("table.xlsx")]
    public IActionResult ExportTableExcel([FromBody] TableExportRequest req)
    {
        if (req.Headers == null || req.Headers.Count == 0)
            return BadRequest(new { error = "Cần danh sách cột Headers." });
        var bytes = svc.ExportTableExcel(req);
        var fname = string.IsNullOrWhiteSpace(req.FileName) ? "miniorigin-export.xlsx" : EnsureExt(req.FileName, ".xlsx");
        return File(bytes, XlsxMime, fname);
    }

    [HttpPost("table.pdf")]
    public IActionResult ExportTablePdf([FromBody] TableExportRequest req)
    {
        if (req.Headers == null || req.Headers.Count == 0)
            return BadRequest(new { error = "Cần danh sách cột Headers." });
        var bytes = svc.ExportTablePdf(req);
        var fname = string.IsNullOrWhiteSpace(req.FileName) ? "miniorigin-export.pdf" : EnsureExt(req.FileName, ".pdf");
        return File(bytes, PdfMime, fname);
    }

    private static string EnsureExt(string name, string ext)
        => name.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ? name : name + ext;
}
