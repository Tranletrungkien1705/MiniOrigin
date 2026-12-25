using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace MiniOrigin.Services;

/// <summary>Phân biệt người đã được cấp vai với tài khoản bên ngoài. Người bên ngoài đăng nhập được nhưng không dùng được API nghiệp vụ.</summary>
public static class AccessRules
{
    // Liệt kê vai được phép (danh mục vai của MiniSSO và vai riêng của ứng dụng): vai lạ, "service" là bên ngoài.
    private static readonly HashSet<string> Known = new(["Admin", "SuperAdmin", "SystemTenantAdmin", "NetworkAdmin", "CompanyAdmin", "Manager", "Director", "HR", "Sales",
        "Accountant", "Warehouse", "Kho", "DropshipManager", "User", "Xuất nhập khẩu", "XNK", "Exporter", "Hải quan"], StringComparer.OrdinalIgnoreCase);

    public static bool IsExternal(ClaimsPrincipal user)
    {
        var roles = user.Claims.Where(c => c.Type is "role" or "roles" or ClaimTypes.Role)
            .SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToList();
        return user.Claims.Any(c => c.Type == "tenant" && c.Value.Equals("CHUA-GAN", StringComparison.OrdinalIgnoreCase)) // tự đăng ký ở MiniSSO, chưa được gán tổ chức
            || (roles.Count > 0 && !roles.Any(Known.Contains));
    }

    public static async Task Run(HttpContext ctx, Func<Task> next)
    {
        var endpoint = ctx.GetEndpoint();
        var business = endpoint?.Metadata.GetMetadata<ControllerActionDescriptor>() != null
            || ctx.Request.Path.StartsWithSegments("/api/import")
            || endpoint != null && ctx.Request.Path.StartsWithSegments("/api/v1/copilot"); // trợ lý đọc và soạn dữ liệu theo vai nên cũng là nghiệp vụ
        if (business && endpoint!.Metadata.GetMetadata<IAllowAnonymous>() == null && ctx.User.Identity?.IsAuthenticated == true && ctx.User.FindFirst("auth_method")?.Value != "apikey" && IsExternal(ctx.User))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            await ctx.Response.WriteAsJsonAsync(new { errorCode = "ACCOUNT_NOT_ASSIGNED", error = "Tài khoản chưa được cấp vai trò trong hệ thống. Hãy nhờ quản trị viên cấp quyền." });
            return;
        }
        await next();
    }
}
