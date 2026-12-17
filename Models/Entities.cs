namespace MiniOrigin.Models;

public interface IOrgOwned { Guid OrgId { get; set; } }

public enum GlnType { Farm = 0, Factory = 1, Warehouse = 2, Store = 3, Transport = 4, Port = 5, CustomsGate = 6 }
public enum LotStatus { Open = 0, Shipped = 1, Sold = 2, Recalled = 3, Draft = 4, QcPending = 5, Quarantined = 6, Released = 7 }
public enum CoCertStatus { Draft = 0, HsCodeVerified = 1, RvcCalculated = 2, Approved = 3, Issued = 4, Rejected = 5, Revoked = 6 }

public class Org
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? TaxCode { get; set; }
    public string? ExporterRegNo { get; set; }
    public string DefaultCurrency { get; set; } = "USD";
    public string? Address { get; set; }
    public string? LegalRepresentative { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string ApiKey { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Global Location Number — địa điểm chuẩn GS1
public class Gln : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";               // 13 chữ số GLN
    public string Name { get; set; } = "";
    public GlnType Type { get; set; }
    public string CountryCode { get; set; } = "VN";
    public string? ProvinceCity { get; set; }
    public string? Address { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? CertStandard { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

// Critical Tracking Event — loại sự kiện EPCIS 2.0 (Commissioning, Packing, Shipping, Customs, Receiving...)
public class Cte : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string EpcisEventType { get; set; } = "ObjectEvent";
    public string BizStepUri { get; set; } = "urn:epcglobal:cbv:bizstep:commissioning";
    public string Icon { get; set; } = "bi-record-circle";
    public int Ordinal { get; set; }
    public bool IsSystemDefault { get; set; }
    public List<KdeDef> Kdes { get; set; } = new();
}

// Key Data Element — định nghĩa 1 trường dữ liệu thuộc 1 CTE
public class KdeDef : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int CteId { get; set; }
    public Cte? Cte { get; set; }
    public string Key { get; set; } = "";                // định danh (temperature)
    public string Label { get; set; } = "";              // hiển thị (Nhiệt độ)
    public string DataType { get; set; } = "text";
    public string? Unit { get; set; }
    public decimal? MinValue { get; set; }
    public decimal? MaxValue { get; set; }
    public bool Required { get; set; }
    public int Ordinal { get; set; }
}

public class Product : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public string? Gtin14 { get; set; }
    public string Name { get; set; } = "";
    public string? HsCode { get; set; }
    public string Category { get; set; } = "Tổng hợp";
    public string? Unit { get; set; }
    public decimal NetWeightKg { get; set; } = 1m;
    public decimal StandardYieldPct { get; set; } = 95m;
    public string DefaultOriginRule { get; set; } = "RVC(40%)";
    public decimal FobUnitPrice { get; set; }
    public string? ImageUrl { get; set; }
    public string? MediaUrls { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

// Lô sản xuất — đơn vị truy xuất
public class Lot : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";               // Mã lô (GLOBAL unique — tra cứu công khai)
    public string? BatchNumber { get; set; }
    public int? ProductId { get; set; }
    public Product? Product { get; set; }
    public string ProductName { get; set; } = "";
    public string? HsCode { get; set; }
    public int? OriginGlnId { get; set; }
    public Gln? OriginGln { get; set; }
    public decimal Quantity { get; set; }
    public string? Unit { get; set; }
    public decimal FobUnitValue { get; set; }
    public string Currency { get; set; } = "USD";
    public LotStatus Status { get; set; } = LotStatus.Open;
    public bool ParentRecallFlag { get; set; }
    public string? RecallReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<TraceEvent> Events { get; set; } = new();
}

// Phả hệ lô: lô con (thành phẩm) ← lô cha (nguyên liệu / bán thành phẩm)
public class LotLink : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int ChildLotId { get; set; }                  // lô kết quả
    public int ParentLotId { get; set; }                 // lô đầu vào
    public decimal? Quantity { get; set; }
    public decimal? YieldPct { get; set; }
}

// Sự kiện thực tế gắn với lô (1 CTE tại 1 GLN + giá trị KDE + EPCIS 2.0 BizStep + SHA256 Hash Chain)
public class TraceEvent : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int LotId { get; set; }
    public Lot? Lot { get; set; }
    public int CteId { get; set; }
    public string CteName { get; set; } = "";
    public string CteIcon { get; set; } = "bi-record-circle";
    public string BizStep { get; set; } = "Commissioning";
    public string Disposition { get; set; } = "active";
    public int? GlnId { get; set; }
    public string? GlnName { get; set; }
    public DateTime EventTime { get; set; } = DateTime.Now;
    public string? Operator { get; set; }
    public string? Note { get; set; }
    public string KdeJson { get; set; } = "{}";          // {"temperature":"4","lot":"A1"}
    public string? PrevEventHash { get; set; }
    public string? EventHash { get; set; }
    public int Sequence { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Hiệp định Thương mại Tự do & Mẫu C/O
public class FtaAgreement : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";               // ACFTA, ATIGA, RCEP, EVFTA
    public string Name { get; set; } = "";
    public string CoFormName { get; set; } = "";         // Form E, Form D, Form RCEP, EUR.1
    public decimal DefaultRvcThresholdPct { get; set; } = 40m;
    public decimal DeMinimisPct { get; set; } = 10m;
    public int CoValidityMonths { get; set; } = 12;
    public string MemberCountries { get; set; } = "VN,CN,ASEAN";
    public bool IsActive { get; set; } = true;
}

// Danh mục Mã HS Code & Quy tắc PSR (Product Specific Rules)
public class HsCodeMaster : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string HsCode { get; set; } = "";             // 9405.21.90
    public string DescriptionVi { get; set; } = "";
    public string Chapter2 { get; set; } = "";
    public string Heading4 { get; set; } = "";
    public decimal MfnTaxRatePct { get; set; } = 15m;
    public decimal FtaTaxRatePct { get; set; } = 0m;
    public decimal AtigaTaxPct { get; set; } = 0m;
    public decimal AcftaTaxPct { get; set; } = 0m;
    public decimal AkftaTaxPct { get; set; } = 0m;
    public decimal EvftaTaxPct { get; set; } = 5m;
    public bool HasTariffQuota { get; set; }
    public decimal QuotaVolumeTon { get; set; }
    public decimal QuotaUsedTon { get; set; }
    public string? ImportControlNote { get; set; }
    public string PsrRule { get; set; } = "RVC(40%) or CTH";
    public decimal RvcMinPct { get; set; } = 40m;
    public bool IsActive { get; set; } = true;
}

