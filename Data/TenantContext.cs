namespace MiniOrigin.Data;
public interface ITenantContext { Guid OrgId { get; set; } }
public sealed class TenantContext : ITenantContext
{
    public static readonly Guid DefaultOrgId = new("bbbbbbbb-0000-4000-8000-000000000001");
    public const string DefaultApiKey = "demo-origin";
    public const string CookieName = "org_key";
    public Guid OrgId { get; set; } = DefaultOrgId;

    // Khóa mẫu nằm trong mã nguồn nên chỉ dùng được trên máy phát triển, kể cả khi còn trong cơ sở dữ liệu.
    private static readonly string[] SampleKeys = [DefaultApiKey];

    private static string? EnvironmentName =>
        Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");

    public static bool IsBlockedSampleKey(string? key, string? environment = null) =>
        key != null && SampleKeys.Contains(key.Trim(), StringComparer.OrdinalIgnoreCase)
        && !string.Equals(environment ?? EnvironmentName, "Development", StringComparison.OrdinalIgnoreCase);

    /// <summary>Khóa ghi vào cơ sở dữ liệu lúc nạp dữ liệu đầu: ngoài máy phát triển thì sinh ngẫu nhiên.</summary>
    public static string SeedKey(string sampleKey, string? environment = null) =>
        IsBlockedSampleKey(sampleKey, environment)
            ? Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)).ToLowerInvariant()
            : sampleKey;
}
