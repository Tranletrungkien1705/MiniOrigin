using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("VinaCore.Core.Tests")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MiniPIM.Tests")]
namespace VinaCore.Core.Auth;

public enum VinaWorkspaceProofState { UNKNOWN, VERIFIED, REVOKED }

// Caller must supply exact native mapping from its own authorized DB after effective Org resolution.
// Central TenantId is MiniSSO's identifier; NEVER a downstream app OrgId.
public sealed record VinaNativeOrgProof(Guid AuthorityTenantId, string AuthorityTenantCode, Guid EffectiveOrgId, string MappingVersion);
// ResolvedEffectiveOrgId comes from the app's actual native read-only resolver, independently compared with its mapping proof.
public sealed record VinaResolvedNativeOrg(VinaNativeOrgProof Proof,Guid ResolvedEffectiveOrgId);
public sealed record VinaWorkspaceRequest(string AppCode, string Issuer, string AuthorityOrigin, string BearerScheme,
    string AccessTokenCookieName, IReadOnlyCollection<string> OrgOverrideCookieNames, IReadOnlyCollection<string> OrgOverrideHeaderNames, Guid EffectiveOrgId);
public sealed record VinaSignedWorkspaceIdentity(Guid ActorId, Guid SessionId, string Tenant, string ClientId,
    string Issuer, string TokenId, string Email, IReadOnlyList<string> Roles, IReadOnlyList<string> AppAccess);
public sealed record VinaAuthorityReceipt(Guid TenantId, string TenantCode, DateTimeOffset CheckedAtUtc);
public sealed class VinaVerifiedWorkspace
{
    internal VinaVerifiedWorkspace(VinaSignedWorkspaceIdentity identity,VinaAuthorityReceipt authority,VinaNativeOrgProof native,string app,string key,long born)
    { Identity=identity with { Roles=Array.AsReadOnly(identity.Roles.ToArray()), AppAccess=Array.AsReadOnly(identity.AppAccess.ToArray()) }; Authority=authority; Native=native; AppCode=app; ScopeKey=key; _born=born; }
    private readonly long _born;
    public bool IsFresh => System.Diagnostics.Stopwatch.GetElapsedTime(_born) <= TimeSpan.FromSeconds(5);
    internal VinaSignedWorkspaceIdentity Identity { get; }
    public Guid ActorId=>Identity.ActorId;
    public Guid SessionId=>Identity.SessionId;
    public string Tenant=>Identity.Tenant;
    public IReadOnlyList<string> Roles=>Identity.Roles;
    public VinaAuthorityReceipt Authority { get; }
    public VinaNativeOrgProof Native { get; }
    public string AppCode { get; }
    public string ScopeKey { get; }
}
public sealed record VinaWorkspaceResult(VinaWorkspaceProofState State,VinaVerifiedWorkspace? Workspace=null);

