using System.Data;
using System.Data.Common;
using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using Npgsql;
using VinaCore.Core.Auth;
using VinaCore.Core.Security;

namespace MiniOrigin.Services;

// Existing canonical trace /epcis menu. Only recorded event metadata with an actual
// same-Org Lot FK. No KPI/pipeline completion, hash/signature, KDE, GLN or GHI.
public static class OriginStrictEpcisWorkspace
{
    public const string ProofPath="/api/v1/strict-origin/epcis/proof",ReadPath="/api/v1/strict-origin/epcis/list";
    public const string GroupId="trace",ScreenPath="/epcis";
    private const int PageSize=25;
    private static readonly string[] Steps=["Commissioning","Packing","Shipping","Customs","Receiving","Inspecting"];
    public sealed record Filter(int Page,string LotCode,string Step);
    private static bool Key(string? x)=>!string.IsNullOrWhiteSpace(x)&&x==x.Trim()&&x.Length<=100&&!x.Any(c=>char.IsControl(c)||c is '/' or '\\' or '%');
    public static Filter? RequestedList(HttpRequest req)
    {
        var q=req.Query;
        if(q.Count!=3||!q.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(["page","lotCode","step"]))return null;
        string? One(string name)=>q.TryGetValue(name,out var v)&&v.Count==1?v[0]:null;
        var raw=One("page");var code=One("lotCode");var step=One("step");
        if(!int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out var page)||page is <1 or >10000||raw!=page.ToString(CultureInfo.InvariantCulture)||
            code is null||code!=""&&!Key(code)||step is null||step!=""&&!Steps.Contains(step,StringComparer.Ordinal))return null;
        return new(page,code,step);
    }
    private static VinaWorkspaceRequest? Request(HttpContext c,string issuer,bool read)
    {
        if(!string.Equals(c.Request.Path.Value,read?ReadPath:ProofPath,StringComparison.Ordinal)||(read?RequestedList(c.Request) is null:c.Request.QueryString.HasValue))return null;
        return new(OriginStrictRecordWorkspace.AppCode,issuer,issuer,"Bearer","vc_access_token",[TenantContext.CookieName],["X-Api-Key"],Guid.Empty);
    }
    public static async Task<object> ReadListAsync(AppDbContext db,Guid org,Filter f,CancellationToken ct)
    {
        if(org==Guid.Empty||db.CurrentOrgId!=org)throw new InvalidOperationException("Strict native scope unavailable.");
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            var conn=db.Database.GetDbConnection();
            await using var native=conn is SqliteConnection sqlite?sqlite.BeginTransaction(IsolationLevel.Serializable,deferred:true):await conn.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
            await using var snapshot=await db.Database.UseTransactionAsync(native,ct)??throw new InvalidOperationException("EPCIS snapshot unavailable.");
            // For disclosure, both event and immutable Lot FK must resolve in the current Org.
            // A foreign or orphan event is omitted; totals are only the matched read subset.
            var query=from e in db.Events.AsNoTracking()
                      where e.OrgId==org&&(f.Step==""||e.BizStep==f.Step)
                      join l in db.Lots.AsNoTracking().Where(l=>l.OrgId==org&&(f.LotCode==""||l.Code==f.LotCode))
                        on e.LotId equals l.Id
                      select new{e.Id,e.OrgId,e.LotId,LotCode=l.Code,e.BizStep,e.Sequence,e.EventTime,e.CreatedAt};
            var total=await query.CountAsync(ct);
            var rows=await query.OrderByDescending(x=>x.EventTime).ThenByDescending(x=>x.Id).Skip((f.Page-1)*PageSize).Take(PageSize).ToListAsync(ct);
            if(rows.Count!=Math.Max(0,Math.Min(PageSize,total-(f.Page-1)*PageSize))||
                rows.Any(x=>x.Id<=0||x.OrgId!=org||x.LotId<=0||!Key(x.LotCode)||f.LotCode!=""&&x.LotCode!=f.LotCode||f.Step!=""&&x.BizStep!=f.Step)||
                rows.Select(x=>x.Id).Distinct().Count()!=rows.Count)throw new InvalidOperationException("EPCIS source ambiguous.");
            // Sequence is a stored number only. Duplicate or absent sequence isn't chain proof.
            var items=rows.Select(x=>new{x.Id,x.OrgId,x.LotId,x.LotCode,step=Steps.Contains(x.BizStep,StringComparer.Ordinal)?x.BizStep:null,
                sequence=x.Sequence>0?(int?)x.Sequence:null,x.EventTime,x.CreatedAt}).ToArray();
            await snapshot.RollbackAsync(ct);
            return new{orgId=org,page=f.Page,pageSize=PageSize,total,filters=new{lotCode=f.LotCode,step=f.Step},items};
        }
        finally{await db.Database.CloseConnectionAsync();}
    }
    public static VinaStrictReadRoute[] Routes(string issuer,string connectionString,IConfiguration configuration)
    {
        async Task<VinaResolvedNativeOrg?> Native(HttpContext c,VinaSignedWorkspaceIdentity id,VinaAuthorityReceipt a,CancellationToken ct)
        {await using var scope=c.RequestServices.CreateAsyncScope();return await OriginStrictRecordWorkspace.ResolveNativeAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(),configuration,id,a,ct);}
        async Task<bool> Allowed(HttpContext c,VinaVerifiedWorkspace w,CancellationToken ct)
        {
            if(!OriginStrictRecordWorkspace.CanRead(w.Roles))return false;
            var ticket=await c.AuthenticateAsync("Bearer");return ticket.Succeeded&&ticket.Principal is not null&&!AccessRules.IsExternal(ticket.Principal);
        }
        async Task<DbConnection?> Policy(HttpContext c,VinaVerifiedWorkspace w,CancellationToken ct)
        {if(!DbUtil.IsPostgres(connectionString))return null;var conn=new NpgsqlConnection(DbUtil.ToNpgsql(connectionString));try{await conn.OpenAsync(ct);return conn;}catch{await conn.DisposeAsync();return null;}}
        async Task<object?> Projection(HttpContext c,VinaVerifiedWorkspace w,CancellationToken ct)
        {
            var f=RequestedList(c.Request);if(f is null||!w.IsFresh)throw new InvalidOperationException("Strict EPCIS source unavailable.");
            await using var scope=c.RequestServices.CreateAsyncScope();var tenant=scope.ServiceProvider.GetRequiredService<ITenantContext>();tenant.OrgId=w.Native.EffectiveOrgId;
            return await ReadListAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(),tenant.OrgId,f,ct);
        }
        return [
            new(ProofPath,OriginStrictRecordWorkspace.AppCode,GroupId,ScreenPath,true,(c,ct)=>Task.FromResult(Request(c,issuer,false)),Native,Allowed,Policy),
            new(ReadPath,OriginStrictRecordWorkspace.AppCode,GroupId,ScreenPath,true,(c,ct)=>Task.FromResult(Request(c,issuer,true)),Native,Allowed,Policy,Projection)
        ];
    }
}
