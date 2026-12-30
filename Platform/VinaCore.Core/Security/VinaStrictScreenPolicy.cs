using System.Data;
using System.Data.Common;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VinaCore.Core.Auth;

namespace VinaCore.Core.Security;

public enum VinaStrictScreenState { UNKNOWN, DENIED, VERIFIED }
public sealed record VinaStrictScreenReceipt(VinaStrictScreenState State,string? ScopeKey=null,int? PolicyVersion=null,
    string? GroupId=null,string? ScreenPath=null,string Operation="READ");

// New narrow proof for ONE canonical registered screen. No registration, DDL, repair,
// policy writes, cache/default/fallback role or email-only grant. Does not replace legacy checks.
public static class VinaStrictScreenPolicy
{
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web){PropertyNameCaseInsensitive=true};
    private static bool Exact(string? s)=>!string.IsNullOrWhiteSpace(s)&&s==s.Trim();
    private static bool PathExact(string? s)=>Exact(s)&&s!.StartsWith('/')&&!s.Contains('?')&&!s.Contains('#')&&!s.Contains('\\')&&!s.Contains('*')&&!s.Contains("..",StringComparison.Ordinal)&&
        (s=="/"||!s.EndsWith('/'))&&!s.Contains("//",StringComparison.Ordinal);
    private static bool Known(JsonElement e,params string[] keys)
    {
        if(e.ValueKind!=JsonValueKind.Object)return false;
        var actual=e.EnumerateObject().Select(p=>p.Name).ToArray();
        return actual.Length==keys.Length&&actual.Distinct(StringComparer.OrdinalIgnoreCase).Count()==actual.Length&&keys.All(k=>actual.Contains(k,StringComparer.Ordinal));
    }
    private static bool StringArray(JsonElement e,bool mayEmpty=true)
    {
        if(e.ValueKind!=JsonValueKind.Array)return false;
        var a=e.EnumerateArray().ToArray();
        return (mayEmpty||a.Length>0)&&a.All(x=>x.ValueKind==JsonValueKind.String&&Exact(x.GetString()))&&
            a.Select(x=>x.GetString()).Distinct(StringComparer.OrdinalIgnoreCase).Count()==a.Length;
    }
    private static bool Grant(JsonElement e)
    {
        if(!Known(e,"displayName","allowAll","allowedGroups","deniedGroups","allowedPaths","deniedPaths","deniedCategories","actions"))return false;
        return e.GetProperty("displayName").ValueKind==JsonValueKind.String&&
            e.GetProperty("allowAll").ValueKind is JsonValueKind.True or JsonValueKind.False&&
            new[]{"allowedGroups","deniedGroups","allowedPaths","deniedPaths","deniedCategories","actions"}.All(k=>StringArray(e.GetProperty(k)));
    }
    private static bool GrantMap(JsonElement e)
    {
        if(e.ValueKind!=JsonValueKind.Object)return false;
        var a=e.EnumerateObject().ToArray();
        return a.Select(x=>x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==a.Length&&a.All(x=>Exact(x.Name)&&Grant(x.Value));
    }
    private static bool Registered(JsonElement e)
    {
        if(e.ValueKind!=JsonValueKind.Array)return false;
        var a=e.EnumerateArray().ToArray();
        if(a.Any(x=>!Known(x,"id","label","items")||
            x.GetProperty("id").ValueKind!=JsonValueKind.String||!Exact(x.GetProperty("id").GetString())||
            x.GetProperty("label").ValueKind!=JsonValueKind.String||!Exact(x.GetProperty("label").GetString())||
            x.GetProperty("items").ValueKind!=JsonValueKind.Array))return false;
        if(a.Select(x=>x.GetProperty("id").GetString()).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=a.Length)return false;
        var allPaths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var g in a)
        {
            var items=g.GetProperty("items").EnumerateArray().ToArray();
            if(items.Any(x=>!Known(x,"id","label","path")||x.GetProperty("id").ValueKind!=JsonValueKind.String||
                !Exact(x.GetProperty("id").GetString())||x.GetProperty("label").ValueKind!=JsonValueKind.String||
                !Exact(x.GetProperty("label").GetString())||x.GetProperty("path").ValueKind!=JsonValueKind.String||
                !PathExact(x.GetProperty("path").GetString())||!allPaths.Add(x.GetProperty("path").GetString()!))||
                items.Select(x=>x.GetProperty("id").GetString()).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=items.Length)return false;
        }
        return true;
    }
    public static ScreenRbacPolicy? ParsePersistedPolicy(string raw,int storedVersion)
    {
        if(storedVersion<1||string.IsNullOrWhiteSpace(raw)||raw.Length>1_000_000)return null;
        try
        {
            using var doc=JsonDocument.Parse(raw);var e=doc.RootElement;
            if(!Known(e,"version","strictMode","updatedBy","updatedAtUtc","roleGrants","userOverrides","registeredGroups")||
                !e.GetProperty("version").TryGetInt32(out var version)||version!=storedVersion||
                e.GetProperty("strictMode").ValueKind!=JsonValueKind.True||e.GetProperty("updatedBy").ValueKind!=JsonValueKind.String||
                !Exact(e.GetProperty("updatedBy").GetString())||string.Equals(e.GetProperty("updatedBy").GetString(),"system-default",StringComparison.OrdinalIgnoreCase)||
                !e.GetProperty("updatedAtUtc").TryGetDateTimeOffset(out _)||!GrantMap(e.GetProperty("roleGrants"))||
                !GrantMap(e.GetProperty("userOverrides"))||!Registered(e.GetProperty("registeredGroups")))return null;
            var p=JsonSerializer.Deserialize<ScreenRbacPolicy>(raw,Json);
            if(p is null)return null;
            p.RoleGrants=new(p.RoleGrants,StringComparer.OrdinalIgnoreCase);
            p.UserOverrides=new(p.UserOverrides,StringComparer.OrdinalIgnoreCase);
            return p;
        }
        catch(JsonException){return null;}catch(InvalidOperationException){return null;}catch(ArgumentException){return null;}
    }
    // A canonical-screen proof can be used for a descendant detail route. Until actual record path
    // is part of the requested proof, conservatively hold the entire subtree if an explicit denial
    // overlaps it. Ambiguous deny rules hold as well; never weaken the native evaluator.
    private static bool BlocksScreenSubtree(string rule,string canonicalPath)
    {
        if(!Exact(rule))return true;
        var q=rule.IndexOf('?');var r=(q>=0?rule[..q]:rule).TrimEnd('/');
        if(r.Length==0||r=="*")return true;
        if(!r.StartsWith('/')||r.Contains('#')||r.Contains('\\')||r.Contains('%')||r.Contains("..",StringComparison.Ordinal)||r.Contains("//",StringComparison.Ordinal))return true;
        var root=canonicalPath.TrimEnd('/');
        if(root.Length==0)return true;
        var star=r.IndexOf('*');
        if(star>=0)
        {
            if(star!=r.Length-1)return true;
            var prefix=r[..^1];
            return canonicalPath.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||prefix.StartsWith(root+"/",StringComparison.OrdinalIgnoreCase);
        }
        return canonicalPath.Equals(r,StringComparison.OrdinalIgnoreCase)||canonicalPath.StartsWith(r+"/",StringComparison.OrdinalIgnoreCase)||r.StartsWith(root+"/",StringComparison.OrdinalIgnoreCase);
    }
    // Policy shape must have been read exactly via ParsePersistedPolicy. This pure evaluation
    // deliberately requires explicit role grant + READ, not default User/implicit view/AllowAll/legacy admin roster.
    public static VinaStrictScreenState Evaluate(ScreenRbacPolicy policy,VinaSignedWorkspaceIdentity id,string groupId,string path)
    {
        if(!Exact(groupId)||!PathExact(path)||!policy.StrictMode||id.Roles.Count==0)return VinaStrictScreenState.UNKNOWN;
        var groups=policy.RegisteredGroups.Where(g=>g.Id.Equals(groupId,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(groups.Length!=1)return VinaStrictScreenState.UNKNOWN;
        var selected=groups[0].Items.Where(i=>i.Path.Equals(path,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(selected.Length!=1)return VinaStrictScreenState.UNKNOWN;
        var grants=new List<RoleScreenGrant>();
        foreach(var role in id.Roles){if(!policy.RoleGrants.TryGetValue(role,out var g))return VinaStrictScreenState.UNKNOWN;grants.Add(g);}
        // User override is legacy email-keyed. Never use it as positive authority for the immutable actor;
        // still honor explicit denials, and apply the native evaluator below.
        var denySources=grants.ToList();if(policy.UserOverrides.TryGetValue(id.Email,out var u))denySources.Add(u);
        if(denySources.Any(g=>g.DeniedGroups.Contains(groupId,StringComparer.OrdinalIgnoreCase)||g.DeniedGroups.Contains("*",StringComparer.OrdinalIgnoreCase)||
            g.DeniedPaths.Any(dp=>BlocksScreenSubtree(dp,path))))return VinaStrictScreenState.DENIED;
        var explicitView=grants.Any(g=>g.Actions.Contains("view",StringComparer.OrdinalIgnoreCase)&&
            (g.AllowedGroups.Contains(groupId,StringComparer.OrdinalIgnoreCase)||g.AllowedPaths.Contains(path,StringComparer.OrdinalIgnoreCase)));
        if(!explicitView)return VinaStrictScreenState.UNKNOWN;
        var claims=new List<Claim>{new("sub",id.ActorId.ToString("D")),new("email",id.Email)};
        claims.AddRange(id.Roles.Select(r=>new Claim("role",r)));claims.AddRange(id.AppAccess.Select(a=>new Claim("app_access",a)));
        var principal=new ClaimsPrincipal(new ClaimsIdentity(claims,"StrictWorkspaceAuthority","sub","role"));
        // Native legacy role parser can split a signed multiword role (e.g. Product Manager).
        // No fallback or substituted role may count as verified strict authority.
        var nativeRoles=VinaScreenRbacEndpoints.ExtractRoles(principal);
        if(nativeRoles.Count!=id.Roles.Count||!new HashSet<string>(nativeRoles,StringComparer.OrdinalIgnoreCase).SetEquals(id.Roles))return VinaStrictScreenState.UNKNOWN;
        var explicitAdmin=id.Roles.Any(r=>r.Equals("Admin",StringComparison.OrdinalIgnoreCase)||r.Equals("SuperAdmin",StringComparison.OrdinalIgnoreCase)||r.Equals("SystemAdmin",StringComparison.OrdinalIgnoreCase));
        if(VinaScreenRbacEndpoints.IsAdminPrincipal(principal)&&!explicitAdmin)return VinaStrictScreenState.UNKNOWN;
        var effective=VinaScreenRbacEndpoints.EvaluateEffectivePermissions(principal,policy);
        return effective.Actions.Contains("view",StringComparer.OrdinalIgnoreCase)&&
            VinaScreenRbacEndpoints.IsScreenAllowed(effective,groups[0].Id,groups[0].Label,selected[0].Path,selected[0].Label)
            ?VinaStrictScreenState.VERIFIED:VinaStrictScreenState.DENIED;
    }
    // Exact caller-owned open app policy connection only. No opening/bootstrap of a missing DB.
    // Missing table/row, duplicate row, malformed, stale authority, query failure => UNKNOWN.
    public static async Task<VinaStrictScreenReceipt> ProveAsync(DbConnection connection,VinaVerifiedWorkspace workspace,string groupId,string screenPath,CancellationToken ct)
    {
        var unknown=new VinaStrictScreenReceipt(VinaStrictScreenState.UNKNOWN);
        if(connection.State!=ConnectionState.Open||!workspace.IsFresh||!Exact(groupId)||!PathExact(screenPath))return unknown;
        try
        {
            await using var cmd=connection.CreateCommand();
            cmd.CommandText="SELECT policy_json, policy_version FROM public.vina_screen_rbac_policies WHERE app_code = @app";
            cmd.CommandTimeout=3;
            var p=cmd.CreateParameter();p.ParameterName="@app";p.DbType=DbType.String;p.Value=workspace.AppCode;cmd.Parameters.Add(p);
            await using var reader=await cmd.ExecuteReaderAsync(ct);
            if(!await reader.ReadAsync(ct)||reader.IsDBNull(0)||reader.IsDBNull(1))return unknown;
            var raw=reader.GetString(0);var version=reader.GetInt32(1);
            if(await reader.ReadAsync(ct)||!workspace.IsFresh)return unknown;
            var policy=ParsePersistedPolicy(raw,version);if(policy is null)return unknown;
            var state=Evaluate(policy,workspace.Identity,groupId,screenPath);
            if(state!=VinaStrictScreenState.VERIFIED)return new VinaStrictScreenReceipt(state);
            if(!workspace.IsFresh)return unknown;
            var sourceHash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
            var key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new{
                version=1,workspace.ScopeKey,workspace.AppCode,policyVersion=version,sourceHash,groupId,screenPath,operation="READ"
            },Json)))).ToLowerInvariant();
            return new(VinaStrictScreenState.VERIFIED,key,version,groupId,screenPath);
        }
        catch(OperationCanceledException){return unknown;}catch(DbException){return unknown;}
        catch(InvalidOperationException){return unknown;}catch(InvalidCastException){return unknown;}catch{return unknown;}
    }
}