/// <summary>Opt-in proof, NOT auth middleware. No decoded JWT as identity, old session-status,
/// ambient policy/cache, guessed tenant, automatic refresh, or permission for a write.
/// Callers must enforce the actual application authorization and exact screen/record constraints.</summary>
public static class VinaWorkspaceAuthority
{
    public const string Protocol="vina-workspace-authority/1";
    public const string FleetClient="vinacore-fleet-sso";
    private static readonly string[] Origins=["https://minisso-pw2f.onrender.com","https://vinacore-minisso.vercel.app"];
    private static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(4)};
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    private static bool Exact(string? s)=>!string.IsNullOrWhiteSpace(s)&&s==s.Trim();
    public static bool ValidApp(string? app)=>app is {Length:>=2 and <=40}&&app.All(c=>c is >= 'A' and <= 'Z' or >= '0' and <= '9');
    private static bool ValidSpec(VinaWorkspaceRequest r)=>ValidApp(r.AppCode)&&Origins.Contains(r.Issuer,StringComparer.Ordinal)&&
        Origins.Contains(r.AuthorityOrigin,StringComparer.Ordinal)&&r.BearerScheme=="Bearer"&&Exact(r.AccessTokenCookieName)&&
        r.OrgOverrideCookieNames is not null&&r.OrgOverrideCookieNames.All(Exact)&&r.OrgOverrideHeaderNames is not null&&r.OrgOverrideHeaderNames.All(Exact);
    private static string? CurrentToken(HttpContext c,VinaWorkspaceRequest r)
    {
        if(c.Request.Headers.ContainsKey("X-Api-Key")||r.OrgOverrideCookieNames.Any(c.Request.Cookies.ContainsKey)||r.OrgOverrideHeaderNames.Any(c.Request.Headers.ContainsKey)||
            c.Items.ContainsKey("vc_session_revoked")||c.Items.ContainsKey("vc_token_refreshed"))return null;
        var h=c.Request.Headers.Authorization;c.Request.Cookies.TryGetValue(r.AccessTokenCookieName,out var cookie);string? token=null;
        if(h.Count>0){
            if(h.Count!=1||h[0] is not { } header||!header.StartsWith("Bearer ",StringComparison.Ordinal)||header.Length<=7)return null;
            token=header[7..];if(cookie is not null&&cookie!=token)return null;
        }else token=cookie;
        return Exact(token)&&token!.Length<=32768&&!token.Any(char.IsWhiteSpace)?token:null;
    }
    private static byte[] Base64Url(string raw){
        if(raw.Length==0||raw.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c is '-' or '_')))throw new FormatException();
        var s=raw.Replace('-','+').Replace('_','/');return Convert.FromBase64String(s.PadRight(s.Length+((4-s.Length%4)%4),'='));
    }
    private static string? S(JsonElement e,string key)=>e.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String&&Exact(v.GetString())?v.GetString():null;
    private static string[]? Set(JsonElement e,string key)
    {
        if(!e.TryGetProperty(key,out var v))return null;
        string[]? a=v.ValueKind==JsonValueKind.String?[v.GetString()!]:
            v.ValueKind==JsonValueKind.Array&&v.EnumerateArray().All(x=>x.ValueKind==JsonValueKind.String)?v.EnumerateArray().Select(x=>x.GetString()!).ToArray():null;
        return a is not null&&a.Length>0&&a.All(Exact)&&a.Distinct(StringComparer.OrdinalIgnoreCase).Count()==a.Length?a.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray():null;
    }
    private static bool UniqueObject(JsonElement e)=>e.ValueKind==JsonValueKind.Object&&e.EnumerateObject().Select(x=>x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==e.EnumerateObject().Count();
    private static bool SameSet(IEnumerable<string> a,IEnumerable<string> b)=>a.Count()==b.Count()&&new HashSet<string>(a,StringComparer.OrdinalIgnoreCase).SetEquals(b);
    // Authenticate with the registered Bearer handler first. The ticket MUST contain this exact accepted access token.
    // Decode only afterwards to detect duplicate/collapsed/transformed claims.
    public static VinaSignedWorkspaceIdentity? ReadVerifiedTicket(AuthenticateResult ticket,string token,VinaWorkspaceRequest r,DateTimeOffset now)
    {
        if(!ValidSpec(r)||!ticket.Succeeded||ticket.Ticket?.AuthenticationScheme!=r.BearerScheme||
            ticket.Properties?.GetTokenValue("access_token")!=token||ticket.Principal is not { } p||
            p.Identities.Count()!=1||p.Identity?.IsAuthenticated!=true)return null;
        try
        {
            var parts=token.Split('.');if(parts.Length!=3||parts.Any(x=>x.Length==0))return null;
            using var doc=JsonDocument.Parse(Base64Url(parts[1]));var e=doc.RootElement;if(!UniqueObject(e))return null;
            var sub=S(e,"sub");var sid=S(e,"sid");var tenant=S(e,"tenant");var cli=S(e,"client_id");var issuer=S(e,"iss");
            var jti=S(e,"jti");var email=S(e,"email");var scope=S(e,"scope");var aud=Set(e,"aud");var roles=Set(e,"role");var apps=Set(e,"app_access");
            if(!Guid.TryParseExact(sub,"D",out var actor)||actor==Guid.Empty||!Guid.TryParseExact(sid,"D",out var session)||session==Guid.Empty||
                tenant is null||tenant.Equals("CHUA-GAN",StringComparison.OrdinalIgnoreCase)||cli!=FleetClient||issuer!=r.Issuer||
                aud is not {Length:1}||aud[0]!=cli||!Guid.TryParseExact(jti,"N",out var tokenId)||tokenId==Guid.Empty||email is null||scope is null||roles is null||apps is null)return null;
            var scopes=scope.Split(' ',StringSplitOptions.None);
            if(scopes.Any(x=>!Exact(x))||scopes.Distinct(StringComparer.Ordinal).Count()!=scopes.Length||
                !new[]{"api","tenant","roles"}.All(x=>scopes.Contains(x,StringComparer.Ordinal))||
                !e.TryGetProperty("exp",out var expE)||!expE.TryGetInt64(out var exp)||exp<=now.ToUnixTimeSeconds())return null;
            var admin=roles.Any(x=>x.Equals("Admin",StringComparison.OrdinalIgnoreCase)||x.Equals("SuperAdmin",StringComparison.OrdinalIgnoreCase));
            if(!apps.Contains(r.AppCode,StringComparer.OrdinalIgnoreCase)&&!(admin&&apps.Contains("ALL",StringComparer.OrdinalIgnoreCase)))return null;
            bool One(string k,string v)=>p.FindAll(k).Select(c=>c.Value).SequenceEqual([v],StringComparer.Ordinal);
            var aliases=p.FindAll(ClaimTypes.NameIdentifier).ToArray();
            if(aliases.Length>1||(aliases.Length==1&&aliases[0].Value!=sub)||p.HasClaim(c=>c.Type is "roles" or ClaimTypes.Role))return null;
            if(!One("sub",sub!)||!One("sid",sid!)||!One("tenant",tenant)||!One("client_id",cli)||!One("iss",issuer!)||
                !One("jti",jti!)||!One("email",email)||!One("scope",scope)||!p.FindAll("aud").Select(c=>c.Value).SequenceEqual([cli],StringComparer.Ordinal)||
                !SameSet(p.FindAll("role").Select(c=>c.Value),roles)||!SameSet(p.FindAll("app_access").Select(c=>c.Value),apps))return null;
            return new(actor,session,tenant,cli,issuer!,jti!,email,roles,apps);
        }
        catch(JsonException){return null;}catch(FormatException){return null;}catch(InvalidOperationException){return null;}
    }
    public static (VinaWorkspaceProofState State,VinaAuthorityReceipt? Receipt) ParseAuthorityReply(string json,VinaSignedWorkspaceIdentity i,
        string app,string nonce,DateTimeOffset started,DateTimeOffset received)
    {
        try
        {
            if(!ValidApp(app)||nonce.Length!=32||nonce.Any(c=>!(c is >= '0' and <= '9' or >= 'a' and <= 'f')))return (VinaWorkspaceProofState.UNKNOWN,null);
            using var doc=JsonDocument.Parse(json);var e=doc.RootElement;
            string[] keys=["protocol","state","nonce","app","actorId","sessionId","tenant","clientId","issuer","tokenId","tenantId","tenantCode","roles","appAccess","checkedAtUtc"];
            if(!UniqueObject(e)||e.EnumerateObject().Count()!=keys.Length||e.EnumerateObject().Any(k=>!keys.Contains(k.Name,StringComparer.Ordinal))||
                S(e,"protocol")!=Protocol||S(e,"nonce")!=nonce||S(e,"app")!=app||S(e,"tenant")!=i.Tenant||S(e,"clientId")!=i.ClientId||
                S(e,"issuer")!=i.Issuer||S(e,"tokenId")!=i.TokenId||!Guid.TryParseExact(S(e,"actorId"),"D",out var actor)||actor!=i.ActorId||
                !Guid.TryParseExact(S(e,"sessionId"),"D",out var sid)||sid!=i.SessionId||Set(e,"roles") is not { } roles||!SameSet(roles,i.Roles)||
                Set(e,"appAccess") is not { } apps||!SameSet(apps,i.AppAccess)||!e.TryGetProperty("checkedAtUtc",out var atE)||!atE.TryGetDateTimeOffset(out var checkedAt)||
                received<started||received-started>TimeSpan.FromSeconds(5)||checkedAt<started.AddSeconds(-30)||checkedAt>received.AddSeconds(30))
                return (VinaWorkspaceProofState.UNKNOWN,null);
            if(S(e,"state")=="REVOKED"&&e.GetProperty("tenantId").ValueKind==JsonValueKind.Null&&e.GetProperty("tenantCode").ValueKind==JsonValueKind.Null)
                return (VinaWorkspaceProofState.REVOKED,null);
            if(S(e,"state")!="VERIFIED"||!Guid.TryParseExact(S(e,"tenantId"),"D",out var tenantId)||tenantId==Guid.Empty||
                S(e,"tenantCode") is not { } tenantCode||!tenantCode.Equals(i.Tenant,StringComparison.OrdinalIgnoreCase))
                return (VinaWorkspaceProofState.UNKNOWN,null);
            return (VinaWorkspaceProofState.VERIFIED,new(tenantId,tenantCode,checkedAt));
        }
        catch(JsonException){return (VinaWorkspaceProofState.UNKNOWN,null);}
        catch(InvalidOperationException){return (VinaWorkspaceProofState.UNKNOWN,null);}
    }
    private static async Task<string?> ReadBoundedAsync(HttpContent content,CancellationToken ct)
    {
        const int max=16384;if(content.Headers.ContentLength>max||content.Headers.ContentType?.MediaType!="application/json")return null;
        await using var stream=await content.ReadAsStreamAsync(ct);using var buffer=new MemoryStream();byte[] chunk=new byte[2048];
        int n;while((n=await stream.ReadAsync(chunk.AsMemory(),ct))>0){if(buffer.Length+n>max)return null;buffer.Write(chunk,0,n);}
        return Encoding.UTF8.GetString(buffer.ToArray());
    }
    // The transport seam is INTERNAL and callable only by the named direct test assemblies. Production has no selector.
    internal delegate Task<HttpResponseMessage> OfflineAuthorityTransport(HttpRequestMessage request,CancellationToken ct);
    private static async Task<(VinaWorkspaceProofState State,VinaAuthorityReceipt? Receipt)> CheckCentralAsync(VinaSignedWorkspaceIdentity i,string token,VinaWorkspaceRequest r,CancellationToken ct,OfflineAuthorityTransport? offlineFixture=null)
    {
        var nonce=Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        using var req=new HttpRequestMessage(HttpMethod.Get,$"{r.AuthorityOrigin}/api/auth/workspace-authority?app={r.AppCode}&nonce={nonce}");
        req.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",token);
        req.Headers.CacheControl=new System.Net.Http.Headers.CacheControlHeaderValue{NoCache=true,NoStore=true};var started=DateTimeOffset.UtcNow;
        using var cts=CancellationTokenSource.CreateLinkedTokenSource(ct);cts.CancelAfter(TimeSpan.FromSeconds(4));
        using var res=offlineFixture is null?await Client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,cts.Token):await offlineFixture(req,cts.Token);
        if(res.StatusCode!=System.Net.HttpStatusCode.OK)return (VinaWorkspaceProofState.UNKNOWN,null);
        var json=await ReadBoundedAsync(res.Content,cts.Token);return json is null?(VinaWorkspaceProofState.UNKNOWN,null):ParseAuthorityReply(json,i,r.AppCode,nonce,started,DateTimeOffset.UtcNow);
    }
    public static Task<VinaWorkspaceResult> VerifyAsync(HttpContext ctx,VinaWorkspaceRequest r,
        Func<VinaSignedWorkspaceIdentity,VinaAuthorityReceipt,CancellationToken,Task<VinaNativeOrgProof?>> mapExactNativeOrg,CancellationToken ct)
    {
        if(r.EffectiveOrgId==Guid.Empty||mapExactNativeOrg is null)return Task.FromResult(new VinaWorkspaceResult(VinaWorkspaceProofState.UNKNOWN));
        return VerifyCoreAsync(ctx,r,async(id,central,token)=>{var p=await mapExactNativeOrg(id,central,token);return p is null?null:new VinaResolvedNativeOrg(p,r.EffectiveOrgId);},ct);
    }
    // Before legacy tenant middleware, native resolver must run AFTER signed JWT + central proof, never from default Org.
    internal static Task<VinaWorkspaceResult> VerifyExactRouteAsync(HttpContext ctx,VinaWorkspaceRequest r,
        Func<VinaSignedWorkspaceIdentity,VinaAuthorityReceipt,CancellationToken,Task<VinaResolvedNativeOrg?>> resolveExactNativeOrg,CancellationToken ct)
    {
        if(r.EffectiveOrgId!=Guid.Empty)return Task.FromResult(new VinaWorkspaceResult(VinaWorkspaceProofState.UNKNOWN));
        return VerifyCoreAsync(ctx,r,resolveExactNativeOrg,ct);
    }
    // Direct offline PIM fixture must provide the actual native SSO handler response and authenticate a signed access token.
    // This swaps transport only; exact JWT/ticket, reply, native mapping and scope checks remain identical.
    internal static Task<VinaWorkspaceResult> VerifyExactRouteForFixtureAsync(HttpContext ctx,VinaWorkspaceRequest r,
        Func<VinaSignedWorkspaceIdentity,VinaAuthorityReceipt,CancellationToken,Task<VinaResolvedNativeOrg?>> resolveExactNativeOrg,CancellationToken ct,OfflineAuthorityTransport transport)
    {
        if(r.EffectiveOrgId!=Guid.Empty||transport is null)return Task.FromResult(new VinaWorkspaceResult(VinaWorkspaceProofState.UNKNOWN));
        return VerifyCoreAsync(ctx,r,resolveExactNativeOrg,ct,transport);
    }
    private static async Task<VinaWorkspaceResult> VerifyCoreAsync(HttpContext ctx,VinaWorkspaceRequest r,
        Func<VinaSignedWorkspaceIdentity,VinaAuthorityReceipt,CancellationToken,Task<VinaResolvedNativeOrg?>> mapExactNativeOrg,CancellationToken ct,OfflineAuthorityTransport? offlineFixture=null)
    {
        var unknown=new VinaWorkspaceResult(VinaWorkspaceProofState.UNKNOWN);
        if(!ValidSpec(r)||!HttpMethods.IsGet(ctx.Request.Method)||mapExactNativeOrg is null)return unknown;
        var token=CurrentToken(ctx,r);if(token is null)return unknown;
        var born=System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            var auth=await ctx.AuthenticateAsync(r.BearerScheme);var identity=ReadVerifiedTicket(auth,token,r,DateTimeOffset.UtcNow);
            if(identity is null)return unknown;
            var central=await CheckCentralAsync(identity,token,r,ct,offlineFixture);
            if(central.State!=VinaWorkspaceProofState.VERIFIED||central.Receipt is null)return new(central.State);
            var resolved=await mapExactNativeOrg(identity,central.Receipt,ct);
            if(resolved is null||resolved.ResolvedEffectiveOrgId==Guid.Empty||resolved.Proof is not { } native||native.AuthorityTenantId!=central.Receipt.TenantId||native.AuthorityTenantCode!=central.Receipt.TenantCode||
                native.EffectiveOrgId!=resolved.ResolvedEffectiveOrgId||(r.EffectiveOrgId!=Guid.Empty&&native.EffectiveOrgId!=r.EffectiveOrgId)||!Exact(native.MappingVersion)||CurrentToken(ctx,r)!=token||System.Diagnostics.Stopwatch.GetElapsedTime(born)>TimeSpan.FromSeconds(5))return unknown;
            var canonical=JsonSerializer.Serialize(new{version=1,app=r.AppCode,identity.ActorId,identity.SessionId,identity.Tenant,
                identity.ClientId,identity.Issuer,identity.TokenId,identity.Roles,identity.AppAccess,native.AuthorityTenantId,native.AuthorityTenantCode,
                native.EffectiveOrgId,native.MappingVersion},Json);
            var key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
            return new(VinaWorkspaceProofState.VERIFIED,new(identity,central.Receipt,native,r.AppCode,key,born));
        }
        catch(OperationCanceledException){return unknown;}catch(HttpRequestException){return unknown;}catch(InvalidOperationException){return unknown;}catch{return unknown;}
    }
}
