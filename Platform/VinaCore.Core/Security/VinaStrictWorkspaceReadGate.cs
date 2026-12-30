using System.Data.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using VinaCore.Core.Auth;

namespace VinaCore.Core.Security;

// Registration is local server code, never a request-selected path or callback. Every resolver/read
// requires review against actual app source. This is not a sandbox or a migration of existing middleware.
public sealed record VinaStrictReadRoute(
    string ApiPath, string AppCode, string ScreenGroup, string ScreenPath, bool DedicatedPath,
    Func<HttpContext,CancellationToken,Task<VinaWorkspaceRequest?>> ResolveServerRequest,
    Func<HttpContext,VinaSignedWorkspaceIdentity,VinaAuthorityReceipt,CancellationToken,Task<VinaResolvedNativeOrg?>> ResolveNativeOrg,
    Func<HttpContext,VinaVerifiedWorkspace,CancellationToken,Task<bool>> NativeCanRead,
    Func<HttpContext,VinaVerifiedWorkspace,CancellationToken,Task<DbConnection?>> OpenExistingPolicyConnection,
    Func<HttpContext,VinaVerifiedWorkspace,CancellationToken,Task<object?>>? ReadProjectedData = null);

public static class VinaStrictWorkspaceReadGate
{
    public const string OptInHeader="X-Vina-Strict-Workspace";
    public const string ExpectedScopeHeader="X-Vina-Workspace-Scope";
    private static bool ExactPath(string s)=>!string.IsNullOrWhiteSpace(s)&&s==s.Trim()&&s.StartsWith("/api/",StringComparison.Ordinal)&&
        !s.EndsWith('/')&&!s.Contains('?')&&!s.Contains('#')&&!s.Contains('*')&&!s.Contains('\\')&&!s.Contains("..",StringComparison.Ordinal)&&
        !s.Contains("//",StringComparison.Ordinal);
    /// <summary>Register BEFORE legacy auth-refresh/precheck/PAT/ERP side effects, only for this exact opt-in GET.
    /// A recognized request is terminal. Unknown/denied may never call next or fall back to legacy GetPolicy.
    /// Existing paths with no opt-in marker remain unchanged unless explicitly dedicated.
    /// The factory returns server configuration only (EffectiveOrgId empty). Native Org is actually resolved
    /// AFTER verified JWT and central authority, with exact mapping compared to actual resolved Org. Native authorization/projection mandatory.</summary>
    public static IApplicationBuilder UseVinaStrictWorkspaceRead(this IApplicationBuilder app,VinaStrictReadRoute route)
    {
        if(!ExactPath(route.ApiPath)||!VinaWorkspaceAuthority.ValidApp(route.AppCode)||string.IsNullOrWhiteSpace(route.ScreenGroup)||string.IsNullOrWhiteSpace(route.ScreenPath))
            throw new ArgumentException("Exact opted-in API and registered screen required.");
        return app.Use((ctx,next)=>InvokeAsync(ctx,next,route));
    }
    internal delegate Task<VinaWorkspaceResult> VerifyForFixture(HttpContext ctx,VinaWorkspaceRequest request,
        Func<VinaSignedWorkspaceIdentity,VinaAuthorityReceipt,CancellationToken,Task<VinaResolvedNativeOrg?>> resolve,CancellationToken ct);
    internal static async Task InvokeAsync(HttpContext ctx,RequestDelegate next,VinaStrictReadRoute route,VerifyForFixture? fixtureVerifier=null)
    {
        var path=ctx.Request.Path.Value?.TrimEnd('/');
        if(!string.Equals(path,route.ApiPath,StringComparison.OrdinalIgnoreCase) ||
            (!route.DedicatedPath&&!ctx.Request.Headers.ContainsKey(OptInHeader))) { await next(ctx);return; }
        // Do not call next on ANY recognized route, including malformed marker or exceptions.
        ctx.Response.Headers.CacheControl="no-store, no-cache, must-revalidate";
        async Task Hold(int status,string state="UNKNOWN"){
            if(ctx.Response.HasStarted)return;ctx.Response.StatusCode=status;
            await ctx.Response.WriteAsJsonAsync(new{state,operation="READ"},ctx.RequestAborted);
        }
        if(!HttpMethods.IsGet(ctx.Request.Method)){await Hold(405);return;}
        if(!ctx.Request.Headers.TryGetValue(OptInHeader,out var mark)||mark.Count!=1||mark[0]!="1"){
            await Hold(400);return;
        }
        if(ctx.Request.Headers.ContainsKey("X-Api-Key")||ctx.Items.ContainsKey("vc_session_revoked")){
            await Hold(403);return;
        }
        try
        {
            var spec=await route.ResolveServerRequest(ctx,ctx.RequestAborted);
            if(spec is null||spec.AppCode!=route.AppCode||spec.EffectiveOrgId!=Guid.Empty){await Hold(403);return;}
            var verify=fixtureVerifier??VinaWorkspaceAuthority.VerifyExactRouteAsync;
            var authority=await verify(ctx,spec,
                (id,central,ct)=>route.ResolveNativeOrg(ctx,id,central,ct),ctx.RequestAborted);
            if(authority.State!=VinaWorkspaceProofState.VERIFIED||authority.Workspace is not { } workspace){
                await Hold(403,authority.State==VinaWorkspaceProofState.REVOKED?"REVOKED":"UNKNOWN");return;
            }
            if(!workspace.IsFresh||!await route.NativeCanRead(ctx,workspace,ctx.RequestAborted)){await Hold(403,"DENIED");return;}
            await using var conn=await route.OpenExistingPolicyConnection(ctx,workspace,ctx.RequestAborted);
            if(conn is null){await Hold(503);return;}
            var screen=await VinaStrictScreenPolicy.ProveAsync(conn,workspace,route.ScreenGroup,route.ScreenPath,ctx.RequestAborted);
            if(screen.State!=VinaStrictScreenState.VERIFIED||screen.ScopeKey is null||!workspace.IsFresh){
                await Hold(screen.State==VinaStrictScreenState.DENIED?403:503,screen.State==VinaStrictScreenState.DENIED?"DENIED":"UNKNOWN");return;
            }
            object? data=null;
            if(route.ReadProjectedData is not null)
            {
                if(!ctx.Request.Headers.TryGetValue(ExpectedScopeHeader,out var expected)||expected.Count!=1||expected[0]!=screen.ScopeKey){
                    await Hold(409);return;
                }
                // Exactly materialized, app-owned read projection. Never pass through legacy handler or cache.
                data=await route.ReadProjectedData(ctx,workspace,ctx.RequestAborted);
                if(!workspace.IsFresh){await Hold(409);return;}
            }
            await ctx.Response.WriteAsJsonAsync(new{state="VERIFIED",operation="READ",scopeKey=screen.ScopeKey,
                policyVersion=screen.PolicyVersion,groupId=screen.GroupId,screenPath=screen.ScreenPath,orgId=workspace.Native.EffectiveOrgId,data},ctx.RequestAborted);
        }
        catch(OperationCanceledException)when(ctx.RequestAborted.IsCancellationRequested){}
        catch{await Hold(503);}
    }
}
