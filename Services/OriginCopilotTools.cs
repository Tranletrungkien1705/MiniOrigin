using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;
using VinaCore.Core;
using VinaCore.Core.Copilot;

namespace MiniOrigin.Services;

public static class OriginPlatformRegistration
{
    public static IServiceCollection AddMiniOriginVinaPlatform(this IServiceCollection services, string connectionString)
    {
        services.AddDataProtection();
        services.AddSingleton<IVinaCopilotTool, OriginEvaluateFtaRvcTool>();
        services.AddSingleton<IVinaCopilotTool, OriginLookupHsCodeTariffTool>();
        services.AddSingleton<IVinaCopilotTool, OriginCreateCoDossierDraftTool>();
        services.AddSingleton<IVinaCopilotTool, OriginListCustoms30dCoDebtTool>();

        services.AddVinaCorePlatform(opts =>
        {
            opts.ConnectionString = connectionString;
            opts.SystemCode = "MiniOrigin";
            opts.GeminiModel = VinaGeminiOpenAiClient.DefaultGeminiModel;
            opts.Persona = new VinaCopilotPersona(
                BotName: "OriginCopilot",
                SystemCode: "MiniOrigin",
                RoleTitle: "Trợ lý Xuất nhập khẩu, Hải quan & Quy tắc Xuất xứ FTA",
                WelcomeMessage: "Xin chào! Tôi là OriginCopilot — trợ lý truy xuất nguồn gốc GS1 & chứng nhận xuất xứ C/O FTA. Tôi hỗ trợ kiểm tra quy tắc RVC đa FTA (ATIGA/ACFTA/AKFTA/EVFTA), tra cứu biểu thuế & hạn ngạch HS Code, theo dõi nợ C/O 30 ngày và khởi tạo hồ sơ C/O nháp (có Thẻ Xác Nhận).",
                SuggestedPrompts:
                [
                    "Kiểm tra quy tắc RVC đa FTA (ATIGA, ACFTA, EVFTA) cho sản phẩm SP-DEN-01",
                    "Tra cứu biểu thuế và hạn ngạch mã HS Code",
                    "Danh sách tờ khai hải quan đang nợ C/O 30 ngày",
                    "Tạo hồ sơ C/O nháp Form E (ACFTA) cho lô GAO-ST25-2026-A xuất sang CN"
                ],
                SystemInstruction: "Luôn gọi tool nghiệp vụ MiniOrigin để đánh giá RVC đa FTA, tra cứu biểu thuế HS Code, liệt kê nợ C/O 30 ngày hoặc khởi tạo hồ sơ C/O nháp (luôn qua Confirm Card).");
            opts.ResolveActor = OriginActorAuth.ResolveActor;
        });

        return services;
    }
}

public static class OriginActorAuth
{
    public const string SessionCookieName = "vc_origin_session";
    private const string SessionPurpose = "MiniOrigin.WorkspaceSession.v1";

    private sealed record OriginWorkspaceSession(string UserId, string? Email, string FullName, string Role, long Exp);

    public static CopilotActorContext ResolveActor(HttpContext http)
    {
        var tenantId = http.RequestServices.GetService<ITenantContext>()?.OrgId.ToString()
            ?? TenantContext.DefaultOrgId.ToString();

        var user = http.User;
        if (user.Identity?.IsAuthenticated == true)
        {
            var uid = user.FindFirstValue("sub")
                ?? user.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? user.FindFirstValue("email")
                ?? user.Identity.Name
                ?? "authenticated-user";
            var email = user.FindFirstValue("email") ?? user.FindFirstValue(ClaimTypes.Email);
            var fullName = user.FindFirstValue("name") ?? user.FindFirstValue(ClaimTypes.Name) ?? email ?? uid;
            var rawRoles = user.FindAll(ClaimTypes.Role)
                .Concat(user.FindAll("role"))
                .Concat(user.FindAll("roles"))
                .SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var mappedRoles = rawRoles.Count > 0
                ? rawRoles.SelectMany(MapRole).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                : ["Hải quan"];

            return new CopilotActorContext(
                UserId: uid,
                Email: email,
                FullName: fullName,
                Roles: mappedRoles,
                TenantId: tenantId,
                IpAddress: http.Connection.RemoteIpAddress?.ToString());
        }

        if (http.Request.Cookies.TryGetValue(SessionCookieName, out var token) && !string.IsNullOrWhiteSpace(token))
        {
            try
            {
                var dp = http.RequestServices.GetService<IDataProtectionProvider>()
                    ?? DataProtectionProvider.Create("MiniOrigin");
                var json = dp.CreateProtector(SessionPurpose).Unprotect(token);
                var payload = JsonSerializer.Deserialize<OriginWorkspaceSession>(json);
                if (payload is not null && payload.Exp > DateTimeOffset.UtcNow.ToUnixTimeSeconds())
                {
                    return new CopilotActorContext(
                        UserId: payload.UserId,
                        Email: payload.Email,
                        FullName: payload.FullName,
                        Roles: MapRole(payload.Role),
                        TenantId: tenantId,
                        IpAddress: http.Connection.RemoteIpAddress?.ToString());
                }
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("[VinaCore] Suppressed error: {0}", ex.Message); }
        }

        return new CopilotActorContext(
            UserId: "guest",
            Email: null,
            FullName: "Khách truy cập",
            Roles: ["Guest"],
            TenantId: tenantId,
            IpAddress: http.Connection.RemoteIpAddress?.ToString());
    }

