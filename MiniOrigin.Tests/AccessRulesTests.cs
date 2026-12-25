using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using MiniOrigin.Services;
using Xunit;

namespace MiniOrigin.Tests;

public class AccessRulesTests
{
    [Theory]
    [InlineData("role=service", 403)]
    [InlineData("role=VaiLa", 403)]
    [InlineData("role=Admin;tenant=CHUA-GAN", 403)]
    [InlineData("role=User", 200)]
    [InlineData("role=Admin", 200)]
    public async Task VaiLaVaNguoiChuaGan_KhongDungDuocApiNghiepVu(string claims, int status)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Path = "/api/import/products";
        ctx.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(), "thử"));
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity(claims.Split(';').Select(p => p.Split('=')).Select(p => new Claim(p[0], p[1])), "Test"));
        await AccessRules.Run(ctx, () => Task.CompletedTask);
        Assert.Equal(status, ctx.Response.StatusCode);
    }

    // Trợ lý không phải controller nhưng vẫn đọc và soạn dữ liệu theo vai.
    [Theory]
    [InlineData("role=service", 403)]
    [InlineData("role=Admin;tenant=CHUA-GAN", 403)]
    [InlineData("role=User", 200)]
    public async Task VaiLaVaNguoiChuaGan_KhongDungDuocTroLy(string claims, int status)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Path = "/api/v1/copilot/chat";
        ctx.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(), "thử"));
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity(claims.Split(';').Select(p => p.Split('=')).Select(p => new Claim(p[0], p[1])), "Test"));
        await AccessRules.Run(ctx, () => Task.CompletedTask);
        Assert.Equal(status, ctx.Response.StatusCode);
    }
}