// Định mức BOM cấu phần VOM/VNM tính RVC
public class ProductBomItem : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public string ComponentName { get; set; } = "";
    public string ComponentHsCode { get; set; } = "";
    public string OriginCountryCode { get; set; } = "VN";
    public bool IsOriginating { get; set; } = true;      // true = VOM, false = VNM
    public decimal QtyPerUnit { get; set; } = 1m;
    public decimal UnitCost { get; set; }
    public string Currency { get; set; } = "USD";
}

// Hồ sơ Chứng nhận Xuất xứ C/O Form E / Form D:
// Draft -> HsCodeVerified -> RvcCalculated (>=40%) -> Approved -> Issued (+ Rejected/Revoked)
public class CoCertificate : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string CoNumber { get; set; } = "";
    public string FormType { get; set; } = "Form E";     // Form E, Form D, RCEP, EUR.1
    public string FtaCode { get; set; } = "ACFTA";
    public int? LotId { get; set; }
    public Lot? Lot { get; set; }
    public string LotCode { get; set; } = "";
    public int? ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string HsCode { get; set; } = "";
    public string DestinationCountry { get; set; } = "CN";
    public decimal FobTotalValue { get; set; }
    public decimal VnmTotalValue { get; set; }
    public decimal VomTotalValue { get; set; }
    public decimal CalculatedRvcPct { get; set; }
    public decimal RvcThresholdPct { get; set; } = 40m;
    public string CriterionUsed { get; set; } = "RVC";   // WO, RVC, CTH
    public decimal MfnDutyRatePct { get; set; } = 15m;
    public decimal FtaDutyRatePct { get; set; } = 0m;
    public decimal DutySavedAmount { get; set; }
    public CoCertStatus Status { get; set; } = CoCertStatus.Draft;
    public string? VerifiedBy { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? IssuedAt { get; set; }
    public string? RejectionReason { get; set; }
    public string? Notes { get; set; }
    public string DossierChecklistJson { get; set; } = "{}";
    public string? VerificationHash { get; set; }
    public decimal RvcBuildUpPct { get; set; }
    public bool CumulationApplied { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Tờ khai Hải quan VNACCS & Theo dõi Nợ C/O (30 ngày)
public class CustomsDeclaration : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string DeclNo { get; set; } = "";
    public string PortName { get; set; } = "Cảng Cát Lái";
    public string ChannelColor { get; set; } = "Green";      // Green, Yellow, Red
    public int? CoCertificateId { get; set; }
    public CoCertificate? CoCertificate { get; set; }
    public string? CoNumber { get; set; }
    public string HsCode { get; set; } = "";
    public string ProductSummary { get; set; } = "";
    public decimal FobValueUsd { get; set; }
    public decimal MfnDutyUsd { get; set; }
    public decimal FtaDutyUsd { get; set; }
    public decimal DutySavedUsd { get; set; }
    public string CoDebtStatus { get; set; } = "Cleared";    // Cleared, PendingCO, Overdue
    public DateTime? CoDueDate { get; set; }
    public DateTime RegisteredAt { get; set; } = DateTime.UtcNow;
    public DateTime? ClearedAt { get; set; }
    public string? Notes { get; set; }
}