    public static string ProtectSessionCookie(IDataProtectionProvider provider, string userId, string? email, string fullName, string role)
    {
        var payload = new OriginWorkspaceSession(
            userId,
            email,
            fullName,
            role,
            DateTimeOffset.UtcNow.AddHours(12).ToUnixTimeSeconds());
        return provider.CreateProtector(SessionPurpose).Protect(JsonSerializer.Serialize(payload));
    }

    public static IReadOnlyList<string> MapRole(string? role) => (role ?? "").Trim().ToLowerInvariant() switch
    {
        "admin" => ["Admin", "Xuất nhập khẩu", "Hải quan"],
        "xuat nhap khau" or "xuất nhập khẩu" or "xnk" or "exporter" => ["Xuất nhập khẩu", "Hải quan"],
        "hai quan" or "hải quan" or "customs" => ["Hải quan"],
        _ => ["Guest"]
    };
}

internal static partial class OriginToolHelpers
{
    public static void ApplyTenant(IServiceScope scope, CopilotActorContext actor)
    {
        if (Guid.TryParse(actor.TenantId, out var orgId))
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().OrgId = orgId;
        }
    }

    public static string Arg(IReadOnlyDictionary<string, object?> args, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (args.TryGetValue(k, out var val) && val is not null)
            {
                var s = val.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(s)) return s;
            }
        }
        return string.Empty;
    }

    public static decimal ArgDecimal(IReadOnlyDictionary<string, object?> args, decimal fallback, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (args.TryGetValue(k, out var val) && val is not null &&
                decimal.TryParse(val.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var num) && num > 0)
            {
                return num;
            }
        }
        return fallback;
    }

    public static string? ExtractHsCode(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var m = HsCodeRegex().Match(raw);
        return m.Success ? m.Value : null;
    }

    public static string? ExtractFtaCode(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var m = FtaRegex().Match(raw);
        return m.Success ? m.Value.ToUpperInvariant() : null;
    }

    public static string? ExtractCode(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var m = LotOrProductCodeRegex().Match(raw);
        return m.Success ? m.Value.ToUpperInvariant() : null;
    }

    public static string ResolveCode(IReadOnlyDictionary<string, object?> args, string query, params string[] keys)
    {
        var code = Arg(args, keys);
        var fromQuery = ExtractCode(query);
        if (!string.IsNullOrWhiteSpace(fromQuery) &&
            (string.IsNullOrWhiteSpace(code) || fromQuery.StartsWith(code + "-", StringComparison.OrdinalIgnoreCase) || fromQuery.StartsWith(code + "_", StringComparison.OrdinalIgnoreCase)))
        {
            return fromQuery;
        }
        return code;
    }

    [GeneratedRegex(@"\b\d{4}(?:\.\d{2}(?:\.\d{2})?)?\b")]
    private static partial Regex HsCodeRegex();

    [GeneratedRegex(@"\b(?:ATIGA|ACFTA|AKFTA|EVFTA|RCEP|VKFTA)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FtaRegex();

    [GeneratedRegex(@"\b(?:SP|GAO|LUA|CAFE|LOT)[-_][A-Z0-9_-]{2,20}\b", RegexOptions.IgnoreCase)]
    private static partial Regex LotOrProductCodeRegex();
}

public sealed class OriginEvaluateFtaRvcTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "evaluate_fta_rvc_rules";
    public string DisplayName => "Đánh giá quy tắc RVC đa FTA";
    public string Description => "Chạy bộ tính xuất xứ đa FTA (ATIGA, ACFTA, AKFTA, EVFTA, RCEP) gồm Build-Down, Build-Up, CTH và mức thuế tiết kiệm trên sản phẩm hoặc lô thật.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Xuất nhập khẩu", "Hải quan", "Admin"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("code", "string", "Mã sản phẩm (VD: SP-DEN-01) hoặc mã lô (tùy chọn)", false),
        new("hsCode", "string", "Mã HS Code (tùy chọn)", false),
        new("query", "string", "Yêu cầu kiểm tra FTA / RVC", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
        ["rvc", "da fta", "quy tac rvc", "quy tac xuat xu", "tinh rvc", "kiem tra rvc", "cong gop", "danh gia fta", "evaluate"];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        OriginToolHelpers.ApplyTenant(scope, actor);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var svc = scope.ServiceProvider.GetRequiredService<IOriginService>();

        var query = OriginToolHelpers.Arg(arguments, "query");
        var token = OriginToolHelpers.ResolveCode(arguments, query, "code");
        var hsCode = OriginToolHelpers.Arg(arguments, "hsCode");
        if (string.IsNullOrWhiteSpace(hsCode))
        {
            hsCode = OriginToolHelpers.ExtractHsCode(query) ?? string.Empty;
        }

        Product? prod = null;
        Lot? lot = null;

        if (!string.IsNullOrWhiteSpace(token))
        {
            prod = await db.Products.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Code == token || EF.Functions.Like(p.Name, $"%{token}%"), ct);
            if (prod is null)
            {
                lot = await db.Lots.AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Code == token || EF.Functions.Like(l.ProductName, $"%{token}%"), ct);
            }
        }

        if (prod is null && lot is null)
        {
            var prodWithBomId = await db.BomItems.AsNoTracking().Select(b => b.ProductId).FirstOrDefaultAsync(ct);
            prod = prodWithBomId > 0
                ? await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == prodWithBomId, ct)
                : await db.Products.AsNoTracking().OrderBy(p => p.Id).FirstOrDefaultAsync(ct);
        }

        var evalObj = await svc.EvaluateMultiFtaRvcAsync(new EvaluateMultiFtaRvcReq(
            ProductId: prod?.Id,
            LotId: lot?.Id,
            HsCode: string.IsNullOrWhiteSpace(hsCode) ? null : hsCode,
            FobTotal: 0m,
            VnmTotal: null,
            VomTotal: null,
            LaborOverheadProfitUsd: 0m,
            ImportCostShockPct: 0m,
            ApplyCumulation: true));

        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(evalObj));
        var root = doc.RootElement;
        var pName = root.GetProperty("productName").GetString() ?? "Sản phẩm";
        var pCode = root.TryGetProperty("productCode", out var pcEl) && pcEl.ValueKind == JsonValueKind.String ? pcEl.GetString() : prod?.Code;
        var effHs = root.GetProperty("hsCode").GetString() ?? "—";
        var fobTotal = root.GetProperty("fobTotal").GetDecimal();

        var rows = new List<IReadOnlyList<string>>();
        int qualifiedCount = 0;

        foreach (var ev in root.GetProperty("evaluations").EnumerateArray())
        {
            var qualified = ev.GetProperty("qualified").GetBoolean();
            if (qualified) qualifiedCount++;

            rows.Add([
                $"{ev.GetProperty("ftaCode").GetString()} ({ev.GetProperty("formName").GetString()})",
                $"{ev.GetProperty("rvcBuildDownPct").GetDecimal():N1}% / {ev.GetProperty("thresholdPct").GetDecimal():N0}%",
                $"{ev.GetProperty("rvcBuildUpPct").GetDecimal():N1}%",
                qualified ? "Đạt ưu đãi" : "Chưa đạt",
                ev.GetProperty("criterionMatched").GetString() ?? "—",
                $"{ev.GetProperty("ftaRatePct").GetDecimal():N1}% (MFN {ev.GetProperty("mfnRatePct").GetDecimal():N1}%)",
                $"${ev.GetProperty("dutySavedUsd").GetDecimal():N2}"
            ]);
        }

        return new CopilotToolResult(
            Summary: $"Đánh giá quy tắc xuất xứ cho **{pName}** ({pCode ?? effHs}, FOB ${fobTotal:N2}): {qualifiedCount}/{rows.Count} hiệp định FTA đạt ngưỡng ưu đãi.",
            Table: rows.Count > 0
                ? new CopilotTableData($"Ma trận RVC Đa FTA — {pName}", ["FTA (Form)", "RVC BD / Ngưỡng", "RVC BU", "Kết quả", "Tiêu chí", "Thuế FTA/MFN", "Tiết kiệm"], rows)
                : null,
            ExportLinks:
            [
                new CopilotExportLink("Xuất Excel Origin BI", "xlsx", "/api/v1/export/bi.xlsx"),
                new CopilotExportLink("In PDF Origin BI", "pdf", "/api/v1/export/bi.pdf")
            ],
            EntityCode: pCode ?? effHs);
    }
}

public sealed class OriginLookupHsCodeTariffTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "lookup_hs_code_tariff";
    public string DisplayName => "Tra cứu biểu thuế & Hạn ngạch HS Code";
    public string Description => "Tra cứu thuế suất MFN và ưu đãi FTA (ATIGA, ACFTA, AKFTA, EVFTA), hạn ngạch thuế quan (Quota) và quy tắc PSR theo mã HS.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Xuất nhập khẩu", "Hải quan", "Admin", "Guest"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("hsCode", "string", "Mã HS Code hoặc từ khóa mô tả (tùy chọn)", false),
        new("ftaCode", "string", "Hiệp định FTA (ATIGA, ACFTA, AKFTA, EVFTA)", false),
        new("fobValue", "number", "Trị giá lô hàng FOB USD để ước tính thuế tiết kiệm", false),
        new("query", "string", "Từ khóa tra cứu HS Code", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
        ["hs code", "ma hs", "bieu thue", "thue suat", "mfn", "han ngach", "quota", "tariff", "tra cuu hs", "psr"];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        OriginToolHelpers.ApplyTenant(scope, actor);
        var svc = scope.ServiceProvider.GetRequiredService<IOriginService>();

        var query = OriginToolHelpers.Arg(arguments, "query");
        var hs = OriginToolHelpers.Arg(arguments, "hsCode", "code");
        if (string.IsNullOrWhiteSpace(hs))
        {
            hs = OriginToolHelpers.ExtractHsCode(query) ?? string.Empty;
        }
        var fta = OriginToolHelpers.Arg(arguments, "ftaCode");
        if (string.IsNullOrWhiteSpace(fta))
        {
            fta = OriginToolHelpers.ExtractFtaCode(query) ?? "ACFTA";
        }
        var fob = OriginToolHelpers.ArgDecimal(arguments, 10_000m, "fobValue");

        var items = await svc.LookupHsTariffAsync(string.IsNullOrWhiteSpace(hs) ? null : hs, fta, fob);
        var rows = new List<IReadOnlyList<string>>();

        foreach (var item in items.Take(10))
        {
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(item));
            var r = doc.RootElement;
            var hasQuota = r.GetProperty("HasTariffQuota").GetBoolean();
            var quotaRem = r.GetProperty("quotaRemainingTon").GetDecimal();
            var quotaStr = hasQuota ? $"Còn {quotaRem:N0} tấn" : "Không hạn ngạch";

            rows.Add([
                r.GetProperty("HsCode").GetString() ?? "—",
                r.GetProperty("DescriptionVi").GetString() ?? "—",
                $"{r.GetProperty("MfnTaxRatePct").GetDecimal():N1}%",
                $"{r.GetProperty("AtigaTaxPct").GetDecimal():N1}%",
                $"{r.GetProperty("AcftaTaxPct").GetDecimal():N1}%",
                $"{r.GetProperty("EvftaTaxPct").GetDecimal():N1}%",
                quotaStr,
                r.GetProperty("PsrRule").GetString() ?? "—"
            ]);
        }

        return new CopilotToolResult(
            Summary: rows.Count > 0
                ? $"Tìm thấy {items.Count} mã HS Code trong danh mục PSR (FOB tham chiếu ${fob:N0}, ưu tiên đối chiếu {fta})."
                : $"Không tìm thấy mã HS phù hợp với '{hs}'.",
            Table: rows.Count > 0
                ? new CopilotTableData("Biểu thuế HS Code & Hạn ngạch FTA", ["Mã HS", "Mô tả", "MFN", "ATIGA", "ACFTA", "EVFTA", "Hạn ngạch", "Quy tắc PSR"], rows)
                : null,
            ExportLinks:
            [
                new CopilotExportLink("Xuất Excel Master", "xlsx", "/api/v1/export/origin.xlsx"),
                new CopilotExportLink("In PDF Master", "pdf", "/api/v1/export/origin.pdf")
            ],
            EntityCode: rows.FirstOrDefault()?[0]);
    }
}

public sealed class OriginCreateCoDossierDraftTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "create_co_dossier_draft";
    public string DisplayName => "Khởi tạo hồ sơ C/O nháp (Form D / Form E / EUR.1)";
    public string Description => "Tạo mới hồ sơ Chứng nhận Xuất xứ C/O ở trạng thái Draft gắn với Lô sản xuất và Hiệp định FTA (yêu cầu Thẻ Xác Nhận).";
    public CopilotAccessMode AccessMode => CopilotAccessMode.Mutating;
    public IReadOnlyList<string> AllowedRoles => ["Xuất nhập khẩu", "Admin"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("lotCode", "string", "Mã lô sản xuất (VD: GAO-ST25-2026-A)", false),
        new("ftaCode", "string", "Mã hiệp định FTA (ATIGA, ACFTA, AKFTA, EVFTA, RCEP)", false),
        new("destinationCountry", "string", "Mã quốc gia nhập khẩu (VD: CN, SG, EU, KR)", false),
        new("query", "string", "Yêu cầu khởi tạo hồ sơ C/O", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
        ["tao ho so c/o", "tao c/o", "tao co", "ho so co", "form e", "form d", "eur.1", "cap c/o", "co draft"];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        OriginToolHelpers.ApplyTenant(scope, actor);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var svc = scope.ServiceProvider.GetRequiredService<IOriginService>();

        var query = OriginToolHelpers.Arg(arguments, "query");
        var lotCode = OriginToolHelpers.ResolveCode(arguments, query, "lotCode", "code");

        Lot? lot = !string.IsNullOrWhiteSpace(lotCode)
            ? await db.Lots.Include(l => l.Product).FirstOrDefaultAsync(l => l.Code == lotCode, ct)
            : null;
        lot ??= await db.Lots.Include(l => l.Product).OrderByDescending(l => l.Id).FirstOrDefaultAsync(ct);

        var ftaCode = OriginToolHelpers.Arg(arguments, "ftaCode");
        if (string.IsNullOrWhiteSpace(ftaCode))
        {
            ftaCode = OriginToolHelpers.ExtractFtaCode(query) ?? "ACFTA";
        }
        ftaCode = ftaCode.ToUpperInvariant();

        var fta = await db.FtaAgreements.FirstOrDefaultAsync(f => f.Code == ftaCode, ct);
        var formType = fta?.CoFormName ?? ftaCode switch
        {
            "ATIGA" => "Form D",
            "EVFTA" => "EUR.1",
            "AKFTA" => "Form AK",
            "RCEP" => "Form RCEP",
            _ => "Form E"
        };

        var dest = OriginToolHelpers.Arg(arguments, "destinationCountry");
        if (string.IsNullOrWhiteSpace(dest))
        {
            dest = ftaCode switch
            {
                "ATIGA" => "SG",
                "EVFTA" => "DE",
                "AKFTA" => "KR",
                _ => "CN"
            };
        }

        var cert = new CoCertificate
        {
            OrgId = scope.ServiceProvider.GetRequiredService<ITenantContext>().OrgId,
            LotId = lot?.Id,
            LotCode = lot?.Code ?? "",
            ProductId = lot?.ProductId,
            ProductName = lot?.ProductName ?? "Hàng hóa xuất khẩu",
            HsCode = lot?.HsCode ?? lot?.Product?.HsCode ?? "1006.30.99",
            FtaCode = ftaCode,
            FormType = formType,
            DestinationCountry = dest.ToUpperInvariant(),
            RvcThresholdPct = fta?.DefaultRvcThresholdPct ?? 40m,
            Notes = $"Khởi tạo nháp bởi OriginCopilot ({actor.UserId})"
        };

        var (ok, msg, id) = await svc.CreateCoAsync(cert);
        if (!ok)
        {
            return new CopilotToolResult(msg);
        }

        var saved = await svc.GetCoAsync(id);
        var coNum = saved?.CoNumber ?? cert.CoNumber;

        return new CopilotToolResult(
            Summary: $"Đã khởi tạo hồ sơ C/O nháp **{coNum}** ({formType} · {ftaCode} → {cert.DestinationCountry}) cho lô **{cert.LotCode}** ({cert.ProductName}, FOB ${cert.FobTotalValue:N2}).",
            Table: new CopilotTableData(
                "Hồ sơ C/O vừa khởi tạo",
                ["Số C/O", "Mẫu", "FTA", "Lô hàng", "HS Code", "FOB (USD)", "Trạng thái"],
                [[coNum, formType, ftaCode, cert.LotCode, cert.HsCode, $"${cert.FobTotalValue:N2}", "Draft"]]),
            ExportLinks:
            [
                new CopilotExportLink("In C/O PDF", "pdf", $"/api/v1/export/co/{id}/certificate.pdf"),
                new CopilotExportLink("Hồ sơ Dossier PDF", "pdf", $"/api/v1/export/co/{id}/dossier.pdf"),
                new CopilotExportLink("Xuất XML eCoSys", "xml", $"/api/v1/export/co/{id}/ecosys.xml")
            ],
            EntityCode: coNum);
    }
}

