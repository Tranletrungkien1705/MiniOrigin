using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MiniOrigin.Data;
using MiniOrigin.Models;
using Xunit;

namespace MiniOrigin.Tests;

/// <summary>Khóa API mẫu có trong mã nguồn: ngoài máy phát triển phải bị từ chối kể cả khi còn trong cơ sở dữ liệu.</summary>
public class SampleApiKeyTests
{
    [Fact]
    public async Task KhoaMau_OProduction_Nhan401_KhoaThatVanChay()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"miniorigin_key_{Guid.NewGuid():N}.db");
        Environment.SetEnvironmentVariable("CONNECTION_STRING", $"Data Source={dbPath}");
        Environment.SetEnvironmentVariable("SSO_AUTHORITY", "http://127.0.0.1:9");
        await using var factory = new WebApplicationFactory<TenantContext>().WithWebHostBuilder(b => b.UseEnvironment("Production"));
        using var http = factory.CreateClient();
        const string realKey = "khoa-that-cua-don-vi-kiem-thu";
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Orgs.Add(new Org { Id = Guid.NewGuid(), Name = "Đơn vị cũ còn khóa mẫu", ApiKey = TenantContext.DefaultApiKey });
            db.Orgs.Add(new Org { Id = Guid.NewGuid(), Name = "Đơn vị thật", ApiKey = realKey });
            await db.SaveChangesAsync(); // khóa là duy nhất: lưu được nghĩa là bộ nạp không ghi khóa mẫu
        }

        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync(http, TenantContext.DefaultApiKey));
        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync(http, null));
        var accepted = await CallAsync(http, realKey);
        Assert.True(accepted is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) && (int)accepted < 500, accepted.ToString());
    }

    [Fact]
    public async Task Khach_KhongDungDuocTroLyVaKhongGhiDuoc()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"miniorigin_guest_{Guid.NewGuid():N}.db");
        Environment.SetEnvironmentVariable("CONNECTION_STRING", $"Data Source={dbPath}");
        Environment.SetEnvironmentVariable("SSO_AUTHORITY", "http://127.0.0.1:9");
        await using var factory = new WebApplicationFactory<TenantContext>().WithWebHostBuilder(b => b.UseEnvironment("Production"));
        using var http = factory.CreateClient();
        foreach (var path in new[] { "/api/v1/copilot/apis", "/api/v1/copilot/history", "/api/v1/copilot/audit" })
        {
            using var res = await http.GetAsync(path);
            Assert.True(res.StatusCode == HttpStatusCode.Unauthorized, $"{path}: {res.StatusCode}");
        }
        foreach (var path in new[] { "/api/v1/copilot/chat", "/api/v1/copilot/confirm/thu", "/api/v1/copilot/cancel/thu" })
        {
            using var res = await http.PostAsJsonAsync(path, new { message = "Liệt kê dữ liệu", role = "Admin", ids = new[] { "thu" } });
            Assert.True(res.StatusCode == HttpStatusCode.Unauthorized, $"{path}: {res.StatusCode}");
        }
    }

    [Fact]
    public void KhoaMau_ChiDungDuocOMayPhatTrien()
    {
        Assert.False(TenantContext.IsBlockedSampleKey(TenantContext.DefaultApiKey, "Development"));
        Assert.True(TenantContext.IsBlockedSampleKey(TenantContext.DefaultApiKey, "Staging"));
        Assert.Equal(TenantContext.DefaultApiKey, TenantContext.SeedKey(TenantContext.DefaultApiKey, "Development"));
        Assert.NotEqual(TenantContext.DefaultApiKey, TenantContext.SeedKey(TenantContext.DefaultApiKey, "Production"));
    }

    private static async Task<HttpStatusCode> CallAsync(HttpClient http, string? key)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/orgs");
        if (key != null) req.Headers.Add("X-Api-Key", key);
        using var res = await http.SendAsync(req);
        return res.StatusCode;
    }
}
