using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using MiniOrigin.Data;
using Npgsql;

namespace MiniOrigin.Endpoints;

public static class CoRvcCalculatorEndpoints
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private sealed record FtaRuleSpec(
        string FtaForm,
        string FtaCode,
        string Market,
        decimal ThresholdPct,
        decimal DefaultMfnRatePct,
        decimal DefaultFtaRatePct,
        string EcoPrefix,
        string LegalRef);

    private static readonly FtaRuleSpec[] FtaSpecs =
    [
        new("Form E (ACFTA)", "ACFTA", "Trung Quốc (CN)", 40m, 12m, 0m, "VN-FE", "Thông tư 12/2019/TT-BCT & NĐ 31/2018/NĐ-CP"),
        new("Form D (ATIGA)", "ATIGA", "ASEAN (TH/ID/MY/SG)", 40m, 10m, 0m, "VN-FD", "Thông tư 22/2016/TT-BCT & NĐ 31/2018/NĐ-CP"),
        new("EUR.1 (EVFTA)", "EVFTA", "Liên minh Châu Âu (EU)", 40m, 14m, 0m, "VN-EUR1", "Thông tư 11/2020/TT-BCT & NĐ 31/2018/NĐ-CP"),
        new("CPTPP", "CPTPP", "Nhật Bản / Canada / Úc", 40m, 11.5m, 0m, "VN-CPTPP", "Thông tư 03/2019/TT-BCT & NĐ 31/2018/NĐ-CP"),
        new("Form AK (AKFTA)", "AKFTA", "Hàn Quốc (KR)", 40m, 10.5m, 0m, "VN-AK", "Thông tư 20/2014/TT-BCT & NĐ 31/2018/NĐ-CP")
    ];

    public static WebApplication MapCoRvcCalculatorEndpoints(this WebApplication app, string connectionString)
    {
        var store = new CoRvcStore(connectionString);
        if (!DbUtil.IsPostgres(connectionString))
            store.EnsureInitialized();

        var group = app.MapGroup("/api/v1/co-rvc").AddEndpointFilter(MiniOrigin.Services.SessionTenant.HomeOnly);
        if (app.Services.GetService<Microsoft.AspNetCore.Authorization.IAuthorizationService>() != null)
            group.RequireAuthorization();

        group.MapGet("/summary", async (CancellationToken ct) =>
        {
            var items = await store.ListAsync(null, null, null, ct);
            var summary = BuildSummary(items);
            return Results.Ok(summary);
        });

        group.MapGet("/dossiers", async (string? q, string? ftaForm, string? status, bool? meetsThreshold, CancellationToken ct) =>
        {
            var all = await store.ListAsync(null, null, null, ct);
            var filtered = all.AsEnumerable();

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                filtered = filtered.Where(d =>
                    d.DossierCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    d.ProductName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    d.HsCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    d.ExporterName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    d.ImporterCountry.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    d.FtaForm.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(d.EcoNumber) && d.EcoNumber.Contains(term, StringComparison.OrdinalIgnoreCase)));
            }

            if (!string.IsNullOrWhiteSpace(ftaForm) && !ftaForm.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            {
                var targetFta = ftaForm.Trim();
                filtered = filtered.Where(d =>
                    d.FtaForm.Equals(targetFta, StringComparison.OrdinalIgnoreCase) ||
                    d.FtaForm.Contains(targetFta, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(status) && !status.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            {
                var targetStatus = status.Trim();
                filtered = filtered.Where(d => d.Status.Equals(targetStatus, StringComparison.OrdinalIgnoreCase));
            }

            if (meetsThreshold.HasValue)
            {
                filtered = filtered.Where(d => d.MeetsThreshold == meetsThreshold.Value);
            }

            var list = filtered.ToList();
            return Results.Ok(new
            {
                items = list,
                total = list.Count,
                summary = BuildSummary(all)
            });
        });

        group.MapGet("/dossiers/{id:int}", async (int id, CancellationToken ct) =>
        {
            var dossier = await store.GetByIdAsync(id, ct);
            return dossier is null
                ? Results.NotFound(new { error = $"Không tìm thấy hồ sơ C/O #{id}." })
                : Results.Ok(dossier);
        });

        group.MapPost("/calculate", (CoRvcCalculateRequest req) =>
        {
            if (req.FobUsd <= 0m)
                return Results.BadRequest(new { error = "Trị giá FOB (USD) phải lớn hơn 0." });
            if (req.VnmUsd < 0m || req.VomUsd < 0m || req.DirectLaborUsd < 0m || req.OverheadUsd < 0m || req.ProfitUsd < 0m)
                return Results.BadRequest(new { error = "Các giá trị chi phí (VNM, VOM, nhân công, chi phí chung, lợi nhuận) không được âm." });

            var eval = EvaluateRvcAndCtc(req);
            return Results.Ok(eval);
        });

        group.MapPost("/dossiers", async (CreateCoRvcDossierRequest req, HttpContext http, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.ProductName))
                return Results.BadRequest(new { error = "Vui lòng nhập tên hàng hóa xuất khẩu." });
            if (string.IsNullOrWhiteSpace(req.HsCode))
                return Results.BadRequest(new { error = "Vui lòng nhập mã HS 6 chữ số." });
            if (req.FobUsd <= 0m)
                return Results.BadRequest(new { error = "Trị giá FOB (USD) phải lớn hơn 0." });
            if (req.VnmUsd < 0m)
                return Results.BadRequest(new { error = "Giá trị nguyên liệu không xuất xứ (VNM) không được âm." });

            var spec = ResolveFtaSpec(req.FtaForm);
            var threshold = req.ThresholdPct > 0m ? req.ThresholdPct : spec.ThresholdPct;
            var mfnRate = req.MfnRatePct ?? spec.DefaultMfnRatePct;
            var ftaRate = req.FtaRatePct ?? spec.DefaultFtaRatePct;
            var method = NormalizeMethod(req.Method);
            var hs6 = NormalizeHs6(req.HsCode);

            var calc = EvaluateRvcAndCtc(new CoRvcCalculateRequest(
                FobUsd: req.FobUsd,
                VnmUsd: req.VnmUsd,
                VomUsd: req.VomUsd,
                DirectLaborUsd: req.DirectLaborUsd,
                OverheadUsd: req.OverheadUsd,
                ProfitUsd: req.ProfitUsd,
                FtaForm: spec.FtaForm,
                Method: method,
                FinishedHsCode: hs6,
                NonOriginatingHsCodes: req.NonOriginatingHsCodes,
                CtcRule: req.CtcRule,
                MfnRatePct: mfnRate,
                FtaRatePct: ftaRate,
                ThresholdPct: threshold));

            var ctcVerified = req.CtcVerified || (calc.CtcCheck.Evaluated && calc.CtcCheck.Passed);
            var initialStatus = !string.IsNullOrWhiteSpace(req.Status)
                ? NormalizeStatus(req.Status)
                : (!calc.MeetsRvcThreshold && !ctcVerified
                    ? "Rejected_LowRvc"
                    : (req.AutoVerify ? "Verified" : "Draft"));

            var actor = ResolveActorName(http, req.Actor);
            var now = DateTime.UtcNow;
            var code = string.IsNullOrWhiteSpace(req.DossierCode)
                ? $"CO-{spec.FtaCode}-{now:yyyy}-{Random.Shared.Next(1000, 9999)}"
                : req.DossierCode.Trim().ToUpperInvariant();

            var draft = new CoRvcDossierDto
            {
                DossierCode = code,
                FtaForm = spec.FtaForm,
                ExporterName = string.IsNullOrWhiteSpace(req.ExporterName) ? "Công ty CP Xuất nhập khẩu VinaOrigin" : req.ExporterName.Trim(),
                ImporterCountry = string.IsNullOrWhiteSpace(req.ImporterCountry) ? spec.Market : req.ImporterCountry.Trim(),
                ProductName = req.ProductName.Trim(),
                HsCode = hs6,
                NonOriginatingHsCodes = NormalizeHsList(req.NonOriginatingHsCodes),
                FobUsd = Math.Round(req.FobUsd, 2),
                VnmUsd = Math.Round(req.VnmUsd, 2),
                VomUsd = Math.Round(req.VomUsd, 2),
                DirectLaborUsd = Math.Round(req.DirectLaborUsd, 2),
                OverheadUsd = Math.Round(req.OverheadUsd, 2),
                ProfitUsd = Math.Round(req.ProfitUsd, 2),
                CalculationMethod = method,
                RvcBuildDownPct = calc.RvcBuildDownPct,
                RvcBuildUpPct = calc.RvcBuildUpPct,
                RvcPct = calc.EffectiveRvcPct,
                ThresholdPct = threshold,
                MeetsThreshold = calc.MeetsRvcThreshold,
                CtcRule = calc.CtcCheck.Rule,
                CtcVerified = ctcVerified,
                MfnRatePct = mfnRate,
                FtaRatePct = ftaRate,
                TariffSavingsUsd = calc.TariffSavingsUsd,
                Status = initialStatus,
                Notes = req.Notes?.Trim() ?? string.Empty,
                CreatedAtUtc = now.ToString("O"),
                UpdatedAtUtc = now.ToString("O"),
                AuditTrail =
                [
                    new CoRvcAuditEntry(
                        Id: $"aud_{Guid.NewGuid():N}"[..14],
                        ActionLabel: "Khởi tạo & đánh giá hồ sơ C/O",
                        Actor: actor,
                        ActorRole: "Xuất nhập khẩu",
                        Timestamp: now.ToString("O"),
                        Note: calc.MeetsRvcThreshold
                            ? $"Đạt chuẩn RVC {calc.EffectiveRvcPct:0.00}% (ngưỡng {threshold:0.#}%) theo {spec.FtaForm}."
                            : (ctcVerified
                                ? $"RVC {calc.EffectiveRvcPct:0.00}% < {threshold:0.#}%, nhưng đạt tiêu chí chuyển đổi mã HS ({calc.CtcCheck.Rule})."
                                : $"Cảnh báo: RVC {calc.EffectiveRvcPct:0.00}% chưa đạt ngưỡng tối thiểu {threshold:0.#}% theo NĐ 31/2018/NĐ-CP."),
                        Before: null,
                        After: BuildSnapshot(code, initialStatus, null, null, calc.EffectiveRvcPct, calc.MeetsRvcThreshold, ctcVerified, calc.TariffSavingsUsd))
                ]
            };

            var created = await store.InsertAsync(draft, ct);
            return Results.Created($"/api/v1/co-rvc/dossiers/{created.Id}", created);
        });

        group.MapPost("/dossiers/{id:int}/verify-ctc", async (int id, VerifyCtcRequest req, HttpContext http, CancellationToken ct) =>
        {
            var existing = await store.GetByIdAsync(id, ct);
            if (existing is null)
                return Results.NotFound(new { error = $"Không tìm thấy hồ sơ C/O #{id}." });
            if (existing.Status.Equals("Issued_eCO", StringComparison.OrdinalIgnoreCase))
                return Results.BadRequest(new { error = "Hồ sơ đã cấp e-C/O, không thể chỉnh sửa xác minh CTC." });

            var before = BuildSnapshot(existing);
            var rule = NormalizeCtcRule(string.IsNullOrWhiteSpace(req.CtcRule) ? existing.CtcRule : req.CtcRule);
            if (rule == "None") rule = "CTH";

            var nextStatus = req.Verified
                ? "Verified"
                : (existing.MeetsThreshold ? "Draft" : "Rejected_LowRvc");

            var actor = ResolveActorName(http, req.Actor);
            var now = DateTime.UtcNow.ToString("O");
            var note = string.IsNullOrWhiteSpace(req.Note)
                ? (req.Verified
                    ? $"Đã xác minh chuyển đổi mã số hàng hóa {rule} (ngoại lệ hợp lệ theo NĐ 31/2018/NĐ-CP)."
                    : $"Đã hủy xác minh ngoại lệ CTC ({rule}).")
                : req.Note.Trim();

            existing.CtcRule = rule;
            existing.CtcVerified = req.Verified;
            existing.Status = nextStatus;
            existing.Notes = note;
            existing.UpdatedAtUtc = now;

            var after = BuildSnapshot(existing);
            var audit = new CoRvcAuditEntry(
                Id: $"aud_{Guid.NewGuid():N}"[..14],
                ActionLabel: req.Verified ? $"Xác minh ngoại lệ CTC ({rule})" : "Hủy xác minh CTC",
                Actor: actor,
                ActorRole: "Xuất nhập khẩu / Hải quan",
                Timestamp: now,
                Note: note,
                Before: before,
                After: after);
            existing.AuditTrail.Insert(0, audit);

            await store.UpdateAsync(existing, ct);
            return Results.Ok(new { dossier = existing, auditDiff = audit });
        });

        group.MapPost("/dossiers/{id:int}/issue-eco", async (int id, IssueEcoRequest? req, HttpContext http, CancellationToken ct) =>
        {
            var existing = await store.GetByIdAsync(id, ct);
            if (existing is null)
                return Results.NotFound(new { error = $"Không tìm thấy hồ sơ C/O #{id}." });

            if (existing.Status.Equals("Issued_eCO", StringComparison.OrdinalIgnoreCase))
                return Results.BadRequest(new { error = $"Hồ sơ {existing.DossierCode} đã được cấp e-C/O ({existing.EcoNumber}).", code = "ALREADY_ISSUED" });

            var effectiveCtcVerified = existing.CtcVerified || (req?.CtcOverrideVerified == true);
            var threshold = existing.ThresholdPct > 0m ? existing.ThresholdPct : 40m;

            // Strict compliance gate per NĐ 31/2018/NĐ-CP: block issuance if RvcPct < 40% unless CTC override is verified
            if (existing.RvcPct < threshold && !effectiveCtcVerified)
            {
                return Results.BadRequest(new
                {
                    error = $"Chặn cấp e-C/O theo NĐ 31/2018/NĐ-CP: Tỷ lệ RVC hiện tại là {existing.RvcPct:0.00}% (< {threshold:0.#}%) và chưa xác minh ngoại lệ chuyển đổi mã HS (CTC).",
                    code = "RVC_BELOW_THRESHOLD",
                    dossierId = existing.Id,
                    dossierCode = existing.DossierCode,
                    rvcPct = existing.RvcPct,
                    thresholdPct = threshold,
                    ctcVerified = false
                });
            }

            var actor = ResolveActorName(http, req?.Actor);
            var (updated, audit) = IssueSingleDossierInMemory(existing, effectiveCtcVerified, req?.CtcRule, req?.Note, actor);
            await store.UpdateAsync(updated, ct);

            return Results.Ok(new
            {
                dossier = updated,
                ecoNumber = updated.EcoNumber,
                sha256Hash = updated.Sha256Hash,
                issuedAtUtc = updated.IssuedAtUtc,
                auditDiff = audit,
                auditTrail = updated.AuditTrail
            });
        });

        group.MapPost("/dossiers/batch-issue", async (BatchIssueEcoRequest req, HttpContext http, CancellationToken ct) =>
        {
            if (req.Ids is null || req.Ids.Count == 0)
                return Results.BadRequest(new { error = "Vui lòng chọn ít nhất 1 hồ sơ C/O để cấp hàng loạt." });

            var actor = ResolveActorName(http, req.Actor);
            var issued = new List<object>();
            var skipped = new List<object>();

            foreach (var id in req.Ids.Distinct())
            {
                var existing = await store.GetByIdAsync(id, ct);
                if (existing is null)
                {
                    skipped.Add(new { id, reason = $"Không tìm thấy hồ sơ #{id}.", code = "NOT_FOUND" });
                    continue;
                }

                if (existing.Status.Equals("Issued_eCO", StringComparison.OrdinalIgnoreCase))
                {
                    skipped.Add(new { id = existing.Id, dossierCode = existing.DossierCode, reason = $"Đã cấp e-C/O ({existing.EcoNumber}).", code = "ALREADY_ISSUED" });
                    continue;
                }

                var effectiveCtc = existing.CtcVerified || req.CtcOverrideVerified;
                var threshold = existing.ThresholdPct > 0m ? existing.ThresholdPct : 40m;
                if (existing.RvcPct < threshold && !effectiveCtc)
                {
                    skipped.Add(new
                    {
                        id = existing.Id,
                        dossierCode = existing.DossierCode,
                        rvcPct = existing.RvcPct,
                        thresholdPct = threshold,
                        reason = $"Bị chặn: RVC {existing.RvcPct:0.00}% < {threshold:0.#}% và chưa xác minh CTC.",
                        code = "RVC_BELOW_THRESHOLD"
                    });
                    continue;
                }

                var (updated, audit) = IssueSingleDossierInMemory(existing, effectiveCtc, null, req.Note ?? "Cấp e-C/O hàng loạt", actor);
                await store.UpdateAsync(updated, ct);

                issued.Add(new
                {
                    id = updated.Id,
                    dossierCode = updated.DossierCode,
                    ecoNumber = updated.EcoNumber,
                    sha256Hash = updated.Sha256Hash,
                    rvcPct = updated.RvcPct,
                    tariffSavingsUsd = updated.TariffSavingsUsd,
                    auditDiff = audit
                });
            }

            return Results.Ok(new
            {
                totalRequested = req.Ids.Distinct().Count(),
                issuedCount = issued.Count,
                skippedCount = skipped.Count,
                issued,
                skipped
            });
        });

        return app;
    }

    private static (CoRvcDossierDto Dossier, CoRvcAuditEntry Audit) IssueSingleDossierInMemory(
        CoRvcDossierDto existing,
        bool ctcVerified,
        string? ctcRuleOverride,
        string? note,
        string actor)
    {
        var before = BuildSnapshot(existing);
        var spec = ResolveFtaSpec(existing.FtaForm);
        var now = DateTime.UtcNow;
        var ecoNumber = $"{spec.EcoPrefix}-{now:yyyy}-{existing.Id:D4}{Random.Shared.Next(10, 99)}";
        var issuedAtUtc = now.ToString("O");

        if (!string.IsNullOrWhiteSpace(ctcRuleOverride))
            existing.CtcRule = NormalizeCtcRule(ctcRuleOverride);
        existing.CtcVerified = ctcVerified;

        var canonical = $"{existing.DossierCode}|{ecoNumber}|{existing.HsCode}|{existing.FtaForm}|{existing.FobUsd.ToString("F2", CultureInfo.InvariantCulture)}|{existing.VnmUsd.ToString("F2", CultureInfo.InvariantCulture)}|{existing.RvcPct.ToString("F2", CultureInfo.InvariantCulture)}|{issuedAtUtc}";
        var sha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();

        existing.EcoNumber = ecoNumber;
        existing.Sha256Hash = sha256;
        existing.Status = "Issued_eCO";
        existing.IssuedAtUtc = issuedAtUtc;
        existing.IssuedBy = actor;
        existing.UpdatedAtUtc = issuedAtUtc;

        var reasonText = !string.IsNullOrWhiteSpace(note)
            ? note.Trim()
            : (existing.MeetsThreshold
                ? $"Cấp e-C/O {ecoNumber} hợp lệ (RVC {existing.RvcPct:0.00}% ≥ {existing.ThresholdPct:0.#}%)."
                : $"Cấp e-C/O {ecoNumber} theo ngoại lệ CTC ({existing.CtcRule}) đã xác minh.");

        existing.Notes = reasonText;
        var after = BuildSnapshot(existing);

        var audit = new CoRvcAuditEntry(
            Id: $"aud_{Guid.NewGuid():N}"[..14],
            ActionLabel: "Cấp chứng nhận e-C/O điện tử",
            Actor: actor,
            ActorRole: "Cơ quan cấp C/O / XNK",
            Timestamp: issuedAtUtc,
            Note: reasonText,
            Before: before,
            After: after);
        existing.AuditTrail.Insert(0, audit);

        return (existing, audit);
    }

    private static CoRvcCalculationResult EvaluateRvcAndCtc(CoRvcCalculateRequest req)
    {
        var spec = ResolveFtaSpec(req.FtaForm);
        var threshold = req.ThresholdPct > 0m ? req.ThresholdPct : spec.ThresholdPct;
        var method = NormalizeMethod(req.Method);
        var mfnRate = req.MfnRatePct ?? spec.DefaultMfnRatePct;
        var ftaRate = req.FtaRatePct ?? spec.DefaultFtaRatePct;

        var fob = Math.Max(0.01m, req.FobUsd);
        var buildDownRaw = ((fob - req.VnmUsd) / fob) * 100m;
        var buildDown = Math.Round(Math.Clamp(buildDownRaw, 0m, 100m), 2, MidpointRounding.AwayFromZero);

        var domesticValue = req.VomUsd + req.DirectLaborUsd + req.OverheadUsd + req.ProfitUsd;
        var buildUpRaw = (domesticValue / fob) * 100m;
        var buildUp = Math.Round(Math.Clamp(buildUpRaw, 0m, 100m), 2, MidpointRounding.AwayFromZero);

        var effectiveRvc = method.Equals("BuildUp", StringComparison.OrdinalIgnoreCase) ? buildUp : buildDown;
        var meetsRvc = effectiveRvc >= threshold;

        var ctc = EvaluateCtc(req.FinishedHsCode, req.NonOriginatingHsCodes, req.CtcRule);
        var qualifiedOverall = meetsRvc || (ctc.Evaluated && ctc.Passed);
        var tariffSavingsUsd = Math.Round(fob * Math.Max(0m, mfnRate - ftaRate) / 100m, 2, MidpointRounding.AwayFromZero);

        var comparisons = FtaSpecs.Select(f =>
        {
            var passRvc = effectiveRvc >= f.ThresholdPct;
            var passAny = passRvc || (ctc.Evaluated && ctc.Passed);
            var saveUsd = Math.Round(fob * Math.Max(0m, f.DefaultMfnRatePct - f.DefaultFtaRatePct) / 100m, 2, MidpointRounding.AwayFromZero);
            return new FtaComparisonItem(
                FtaForm: f.FtaForm,
                FtaCode: f.FtaCode,
                Market: f.Market,
                ThresholdPct: f.ThresholdPct,
                RvcPct: effectiveRvc,
                MeetsThreshold: passRvc,
                QualifiedOverall: passAny,
                MfnRatePct: f.DefaultMfnRatePct,
                FtaRatePct: f.DefaultFtaRatePct,
                TariffSavingsUsd: saveUsd,
                LegalRef: f.LegalRef);
        }).ToList();

        return new CoRvcCalculationResult(
            FtaForm: spec.FtaForm,
            Method: method,
            FobUsd: Math.Round(fob, 2),
            VnmUsd: Math.Round(req.VnmUsd, 2),
            VomUsd: Math.Round(req.VomUsd, 2),
            DirectLaborUsd: Math.Round(req.DirectLaborUsd, 2),
            OverheadUsd: Math.Round(req.OverheadUsd, 2),
            ProfitUsd: Math.Round(req.ProfitUsd, 2),
            DomesticValueUsd: Math.Round(domesticValue, 2),
            RvcBuildDownPct: buildDown,
            RvcBuildUpPct: buildUp,
            EffectiveRvcPct: effectiveRvc,
            ThresholdPct: threshold,
            MeetsRvcThreshold: meetsRvc,
            GapToThresholdPct: Math.Round(effectiveRvc - threshold, 2),
            CtcCheck: ctc,
            QualifiedOverall: qualifiedOverall,
            MfnRatePct: mfnRate,
            FtaRatePct: ftaRate,
            TariffSavingsUsd: tariffSavingsUsd,
            BuildDownFormulaText: $"({fob:0.##} - {req.VnmUsd:0.##}) / {fob:0.##} × 100 = {buildDown:0.00}%",
            BuildUpFormulaText: $"({req.VomUsd:0.##} + {req.DirectLaborUsd:0.##} + {req.OverheadUsd:0.##} + {req.ProfitUsd:0.##}) / {fob:0.##} × 100 = {buildUp:0.00}%",
            LegalBasis: spec.LegalRef,
            FtaComparisons: comparisons);
    }

    private static CtcEvaluationResult EvaluateCtc(string? finishedHsCode, string? nonOriginatingHsCodes, string? ctcRule)
    {
        var rule = NormalizeCtcRule(ctcRule);
        var finDigits = DigitsOnly(finishedHsCode);
        var rawVnmCodes = (nonOriginatingHsCodes ?? string.Empty)
            .Split([',', ';', '\n', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(DigitsOnly)
            .Where(s => s.Length >= 2)
            .Distinct()
            .ToList();

        if (rule == "None" || finDigits.Length < 2 || rawVnmCodes.Count == 0)
        {
            return new CtcEvaluationResult(
                Rule: rule,
                Evaluated: false,
                Passed: false,
                Detail: rule == "None"
                    ? "Không áp dụng tiêu chí chuyển đổi mã số hàng hóa (CTC)."
                    : "Chưa đủ mã HS thành phẩm hoặc mã HS NPL nhập khẩu để đối chiếu CTC.",
                ConflictingHsCodes: []);
        }

        var prefixLen = rule switch
        {
            "CC" => 2,
            "CTH" => 4,
            "CTSH" => 6,
            _ => 4
        };

        var finPrefix = finDigits.Length >= prefixLen ? finDigits[..prefixLen] : finDigits;
        var conflicts = new List<string>();
        foreach (var mat in rawVnmCodes)
        {
            var matPrefix = mat.Length >= prefixLen ? mat[..prefixLen] : mat;
            if (finPrefix.Equals(matPrefix, StringComparison.Ordinal))
                conflicts.Add(mat);
        }

        var passed = conflicts.Count == 0;
        var ruleDesc = rule switch
        {
            "CC" => "CC (Chuyển đổi Chương — 2 số)",
            "CTH" => "CTH (Chuyển đổi Nhóm — 4 số)",
            "CTSH" => "CTSH (Chuyển đổi Phân nhóm — 6 số)",
            _ => rule
        };

        var detail = passed
            ? $"ĐẠT {ruleDesc}: Thành phẩm HS {finDigits} khác toàn bộ {rawVnmCodes.Count} mã HS NPL không xuất xứ ở cấp {prefixLen} chữ số."
            : $"KHÔNG ĐẠT {ruleDesc}: Trùng cấp {prefixLen} chữ số ({finPrefix}) với mã HS NPL: {string.Join(", ", conflicts)}.";

        return new CtcEvaluationResult(rule, true, passed, detail, conflicts);
    }

    private static object BuildSummary(List<CoRvcDossierDto> items)
    {
        var total = items.Count;
        var meetsCount = items.Count(x => x.MeetsThreshold);
        var meetsRatePct = total > 0 ? Math.Round((decimal)meetsCount * 100m / total, 1) : 0m;
        var totalSavings = Math.Round(items.Where(x => x.MeetsThreshold || x.CtcVerified || x.Status == "Issued_eCO").Sum(x => x.TariffSavingsUsd), 2);
        var pendingCount = items.Count(x => x.Status is "Draft" or "Verified");
        var issuedCount = items.Count(x => x.Status == "Issued_eCO");
        var rejectedCount = items.Count(x => x.Status == "Rejected_LowRvc");
        var totalFob = Math.Round(items.Sum(x => x.FobUsd), 2);

        var byFta = FtaSpecs.Select(f =>
        {
            var grp = items.Where(x => x.FtaForm.Equals(f.FtaForm, StringComparison.OrdinalIgnoreCase)).ToList();
            return new
            {
                ftaForm = f.FtaForm,
                ftaCode = f.FtaCode,
                count = grp.Count,
                issued = grp.Count(x => x.Status == "Issued_eCO"),
                meetsRvc = grp.Count(x => x.MeetsThreshold),
                savingsUsd = Math.Round(grp.Sum(x => x.TariffSavingsUsd), 2)
            };
        }).ToList();

        return new
        {
            totalDossiers = total,
            meetsRvcCount = meetsCount,
            meetsRvcRatePct = meetsRatePct,
            totalTariffSavingsUsd = totalSavings,
            pendingIssueCount = pendingCount,
            issuedCount,
            rejectedLowRvcCount = rejectedCount,
            totalFobUsd = totalFob,
            byFtaForm = byFta
        };
    }

    private static Dictionary<string, object?> BuildSnapshot(CoRvcDossierDto d) =>
        BuildSnapshot(d.DossierCode, d.Status, d.EcoNumber, d.Sha256Hash, d.RvcPct, d.MeetsThreshold, d.CtcVerified, d.TariffSavingsUsd);

    private static Dictionary<string, object?> BuildSnapshot(
        string dossierCode,
        string status,
        string? ecoNumber,
        string? sha256Hash,
        decimal rvcPct,
        bool meetsThreshold,
        bool ctcVerified,
        decimal tariffSavingsUsd) =>
        new()
        {
            ["dossierCode"] = dossierCode,
            ["status"] = status,
            ["ecoNumber"] = ecoNumber ?? string.Empty,
            ["sha256Hash"] = sha256Hash ?? string.Empty,
            ["rvcPct"] = rvcPct,
            ["meetsThreshold"] = meetsThreshold,
            ["ctcVerified"] = ctcVerified,
            ["tariffSavingsUsd"] = tariffSavingsUsd
        };

    private static FtaRuleSpec ResolveFtaSpec(string? ftaForm)
    {
        if (string.IsNullOrWhiteSpace(ftaForm)) return FtaSpecs[0];
        var f = ftaForm.Trim();
        return FtaSpecs.FirstOrDefault(s =>
            s.FtaForm.Equals(f, StringComparison.OrdinalIgnoreCase) ||
            s.FtaCode.Equals(f, StringComparison.OrdinalIgnoreCase) ||
            s.FtaForm.Contains(f, StringComparison.OrdinalIgnoreCase)) ?? FtaSpecs[0];
    }

    private static string NormalizeMethod(string? method) =>
        string.Equals(method?.Trim(), "BuildUp", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(method?.Trim(), "Build-Up", StringComparison.OrdinalIgnoreCase)
            ? "BuildUp"
            : "BuildDown";

    private static string NormalizeCtcRule(string? rule)
    {
        var r = (rule ?? "CTH").Trim().ToUpperInvariant();
        return r is "CC" or "CTH" or "CTSH" or "NONE"
            ? (r == "NONE" ? "None" : r)
            : "CTH";
    }

    private static string NormalizeStatus(string? status)
    {
        var s = (status ?? "Draft").Trim();
        return s switch
        {
            "Draft" or "Verified" or "Issued_eCO" or "Rejected_LowRvc" => s,
            _ => "Draft"
        };
    }

    private static string DigitsOnly(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var sb = new StringBuilder(raw.Length);
        foreach (var ch in raw)
            if (char.IsDigit(ch)) sb.Append(ch);
        return sb.ToString();
    }

    private static string NormalizeHs6(string hs)
    {
        var d = DigitsOnly(hs);
        if (d.Length >= 6) return d[..6];
        return d.PadRight(6, '0');
    }

    private static string NormalizeHsList(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var list = raw
            .Split([',', ';', '\n', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(DigitsOnly)
            .Where(s => s.Length >= 4)
            .Select(s => s.Length >= 6 ? s[..6] : s)
            .Distinct();
        return string.Join(", ", list);
    }

    private static string ResolveActorName(HttpContext http, string? overrideActor)
    {
        if (!string.IsNullOrWhiteSpace(overrideActor)) return overrideActor.Trim();
        var user = http.User;
        if (user?.Identity?.IsAuthenticated == true)
        {
            return user.FindFirst("name")?.Value
                ?? user.Identity.Name
                ?? user.FindFirst("email")?.Value
                ?? "Chuyên viên Xuất nhập khẩu";
        }
        return "Chuyên viên Xuất nhập khẩu";
    }

    private sealed class CoRvcStore
    {
        private readonly string _connStr;
        private readonly bool _isPostgres;
        private readonly object _initLock = new();
        private bool _initialized;

        public CoRvcStore(string connectionString)
        {
            _isPostgres = DbUtil.IsPostgres(connectionString);
            _connStr = _isPostgres ? DbUtil.ToNpgsql(connectionString) : connectionString;
        }

        private DbConnection OpenConnection()
        {
            DbConnection conn = _isPostgres ? new NpgsqlConnection(_connStr) : new SqliteConnection(_connStr);
            conn.Open();
            return conn;
        }

        public void EnsureInitialized()
        {
            if (_initialized) return;
            lock (_initLock)
            {
                if (_initialized) return;
                using var conn = OpenConnection();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = _isPostgres
                        ? """
                          CREATE TABLE IF NOT EXISTS "OriginCoRvcDossiers" (
                              id SERIAL PRIMARY KEY,
                              dossier_code TEXT NOT NULL UNIQUE,
                              fta_form TEXT NOT NULL,
                              exporter_name TEXT NOT NULL,
                              importer_country TEXT NOT NULL,
                              product_name TEXT NOT NULL,
                              hs_code TEXT NOT NULL,
                              non_originating_hs_codes TEXT NOT NULL DEFAULT '',
                              fob_usd DOUBLE PRECISION NOT NULL,
                              vnm_usd DOUBLE PRECISION NOT NULL,
                              vom_usd DOUBLE PRECISION NOT NULL DEFAULT 0,
                              direct_labor_usd DOUBLE PRECISION NOT NULL DEFAULT 0,
                              overhead_usd DOUBLE PRECISION NOT NULL DEFAULT 0,
                              profit_usd DOUBLE PRECISION NOT NULL DEFAULT 0,
                              calculation_method TEXT NOT NULL DEFAULT 'BuildDown',
                              rvc_build_down_pct DOUBLE PRECISION NOT NULL,
                              rvc_build_up_pct DOUBLE PRECISION NOT NULL,
                              rvc_pct DOUBLE PRECISION NOT NULL,
                              threshold_pct DOUBLE PRECISION NOT NULL DEFAULT 40,
                              meets_threshold INTEGER NOT NULL DEFAULT 0,
                              ctc_rule TEXT NOT NULL DEFAULT 'CTH',
                              ctc_verified INTEGER NOT NULL DEFAULT 0,
                              mfn_rate_pct DOUBLE PRECISION NOT NULL DEFAULT 10,
                              fta_rate_pct DOUBLE PRECISION NOT NULL DEFAULT 0,
                              tariff_savings_usd DOUBLE PRECISION NOT NULL DEFAULT 0,
                              status TEXT NOT NULL DEFAULT 'Draft',
                              eco_number TEXT,
                              sha256_hash TEXT,
                              issued_at_utc TEXT,
                              issued_by TEXT,
                              notes TEXT NOT NULL DEFAULT '',
                              audit_log_json TEXT NOT NULL DEFAULT '[]',
                              created_at_utc TEXT NOT NULL,
                              updated_at_utc TEXT NOT NULL
                          );
                          """
                        : """
                          CREATE TABLE IF NOT EXISTS "OriginCoRvcDossiers" (
                              id INTEGER PRIMARY KEY AUTOINCREMENT,
                              dossier_code TEXT NOT NULL UNIQUE,
                              fta_form TEXT NOT NULL,
                              exporter_name TEXT NOT NULL,
                              importer_country TEXT NOT NULL,
                              product_name TEXT NOT NULL,
                              hs_code TEXT NOT NULL,
                              non_originating_hs_codes TEXT NOT NULL DEFAULT '',
                              fob_usd REAL NOT NULL,
                              vnm_usd REAL NOT NULL,
                              vom_usd REAL NOT NULL DEFAULT 0,
                              direct_labor_usd REAL NOT NULL DEFAULT 0,
                              overhead_usd REAL NOT NULL DEFAULT 0,
                              profit_usd REAL NOT NULL DEFAULT 0,
                              calculation_method TEXT NOT NULL DEFAULT 'BuildDown',
                              rvc_build_down_pct REAL NOT NULL,
                              rvc_build_up_pct REAL NOT NULL,
                              rvc_pct REAL NOT NULL,
                              threshold_pct REAL NOT NULL DEFAULT 40,
                              meets_threshold INTEGER NOT NULL DEFAULT 0,
                              ctc_rule TEXT NOT NULL DEFAULT 'CTH',
                              ctc_verified INTEGER NOT NULL DEFAULT 0,
                              mfn_rate_pct REAL NOT NULL DEFAULT 10,
                              fta_rate_pct REAL NOT NULL DEFAULT 0,
                              tariff_savings_usd REAL NOT NULL DEFAULT 0,
                              status TEXT NOT NULL DEFAULT 'Draft',
                              eco_number TEXT,
                              sha256_hash TEXT,
                              issued_at_utc TEXT,
                              issued_by TEXT,
                              notes TEXT NOT NULL DEFAULT '',
                              audit_log_json TEXT NOT NULL DEFAULT '[]',
                              created_at_utc TEXT NOT NULL,
                              updated_at_utc TEXT NOT NULL
                          );
                          """;
                    cmd.ExecuteNonQuery();
                }

                using (var countCmd = conn.CreateCommand())
                {
                    countCmd.CommandText = """SELECT COUNT(*) FROM "OriginCoRvcDossiers";""";
                    var count = Convert.ToInt32(countCmd.ExecuteScalar(), CultureInfo.InvariantCulture);
                    if (count == 0)
                    {
                        foreach (var seed in BuildSeedDossiers())
                            InsertSync(conn, seed);
                    }
                }

                _initialized = true;
            }
        }

        public async Task<List<CoRvcDossierDto>> ListAsync(string? q, string? ftaForm, string? status, CancellationToken ct)
        {
            EnsureInitialized();
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT id, dossier_code, fta_form, exporter_name, importer_country, product_name, hs_code,
                       non_originating_hs_codes, fob_usd, vnm_usd, vom_usd, direct_labor_usd, overhead_usd, profit_usd,
                       calculation_method, rvc_build_down_pct, rvc_build_up_pct, rvc_pct, threshold_pct, meets_threshold,
                       ctc_rule, ctc_verified, mfn_rate_pct, fta_rate_pct, tariff_savings_usd, status,
                       eco_number, sha256_hash, issued_at_utc, issued_by, notes, audit_log_json, created_at_utc, updated_at_utc
                FROM "OriginCoRvcDossiers"
                ORDER BY id DESC;
                """;

            var result = new List<CoRvcDossierDto>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                result.Add(ReadRow(reader));
            return result;
        }

        public async Task<CoRvcDossierDto?> GetByIdAsync(int id, CancellationToken ct)
        {
            EnsureInitialized();
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT id, dossier_code, fta_form, exporter_name, importer_country, product_name, hs_code,
                       non_originating_hs_codes, fob_usd, vnm_usd, vom_usd, direct_labor_usd, overhead_usd, profit_usd,
                       calculation_method, rvc_build_down_pct, rvc_build_up_pct, rvc_pct, threshold_pct, meets_threshold,
                       ctc_rule, ctc_verified, mfn_rate_pct, fta_rate_pct, tariff_savings_usd, status,
                       eco_number, sha256_hash, issued_at_utc, issued_by, notes, audit_log_json, created_at_utc, updated_at_utc
                FROM "OriginCoRvcDossiers"
                WHERE id = @id;
                """;
            AddParam(cmd, "@id", id);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            return await reader.ReadAsync(ct) ? ReadRow(reader) : null;
        }

        public async Task<CoRvcDossierDto> InsertAsync(CoRvcDossierDto d, CancellationToken ct)
        {
            EnsureInitialized();
            await using var conn = OpenConnection();
            d.Id = InsertSync(conn, d);
            return d;
        }

        public async Task UpdateAsync(CoRvcDossierDto d, CancellationToken ct)
        {
            EnsureInitialized();
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE "OriginCoRvcDossiers"
                SET status = @status,
                    ctc_rule = @ctc_rule,
                    ctc_verified = @ctc_verified,
                    eco_number = @eco_number,
                    sha256_hash = @sha256_hash,
                    issued_at_utc = @issued_at_utc,
                    issued_by = @issued_by,
                    notes = @notes,
                    audit_log_json = @audit_log_json,
                    updated_at_utc = @updated_at_utc
                WHERE id = @id;
                """;
            AddParam(cmd, "@status", d.Status);
            AddParam(cmd, "@ctc_rule", d.CtcRule);
            AddParam(cmd, "@ctc_verified", d.CtcVerified ? 1 : 0);
            AddParam(cmd, "@eco_number", (object?)d.EcoNumber ?? DBNull.Value);
            AddParam(cmd, "@sha256_hash", (object?)d.Sha256Hash ?? DBNull.Value);
            AddParam(cmd, "@issued_at_utc", (object?)d.IssuedAtUtc ?? DBNull.Value);
            AddParam(cmd, "@issued_by", (object?)d.IssuedBy ?? DBNull.Value);
            AddParam(cmd, "@notes", d.Notes ?? string.Empty);
            AddParam(cmd, "@audit_log_json", JsonSerializer.Serialize(d.AuditTrail, JsonOpts));
            AddParam(cmd, "@updated_at_utc", d.UpdatedAtUtc);
            AddParam(cmd, "@id", d.Id);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        private int InsertSync(DbConnection conn, CoRvcDossierDto d)
        {
            using var cmd = conn.CreateCommand();
            var suffix = _isPostgres ? " RETURNING id;" : "; SELECT last_insert_rowid();";
            cmd.CommandText = """
                INSERT INTO "OriginCoRvcDossiers" (
                    dossier_code, fta_form, exporter_name, importer_country, product_name, hs_code,
                    non_originating_hs_codes, fob_usd, vnm_usd, vom_usd, direct_labor_usd, overhead_usd, profit_usd,
                    calculation_method, rvc_build_down_pct, rvc_build_up_pct, rvc_pct, threshold_pct, meets_threshold,
                    ctc_rule, ctc_verified, mfn_rate_pct, fta_rate_pct, tariff_savings_usd, status,
                    eco_number, sha256_hash, issued_at_utc, issued_by, notes, audit_log_json, created_at_utc, updated_at_utc
                ) VALUES (
                    @dossier_code, @fta_form, @exporter_name, @importer_country, @product_name, @hs_code,
                    @non_originating_hs_codes, @fob_usd, @vnm_usd, @vom_usd, @direct_labor_usd, @overhead_usd, @profit_usd,
                    @calculation_method, @rvc_build_down_pct, @rvc_build_up_pct, @rvc_pct, @threshold_pct, @meets_threshold,
                    @ctc_rule, @ctc_verified, @mfn_rate_pct, @fta_rate_pct, @tariff_savings_usd, @status,
                    @eco_number, @sha256_hash, @issued_at_utc, @issued_by, @notes, @audit_log_json, @created_at_utc, @updated_at_utc
                )
                """ + suffix;

            AddParam(cmd, "@dossier_code", d.DossierCode);
            AddParam(cmd, "@fta_form", d.FtaForm);
            AddParam(cmd, "@exporter_name", d.ExporterName);
            AddParam(cmd, "@importer_country", d.ImporterCountry);
            AddParam(cmd, "@product_name", d.ProductName);
            AddParam(cmd, "@hs_code", d.HsCode);
            AddParam(cmd, "@non_originating_hs_codes", d.NonOriginatingHsCodes);
            AddParam(cmd, "@fob_usd", (double)d.FobUsd);
            AddParam(cmd, "@vnm_usd", (double)d.VnmUsd);
            AddParam(cmd, "@vom_usd", (double)d.VomUsd);
            AddParam(cmd, "@direct_labor_usd", (double)d.DirectLaborUsd);
            AddParam(cmd, "@overhead_usd", (double)d.OverheadUsd);
            AddParam(cmd, "@profit_usd", (double)d.ProfitUsd);
            AddParam(cmd, "@calculation_method", d.CalculationMethod);
            AddParam(cmd, "@rvc_build_down_pct", (double)d.RvcBuildDownPct);
            AddParam(cmd, "@rvc_build_up_pct", (double)d.RvcBuildUpPct);
            AddParam(cmd, "@rvc_pct", (double)d.RvcPct);
            AddParam(cmd, "@threshold_pct", (double)d.ThresholdPct);
            AddParam(cmd, "@meets_threshold", d.MeetsThreshold ? 1 : 0);
            AddParam(cmd, "@ctc_rule", d.CtcRule);
            AddParam(cmd, "@ctc_verified", d.CtcVerified ? 1 : 0);
            AddParam(cmd, "@mfn_rate_pct", (double)d.MfnRatePct);
            AddParam(cmd, "@fta_rate_pct", (double)d.FtaRatePct);
            AddParam(cmd, "@tariff_savings_usd", (double)d.TariffSavingsUsd);
            AddParam(cmd, "@status", d.Status);
            AddParam(cmd, "@eco_number", (object?)d.EcoNumber ?? DBNull.Value);
            AddParam(cmd, "@sha256_hash", (object?)d.Sha256Hash ?? DBNull.Value);
            AddParam(cmd, "@issued_at_utc", (object?)d.IssuedAtUtc ?? DBNull.Value);
            AddParam(cmd, "@issued_by", (object?)d.IssuedBy ?? DBNull.Value);
            AddParam(cmd, "@notes", d.Notes);
            AddParam(cmd, "@audit_log_json", JsonSerializer.Serialize(d.AuditTrail, JsonOpts));
            AddParam(cmd, "@created_at_utc", d.CreatedAtUtc);
            AddParam(cmd, "@updated_at_utc", d.UpdatedAtUtc);

            return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        private static void AddParam(DbCommand cmd, string name, object value)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = name;
            p.Value = value;
            cmd.Parameters.Add(p);
        }

        private static CoRvcDossierDto ReadRow(DbDataReader r)
        {
            var auditJson = r.IsDBNull(31) ? "[]" : r.GetString(31);
            List<CoRvcAuditEntry> trail;
            try
            {
                trail = JsonSerializer.Deserialize<List<CoRvcAuditEntry>>(auditJson, JsonOpts) ?? [];
            }
            catch
            {
                trail = [];
            }

            return new CoRvcDossierDto
            {
                Id = r.GetInt32(0),
                DossierCode = r.GetString(1),
                FtaForm = r.GetString(2),
                ExporterName = r.GetString(3),
                ImporterCountry = r.GetString(4),
                ProductName = r.GetString(5),
                HsCode = r.GetString(6),
                NonOriginatingHsCodes = r.IsDBNull(7) ? string.Empty : r.GetString(7),
                FobUsd = Math.Round(Convert.ToDecimal(r.GetDouble(8)), 2),
                VnmUsd = Math.Round(Convert.ToDecimal(r.GetDouble(9)), 2),
                VomUsd = Math.Round(Convert.ToDecimal(r.GetDouble(10)), 2),
                DirectLaborUsd = Math.Round(Convert.ToDecimal(r.GetDouble(11)), 2),
                OverheadUsd = Math.Round(Convert.ToDecimal(r.GetDouble(12)), 2),
                ProfitUsd = Math.Round(Convert.ToDecimal(r.GetDouble(13)), 2),
                CalculationMethod = r.GetString(14),
                RvcBuildDownPct = Math.Round(Convert.ToDecimal(r.GetDouble(15)), 2),
                RvcBuildUpPct = Math.Round(Convert.ToDecimal(r.GetDouble(16)), 2),
                RvcPct = Math.Round(Convert.ToDecimal(r.GetDouble(17)), 2),
                ThresholdPct = Math.Round(Convert.ToDecimal(r.GetDouble(18)), 2),
                MeetsThreshold = r.GetInt32(19) == 1,
                CtcRule = r.GetString(20),
                CtcVerified = r.GetInt32(21) == 1,
                MfnRatePct = Math.Round(Convert.ToDecimal(r.GetDouble(22)), 2),
                FtaRatePct = Math.Round(Convert.ToDecimal(r.GetDouble(23)), 2),
                TariffSavingsUsd = Math.Round(Convert.ToDecimal(r.GetDouble(24)), 2),
                Status = r.GetString(25),
                EcoNumber = r.IsDBNull(26) ? null : r.GetString(26),
                Sha256Hash = r.IsDBNull(27) ? null : r.GetString(27),
                IssuedAtUtc = r.IsDBNull(28) ? null : r.GetString(28),
                IssuedBy = r.IsDBNull(29) ? null : r.GetString(29),
                Notes = r.IsDBNull(30) ? string.Empty : r.GetString(30),
                AuditTrail = trail,
                CreatedAtUtc = r.GetString(32),
                UpdatedAtUtc = r.GetString(33)
            };
        }

        private static List<CoRvcDossierDto> BuildSeedDossiers()
        {
            var baseTime = DateTime.UtcNow.AddDays(-12);

            CoRvcDossierDto Make(
                int idx,
                string code,
                string ftaForm,
                string exporter,
                string country,
                string product,
                string hs6,
                string vnmHs,
                decimal fob,
                decimal vnm,
                decimal vom,
                decimal labor,
                decimal overhead,
                decimal profit,
                string method,
                string ctcRule,
                bool ctcVerified,
                decimal mfn,
                decimal fta,
                string status,
                string? ecoNo,
                string notes)
            {
                var bd = Math.Round(Math.Clamp(((fob - vnm) / fob) * 100m, 0m, 100m), 2);
                var bu = Math.Round(Math.Clamp(((vom + labor + overhead + profit) / fob) * 100m, 0m, 100m), 2);
                var rvc = method == "BuildUp" ? bu : bd;
                var meets = rvc >= 40m;
                var savings = Math.Round(fob * Math.Max(0m, mfn - fta) / 100m, 2);
                var created = baseTime.AddHours(idx * 18).ToString("O");
                var updated = baseTime.AddHours(idx * 18 + 6).ToString("O");

                string? sha = null;
                string? issuedAt = null;
                string? issuedBy = null;
                var trail = new List<CoRvcAuditEntry>();

                if (status == "Issued_eCO" && !string.IsNullOrWhiteSpace(ecoNo))
                {
                    issuedAt = updated;
                    issuedBy = "Nguyễn Minh Quân (Phòng XNK)";
                    var payload = $"{code}|{ecoNo}|{hs6}|{ftaForm}|{fob.ToString("F2", CultureInfo.InvariantCulture)}|{vnm.ToString("F2", CultureInfo.InvariantCulture)}|{rvc.ToString("F2", CultureInfo.InvariantCulture)}|{issuedAt}";
                    sha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();

                    trail.Add(new CoRvcAuditEntry(
                        Id: $"aud_seed_{idx}_2",
                        ActionLabel: "Cấp chứng nhận e-C/O điện tử",
                        Actor: issuedBy,
                        ActorRole: "Cơ quan cấp C/O",
                        Timestamp: issuedAt,
                        Note: $"Đã ký số SHA-256 và phát hành {ecoNo} theo {ftaForm}.",
                        Before: BuildSnapshot(code, "Verified", null, null, rvc, meets, ctcVerified, savings),
                        After: BuildSnapshot(code, "Issued_eCO", ecoNo, sha, rvc, meets, ctcVerified, savings)));
                }

                trail.Add(new CoRvcAuditEntry(
                    Id: $"aud_seed_{idx}_1",
                    ActionLabel: "Khởi tạo & thẩm định bảng kê RVC",
                    Actor: "Trần Thu Hà (Chuyên viên XNK)",
                    ActorRole: "Xuất nhập khẩu",
                    Timestamp: created,
                    Note: notes,
                    Before: null,
                    After: BuildSnapshot(code, status == "Issued_eCO" ? "Verified" : status, null, null, rvc, meets, ctcVerified, savings)));

                return new CoRvcDossierDto
                {
                    DossierCode = code,
                    FtaForm = ftaForm,
                    ExporterName = exporter,
                    ImporterCountry = country,
                    ProductName = product,
                    HsCode = hs6,
                    NonOriginatingHsCodes = vnmHs,
                    FobUsd = fob,
                    VnmUsd = vnm,
                    VomUsd = vom,
                    DirectLaborUsd = labor,
                    OverheadUsd = overhead,
                    ProfitUsd = profit,
                    CalculationMethod = method,
                    RvcBuildDownPct = bd,
                    RvcBuildUpPct = bu,
                    RvcPct = rvc,
                    ThresholdPct = 40m,
                    MeetsThreshold = meets,
                    CtcRule = ctcRule,
                    CtcVerified = ctcVerified,
                    MfnRatePct = mfn,
                    FtaRatePct = fta,
                    TariffSavingsUsd = savings,
                    Status = status,
                    EcoNumber = ecoNo,
                    Sha256Hash = sha,
                    IssuedAtUtc = issuedAt,
                    IssuedBy = issuedBy,
                    Notes = notes,
                    AuditTrail = trail,
                    CreatedAtUtc = created,
                    UpdatedAtUtc = updated
                };
            }

            return
            [
                Make(1, "CO-ACFTA-2026-0101", "Form E (ACFTA)", "Công ty CP Chiếu sáng Việt Á", "Trung Quốc (CN)",
                    "Đèn LED công nghiệp Highbay 150W", "940542", "854141, 850440",
                    68500m, 29455m, 26000m, 6200m, 3900m, 2945m, "BuildDown", "CTH", true, 12m, 0m,
                    "Issued_eCO", "VN-FE-2026-010188", "Đạt RVC 57.00% (Build-Down) & CTH; đã cấp e-C/O Form E."),

                Make(2, "CO-ATIGA-2026-0102", "Form D (ATIGA)", "Công ty TNHH Nông sản Đồng Tháp", "Thái Lan (TH)",
                    "Gạo thơm ST25 đóng túi hút chân không 5kg", "100630", "392321",
                    94000m, 14100m, 64500m, 7100m, 4300m, 4000m, "BuildDown", "CC", true, 10m, 0m,
                    "Issued_eCO", "VN-FD-2026-010274", "Hàm lượng nội địa đạt 85.00%; truyền thành công ASEAN Single Window."),

                Make(3, "CO-EVFTA-2026-0103", "EUR.1 (EVFTA)", "Công ty CP Thủy sản Minh Hải", "Đức (DE)",
                    "Tôm sú bóc nõn đông lạnh IQF", "030617", "392010",
                    142000m, 34080m, 81200m, 12600m, 7800m, 6320m, "BuildDown", "CC", true, 14m, 0m,
                    "Verified", null, "Đã kiểm chứng bảng kê nguyên liệu nội địa RVC 76.00%, sẵn sàng cấp EUR.1."),

                Make(4, "CO-CPTPP-2026-0104", "CPTPP", "Công ty CP Nội thất Gỗ Nam Việt", "Nhật Bản (JP)",
                    "Bàn ăn gỗ sồi ghép thanh xuất khẩu", "940360", "440791, 830242",
                    118500m, 53325m, 38500m, 12800m, 7400m, 6475m, "BuildUp", "CTH", true, 11.5m, 0m,
                    "Verified", null, "Đạt RVC Build-Up 55.00% (VOM + Nhân công + Chi phí chung + Lợi nhuận)."),

                Make(5, "CO-AKFTA-2026-0105", "Form AK (AKFTA)", "Công ty TNHH Điện tử Bắc Ninh", "Hàn Quốc (KR)",
                    "Cụm dây cáp kết nối nguồn công nghiệp", "854442", "740811, 853669",
                    76200m, 36576m, 23400m, 8100m, 4800m, 3324m, "BuildDown", "CTH", true, 10.5m, 0m,
                    "Issued_eCO", "VN-AK-2026-010539", "Đạt RVC 52.00% theo quy tắc cộng gộp ASEAN–Hàn Quốc."),

                Make(6, "CO-EVFTA-2026-0106", "EUR.1 (EVFTA)", "Công ty CP Dệt may Bình Dương", "Pháp (FR)",
                    "Áo sơ mi dệt kim cotton hữu cơ", "610510", "520812, 960621",
                    88400m, 49504m, 21200m, 9500m, 4600m, 3596m, "BuildDown", "CTH", true, 12m, 0m,
                    "Draft", null, "RVC 44.00% sát ngưỡng 40%, chờ rà soát hóa đơn vải đầu vào."),

                Make(7, "CO-ACFTA-2026-0107", "Form E (ACFTA)", "Công ty TNHH Cơ khí Chính xác Hải Phòng", "Trung Quốc (CN)",
                    "Ống thép hàn mạ kẽm phi 60mm", "730630", "730619, 720839",
                    61000m, 42700m, 9200m, 4300m, 2800m, 2000m, "BuildDown", "CTH", false, 12m, 0m,
                    "Rejected_LowRvc", null, "RVC chỉ đạt 30.00% (< 40%) và trùng nhóm HS 7306 với phôi nhập khẩu."),

                Make(8, "CO-CPTPP-2026-0108", "CPTPP", "Công ty CP Cà phê Tây Nguyên", "Canada (CA)",
                    "Cà phê Robusta rang xay đặc sản", "090121", "760720",
                    105000m, 22050m, 62500m, 9400m, 6200m, 4850m, "BuildUp", "CTSH", true, 9.5m, 0m,
                    "Issued_eCO", "VN-CPTPP-2026-010812", "RVC Build-Up đạt 79.00%, hưởng thuế suất 0% tại Canada."),

                Make(9, "CO-ATIGA-2026-0109", "Form D (ATIGA)", "Công ty TNHH Nhựa Kỹ thuật Long An", "Indonesia (ID)",
                    "Vỏ thiết bị nhựa ABS ép phun", "392690", "390330, 320611",
                    52800m, 27456m, 14800m, 5300m, 3100m, 2144m, "BuildDown", "CTH", true, 10m, 0m,
                    "Verified", null, "Đạt RVC 48.00% và chuyển đổi nhóm 3903 → 3926; chờ phát hành e-C/O."),

                Make(10, "CO-AKFTA-2026-0110", "Form AK (AKFTA)", "Công ty CP Gia công Bo mạch Việt Hàn", "Hàn Quốc (KR)",
                    "Bo mạch điều khiển nguồn PCBA SMD", "853400", "853400, 854231",
                    134000m, 91120m, 21400m, 10900m, 6400m, 4180m, "BuildDown", "CTH", false, 8m, 0m,
                    "Rejected_LowRvc", null, "Tỷ lệ VNM quá cao (68%), RVC đạt 32.00% < 40% và chưa đạt CTH."),

                Make(11, "CO-EVFTA-2026-0111", "EUR.1 (EVFTA)", "Công ty TNHH Da giày Thanh Hóa", "Hà Lan (NL)",
                    "Giày thể thao đế cao su tự nhiên", "640411", "540742, 400122",
                    126000m, 79380m, 25200m, 11800m, 5900m, 3720m, "BuildDown", "CC", true, 14m, 0m,
                    "Verified", null, "RVC 37.00% < 40% nhưng đã xác minh chuyển đổi Chương (CC: 54/40 → 64) hợp lệ EVFTA."),

                Make(12, "CO-ATIGA-2026-0112", "Form D (ATIGA)", "Công ty CP Chế biến Hạt điều Bình Phước", "Malaysia (MY)",
                    "Hạt điều rang muối đóng lon 500g", "080132", "731021",
                    83500m, 20875m, 46200m, 8100m, 4900m, 3425m, "BuildDown", "CTH", true, 10m, 0m,
                    "Draft", null, "Đạt RVC 75.00% (Build-Down), hồ sơ đang hoàn tất chứng từ vận tải.")
            ];
        }
    }
}

public sealed record CoRvcCalculateRequest(
    decimal FobUsd,
    decimal VnmUsd,
    decimal VomUsd = 0m,
    decimal DirectLaborUsd = 0m,
    decimal OverheadUsd = 0m,
    decimal ProfitUsd = 0m,
    string? FtaForm = "Form E (ACFTA)",
    string? Method = "BuildDown",
    string? FinishedHsCode = null,
    string? NonOriginatingHsCodes = null,
    string? CtcRule = "CTH",
    decimal? MfnRatePct = null,
    decimal? FtaRatePct = null,
    decimal ThresholdPct = 40m);

public sealed record CtcEvaluationResult(
    string Rule,
    bool Evaluated,
    bool Passed,
    string Detail,
    List<string> ConflictingHsCodes);

public sealed record FtaComparisonItem(
    string FtaForm,
    string FtaCode,
    string Market,
    decimal ThresholdPct,
    decimal RvcPct,
    bool MeetsThreshold,
    bool QualifiedOverall,
    decimal MfnRatePct,
    decimal FtaRatePct,
    decimal TariffSavingsUsd,
    string LegalRef);

public sealed record CoRvcCalculationResult(
    string FtaForm,
    string Method,
    decimal FobUsd,
    decimal VnmUsd,
    decimal VomUsd,
    decimal DirectLaborUsd,
    decimal OverheadUsd,
    decimal ProfitUsd,
    decimal DomesticValueUsd,
    decimal RvcBuildDownPct,
    decimal RvcBuildUpPct,
    decimal EffectiveRvcPct,
    decimal ThresholdPct,
    bool MeetsRvcThreshold,
    decimal GapToThresholdPct,
    CtcEvaluationResult CtcCheck,
    bool QualifiedOverall,
    decimal MfnRatePct,
    decimal FtaRatePct,
    decimal TariffSavingsUsd,
    string BuildDownFormulaText,
    string BuildUpFormulaText,
    string LegalBasis,
    List<FtaComparisonItem> FtaComparisons);

public sealed record CreateCoRvcDossierRequest(
    string? DossierCode,
    string? FtaForm,
    string? ExporterName,
    string? ImporterCountry,
    string ProductName,
    string HsCode,
    string? NonOriginatingHsCodes,
    decimal FobUsd,
    decimal VnmUsd,
    decimal VomUsd = 0m,
    decimal DirectLaborUsd = 0m,
    decimal OverheadUsd = 0m,
    decimal ProfitUsd = 0m,
    string? Method = "BuildDown",
    string? CtcRule = "CTH",
    bool CtcVerified = false,
    decimal? MfnRatePct = null,
    decimal? FtaRatePct = null,
    decimal ThresholdPct = 40m,
    string? Status = null,
    bool AutoVerify = false,
    string? Notes = null,
    string? Actor = null);

public sealed record VerifyCtcRequest(
    bool Verified,
    string? CtcRule = null,
    string? Note = null,
    string? Actor = null);

public sealed record IssueEcoRequest(
    bool CtcOverrideVerified = false,
    string? CtcRule = null,
    string? Note = null,
    string? Actor = null);

public sealed record BatchIssueEcoRequest(
    List<int> Ids,
    bool CtcOverrideVerified = false,
    string? Note = null,
    string? Actor = null);

public sealed record CoRvcAuditEntry(
    string Id,
    string ActionLabel,
    string Actor,
    string ActorRole,
    string Timestamp,
    string Note,
    Dictionary<string, object?>? Before,
    Dictionary<string, object?>? After);

public sealed class CoRvcDossierDto
{
    public int Id { get; set; }
    public string DossierCode { get; set; } = string.Empty;
    public string FtaForm { get; set; } = string.Empty;
    public string ExporterName { get; set; } = string.Empty;
    public string ImporterCountry { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string HsCode { get; set; } = string.Empty;
    public string NonOriginatingHsCodes { get; set; } = string.Empty;
    public decimal FobUsd { get; set; }
    public decimal VnmUsd { get; set; }
    public decimal VomUsd { get; set; }
    public decimal DirectLaborUsd { get; set; }
    public decimal OverheadUsd { get; set; }
    public decimal ProfitUsd { get; set; }
    public string CalculationMethod { get; set; } = "BuildDown";
    public decimal RvcBuildDownPct { get; set; }
    public decimal RvcBuildUpPct { get; set; }
    public decimal RvcPct { get; set; }
    public decimal ThresholdPct { get; set; } = 40m;
    public bool MeetsThreshold { get; set; }
    public string CtcRule { get; set; } = "CTH";
    public bool CtcVerified { get; set; }
    public decimal MfnRatePct { get; set; }
    public decimal FtaRatePct { get; set; }
    public decimal TariffSavingsUsd { get; set; }
    public string Status { get; set; } = "Draft";
    public string? EcoNumber { get; set; }
    public string? Sha256Hash { get; set; }
    public string? IssuedAtUtc { get; set; }
    public string? IssuedBy { get; set; }
    public string Notes { get; set; } = string.Empty;
    public List<CoRvcAuditEntry> AuditTrail { get; set; } = [];
    public string CreatedAtUtc { get; set; } = string.Empty;
    public string UpdatedAtUtc { get; set; } = string.Empty;
}