public sealed class OriginListCustoms30dCoDebtTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "list_customs_30d_co_debt";
    public string DisplayName => "Danh sách tờ khai Hải quan & Nợ C/O 30 ngày";
    public string Description => "Theo dõi các tờ khai VNACCS đang nợ chứng từ C/O trong hạn 30 ngày hoặc đã quá hạn, kèm tổng thuế ưu đãi đang rủi ro.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Xuất nhập khẩu", "Hải quan", "Admin"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("query", "string", "Số tờ khai, cảng hoặc mã HS (tùy chọn)", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
        ["no c/o", "no co", "30 ngay", "to khai", "hai quan", "vnaccs", "customs", "qua han", "pendingco", "overdue"];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        OriginToolHelpers.ApplyTenant(scope, actor);
        var svc = scope.ServiceProvider.GetRequiredService<IOriginService>();

        var query = OriginToolHelpers.Arg(arguments, "query");
        var norm = VinaVietnameseIntentRouter.Normalize(query);
        var isGeneric = string.IsNullOrWhiteSpace(norm)
            || ((norm.Contains("no c/o") || norm.Contains("no co") || norm.Contains("30 ngay") || norm.Contains("to khai") || norm.Contains("hai quan"))
                && !norm.Contains("vnaccs-") && !Regex.IsMatch(norm, @"\d{6,}"));

        var list = await svc.CustomsDeclarationsAsync(null, null, isGeneric ? null : query);
        var ordered = list
            .OrderBy(d => d.CoDebtStatus == "Overdue" ? 0 : d.CoDebtStatus == "PendingCO" ? 1 : 2)
            .ThenBy(d => d.CoDueDate ?? DateTime.MaxValue)
            .ToList();

        var debtItems = ordered.Where(d => d.CoDebtStatus is "PendingCO" or "Overdue").ToList();
        var dutyAtRisk = debtItems.Sum(d => d.DutySavedUsd);

        var rows = ordered.Take(10).Select(d =>
        {
            var dueStr = d.CoDueDate.HasValue
                ? $"{d.CoDueDate.Value:dd/MM/yyyy} ({Math.Round((d.CoDueDate.Value - DateTime.UtcNow).TotalDays)} ngày)"
                : "Đã hoàn tất";
            return (IReadOnlyList<string>)
            [
                d.DeclNo,
                $"{d.PortName} ({d.ChannelColor})",
                d.HsCode,
                d.CoDebtStatus,
                dueStr,
                $"${d.DutySavedUsd:N2}"
            ];
        }).ToList();

        return new CopilotToolResult(
            Summary: $"Theo dõi VNACCS: có **{debtItems.Count}/{ordered.Count}** tờ khai đang nợ/quá hạn C/O 30 ngày (tổng thuế ưu đãi rủi ro: **${dutyAtRisk:N2}**).",
            Table: rows.Count > 0
                ? new CopilotTableData("Tờ khai Hải quan & Nợ C/O 30 ngày", ["Số tờ khai", "Cảng / Luồng", "HS Code", "Nợ C/O", "Hạn 30 ngày", "Thuế tiết kiệm"], rows)
                : null,
            ExportLinks:
            [
                new CopilotExportLink("Xuất Excel Hải quan", "xlsx", "/api/v1/export/customs.xlsx"),
                new CopilotExportLink("In PDF Tổng hợp", "pdf", "/api/v1/export/origin.pdf")
            ]);
    }
}
