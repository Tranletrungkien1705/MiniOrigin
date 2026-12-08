using MiniOrigin.Models;

namespace MiniOrigin.Services;

public static class Ui
{
    public static string GlnType(GlnType t) => t switch
    {
        Models.GlnType.Farm => "Trang trại",
        Models.GlnType.Factory => "Nhà máy",
        Models.GlnType.Warehouse => "Kho",
        Models.GlnType.Store => "Cửa hàng",
        Models.GlnType.Transport => "Vận chuyển",
        Models.GlnType.Port => "Cảng biển",
        Models.GlnType.CustomsGate => "Cửa khẩu",
        _ => t.ToString()
    };

    public static string GlnIcon(GlnType t) => t switch
    {
        Models.GlnType.Farm => "bi-tree",
        Models.GlnType.Factory => "bi-buildings",
        Models.GlnType.Warehouse => "bi-box-seam",
        Models.GlnType.Store => "bi-shop",
        Models.GlnType.Transport => "bi-truck",
        Models.GlnType.Port => "bi-water",
        Models.GlnType.CustomsGate => "bi-shield-check",
        _ => "bi-geo-alt"
    };

    public static (string text, string css) Lot(LotStatus s) => s switch
    {
        LotStatus.Open => ("Đang mở", "primary"),
        LotStatus.Shipped => ("Đã xuất", "info"),
        LotStatus.Sold => ("Đã bán", "success"),
        LotStatus.Recalled => ("Thu hồi", "danger"),
        LotStatus.Draft => ("Nháp", "secondary"),
        LotStatus.QcPending => ("Chờ QC", "warning"),
        LotStatus.Quarantined => ("Cách ly", "danger"),
        LotStatus.Released => ("Đạt chuẩn", "success"),
        _ => (s.ToString(), "secondary")
    };

    public static (string text, string css) CoStatus(CoCertStatus s) => s switch
    {
        CoCertStatus.Draft => ("Nháp (Draft)", "secondary"),
        CoCertStatus.HsCodeVerified => ("Đã kiểm HS Code", "info"),
        CoCertStatus.RvcCalculated => ("Đạt RVC >=40%", "primary"),
        CoCertStatus.Approved => ("Đã phê duyệt", "warning"),
        CoCertStatus.Issued => ("Đã cấp C/O", "success"),
        CoCertStatus.Rejected => ("Từ chối", "danger"),
        CoCertStatus.Revoked => ("Thu hồi C/O", "danger"),
        _ => (s.ToString(), "secondary")
    };
}
