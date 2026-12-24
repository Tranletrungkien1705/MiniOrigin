using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using MiniOrigin.Data;
using Xunit;

namespace MiniOrigin.Tests;

[Collection("VinaProcessEnvironment")] // đổi biến môi trường của cả tiến trình
public class CorsTests
{
    [Theory]
    [InlineData("https://miniorigin-huug.onrender.com", true)]
    [InlineData("https://ke-gian.onrender.com", false)]
    [InlineData("http://localhost:5173", false)]
    public async Task ChiNhanDiaChiCuaApp(string origin, bool allowed)
    {
        string[] names = ["ASPNETCORE_ENVIRONMENT", "CONNECTION_STRING", "SSO_AUTHORITY", "CORS_ALLOWED_HOSTS"];
        var old = names.Select(Environment.GetEnvironmentVariable).ToArray();
        try
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Production");
            Environment.SetEnvironmentVariable("CONNECTION_STRING", $"Data Source={Path.Combine(Path.GetTempPath(), $"miniorigin_cors_{Guid.NewGuid():N}.db")}");
            Environment.SetEnvironmentVariable("SSO_AUTHORITY", "http://sso.invalid");
            Environment.SetEnvironmentVariable("CORS_ALLOWED_HOSTS", "miniorigin-huug.onrender.com");
            await using var factory = new WebApplicationFactory<TenantContext>().WithWebHostBuilder(b => b.UseEnvironment("Production"));
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Add("Origin", origin);
            using var res = await client.GetAsync("/healthz");
            Assert.Equal(allowed, res.Headers.TryGetValues("Access-Control-Allow-Origin", out var got) && got.Single() == origin);
        }
        finally
        {
            for (var i = 0; i < names.Length; i++) Environment.SetEnvironmentVariable(names[i], old[i]);
        }
    }
}
