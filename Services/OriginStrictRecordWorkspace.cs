using System.Data;
using System.Data.Common;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using MiniOrigin.Data;
using MiniOrigin.Models;
using Npgsql;
using VinaCore.Core.Auth;
using VinaCore.Core.Security;

namespace MiniOrigin.Services;

// Existing Lot, C/O and customs list families under exact unique ops menu; CO detail alias held.
// No inferred warehouse entitlement, stock or conversion calculation, quantities,
// serials, actor/log/free text, approval/GHI, old export, or legal/quality inference.
public static class OriginStrictRecordWorkspace
{
    public const string AppCode="MINIORIGIN",GroupId="ops",MappingKey="StrictOriginWorkspace:TenantMappings";
    private const int PageSize=25;
    public sealed record Filter(int Page,string Code,string Status);
    private sealed record Mapping(Guid CentralId,string CentralCode,Guid NativeId,string Version);
    private static bool Exact(string? x)=>!string.IsNullOrWhiteSpace(x)&&x==x.Trim()&&x.Length<=150&&!x.Any(char.IsControl);
    private static Guid? DGuid(string? s)=>Guid.TryParseExact(s,"D",out var id)&&id!=Guid.Empty&&s==id.ToString("D")?id:null;
    private static Mapping? ReadMapping(IConfiguration configuration,VinaSignedWorkspaceIdentity identity,VinaAuthorityReceipt authority)
    {
        if(!Exact(identity.Tenant)||identity.Tenant!=authority.TenantCode||identity.Tenant.Equals("VinaCore",StringComparison.OrdinalIgnoreCase))return null;
        var mappings=new List<Mapping>();
        foreach(var child in configuration.GetSection(MappingKey).GetChildren())
        {
            if(!child.GetChildren().Select(x=>x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(["CentralTenantId","CentralTenantCode","NativeOrgId","MappingVersion"])||
                DGuid(child["CentralTenantId"]) is not Guid central||DGuid(child["NativeOrgId"]) is not Guid native||native==TenantContext.DefaultOrgId||
                child["CentralTenantCode"] is not string code||!Exact(code)||child["MappingVersion"] is not string version||!Exact(version))return null;
            mappings.Add(new(central,code,native,version));
        }
        if(mappings.Select(x=>x.CentralId).Distinct().Count()!=mappings.Count||mappings.Select(x=>x.CentralCode).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=mappings.Count||
            mappings.Select(x=>x.NativeId).Distinct().Count()!=mappings.Count)return null;
        return mappings.SingleOrDefault(m=>m.CentralId==authority.TenantId&&m.CentralCode==authority.TenantCode);
    }
    public static async Task<VinaResolvedNativeOrg?> ResolveNativeAsync(AppDbContext lookup,IConfiguration configuration,VinaSignedWorkspaceIdentity id,VinaAuthorityReceipt authority,CancellationToken ct)
    {
        // Origin actual native Org must be active, exact mapping and native resolver must agree.
        var m=ReadMapping(configuration,id,authority);if(m is null)return null;
        var native=await SessionTenant.ResolveStrictNativeOrgAsync(lookup,id.Tenant,ct);
        if(native!=m.NativeId||!await lookup.Orgs.AsNoTracking().AnyAsync(x=>x.Id==native&&x.IsActive,ct))return null;
        return new(new(authority.TenantId,authority.TenantCode,native,m.Version),native);
    }
    public static bool CanRead(IReadOnlyList<string> roles)=>roles.Count>0&&roles.All(r=>new[]{"Admin","SuperAdmin"}.Contains(r,StringComparer.OrdinalIgnoreCase));
    private static bool Key(string? s)=>Exact(s)&&s!.Length<=100&&!s.Any(c=>c is '/' or '\\' or '%');
    private static bool Optional(string? s)=>s==""||Key(s);


    private static string[] States(string kind)=>kind=="lot"?Enum.GetNames<LotStatus>():kind=="co"?Enum.GetNames<CoCertStatus>():kind=="customs"?["Cleared","PendingCO","Overdue"]:[];
    public static Filter? RequestedList(HttpRequest req,string kind)
    {
        var q=req.Query;
        if(q.Count!=3||!q.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(["page","code","status"])||
            !q.TryGetValue("page",out var pages)||pages.Count!=1||pages[0] is not string raw||!int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out var page)||
            page is <1 or >10000||raw!=page.ToString(CultureInfo.InvariantCulture)||!q.TryGetValue("code",out var codes)||codes.Count!=1||
            !Optional(codes[0])||!q.TryGetValue("status",out var flags)||flags.Count!=1||flags[0] is not string status||
            (status!=""&&!States(kind).Contains(status,StringComparer.Ordinal)))return null;
        return new(page,codes[0]!,status);
    }
    private static VinaWorkspaceRequest? Request(HttpContext c,string issuer,string kind,bool read)
    {
        var path=$"/api/v1/strict-origin/{kind}/"+(read?"list":"proof");
        if(!string.Equals(c.Request.Path.Value,path,StringComparison.Ordinal)||(read?RequestedList(c.Request,kind) is null:c.Request.QueryString.HasValue))return null;
        return new(AppCode,issuer,issuer,"Bearer","vc_access_token",[TenantContext.CookieName],["X-Api-Key"],Guid.Empty);
    }
    private static string? Display(string? value)=>Exact(value)&&value!.Length<=150?value:null;
    private static string? Stored<T>(T status) where T:struct,Enum=>Enum.IsDefined(status)?status.ToString():null;
    private sealed record LotLinkSource(int Id,string Code);
    private sealed record CoLinkSource(int Id,string Code);
    private static string? Recorded(string? value,params string[] known)=>known.Contains(value,StringComparer.Ordinal)?value:null;
    private static bool PageCount(int count,int total,Filter f)=>count==Math.Max(0,Math.Min(PageSize,total-(f.Page-1)*PageSize));
    public static async Task<object> ReadListAsync(AppDbContext db,Guid org,string kind,Filter f,CancellationToken ct)
    {
        if(org==Guid.Empty||db.CurrentOrgId!=org)throw new InvalidOperationException("Strict native scope unavailable.");
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            var conn=db.Database.GetDbConnection();
            await using var native=conn is SqliteConnection sqlite?sqlite.BeginTransaction(IsolationLevel.Serializable,deferred:true):await conn.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
            await using var snapshot=await db.Database.UseTransactionAsync(native,ct)??throw new InvalidOperationException("Origin record snapshot unavailable.");
            if(kind=="lot")
            {
                var status=f.Status==""?(LotStatus?)null:Enum.Parse<LotStatus>(f.Status);
                var query=db.Lots.AsNoTracking().Where(x=>x.OrgId==org&&(f.Code==""||x.Code==f.Code)&&(!status.HasValue||x.Status==status.Value));
                var total=await query.CountAsync(ct);
                var rows=await query.OrderBy(x=>x.Code).ThenBy(x=>x.Id).Skip((f.Page-1)*PageSize).Take(PageSize)
                    .Select(x=>new{x.Id,x.OrgId,x.Code,x.BatchNumber,x.ProductName,x.HsCode,x.Status,x.ParentRecallFlag,x.CreatedAt}).ToListAsync(ct);
                if(!PageCount(rows.Count,total,f)||rows.Any(x=>x.Id<=0||x.OrgId!=org||!Key(x.Code)||f.Code!=""&&x.Code!=f.Code||status.HasValue&&x.Status!=status.Value)||
                    rows.Select(x=>x.Id).Distinct().Count()!=rows.Count||rows.Select(x=>x.Code).Distinct(StringComparer.Ordinal).Count()!=rows.Count)throw new InvalidOperationException("Lot source ambiguous.");
                var items=rows.Select(x=>new{x.Id,x.OrgId,x.Code,batchNumber=Display(x.BatchNumber),productName=Display(x.ProductName),hsCode=Display(x.HsCode),
                    status=Stored(x.Status),x.ParentRecallFlag,x.CreatedAt}).ToArray();
                await snapshot.RollbackAsync(ct);
                return new{orgId=org,kind,page=f.Page,pageSize=PageSize,total,filters=new{code=f.Code,status=f.Status},items};
            }
            if(kind=="co")
            {
                var status=f.Status==""?(CoCertStatus?)null:Enum.Parse<CoCertStatus>(f.Status);
                var query=db.CoCertificates.AsNoTracking().Where(x=>x.OrgId==org&&(f.Code==""||x.CoNumber==f.Code)&&(!status.HasValue||x.Status==status.Value));
                var total=await query.CountAsync(ct);
                var rows=await query.OrderBy(x=>x.CoNumber).ThenBy(x=>x.Id).Skip((f.Page-1)*PageSize).Take(PageSize)
                    .Select(x=>new{x.Id,x.OrgId,x.CoNumber,x.FormType,x.FtaCode,x.DestinationCountry,x.LotId,x.LotCode,x.ProductName,x.HsCode,
                        x.Status,x.VerifiedAt,x.ApprovedAt,x.IssuedAt,x.CreatedAt}).ToListAsync(ct);
                if(!PageCount(rows.Count,total,f)||rows.Any(x=>x.Id<=0||x.OrgId!=org||!Key(x.CoNumber)||f.Code!=""&&x.CoNumber!=f.Code||status.HasValue&&x.Status!=status.Value)||
                    rows.Select(x=>x.Id).Distinct().Count()!=rows.Count||rows.Select(x=>x.CoNumber).Distinct(StringComparer.Ordinal).Count()!=rows.Count)throw new InvalidOperationException("CO source ambiguous.");
                // Only expose a lot reference when immutable native ID and exact natural code both match same Org.
                // Never expose an orphan/foreign stored LotId or LotCode.
                var ids=rows.Where(x=>x.LotId is >0&&Key(x.LotCode)).Select(x=>x.LotId!.Value).Distinct().ToArray();
                var links=ids.Length==0?new List<LotLinkSource>():await db.Lots.AsNoTracking().Where(x=>x.OrgId==org&&ids.Contains(x.Id)).Select(x=>new LotLinkSource(x.Id,x.Code)).ToListAsync(ct);
                var items=rows.Select(x=>new{x.Id,x.OrgId,code=x.CoNumber,formType=Display(x.FormType),ftaCode=Display(x.FtaCode),
                    destinationCountry=Display(x.DestinationCountry),productName=Display(x.ProductName),hsCode=Display(x.HsCode),
                    status=Stored(x.Status),x.VerifiedAt,x.ApprovedAt,x.IssuedAt,x.CreatedAt,
                    lotLink=links.SingleOrDefault(l=>l.Id==x.LotId&&l.Code==x.LotCode&&Key(l.Code))}).ToArray();
                await snapshot.RollbackAsync(ct);
                return new{orgId=org,kind,page=f.Page,pageSize=PageSize,total,filters=new{code=f.Code,status=f.Status},items};
            }
            if(kind=="customs")
            {
                var query=db.CustomsDeclarations.AsNoTracking().Where(x=>x.OrgId==org&&(f.Code==""||x.DeclNo==f.Code)&&
                    (f.Status==""||x.CoDebtStatus==f.Status));
                var total=await query.CountAsync(ct);
                var rows=await query.OrderBy(x=>x.DeclNo).ThenBy(x=>x.Id).Skip((f.Page-1)*PageSize).Take(PageSize)
                    .Select(x=>new{x.Id,x.OrgId,x.DeclNo,x.ChannelColor,x.CoDebtStatus,x.CoCertificateId,x.CoNumber,x.RegisteredAt,x.CoDueDate,x.ClearedAt}).ToListAsync(ct);
                if(!PageCount(rows.Count,total,f)||rows.Any(x=>x.Id<=0||x.OrgId!=org||!Key(x.DeclNo)||f.Code!=""&&x.DeclNo!=f.Code||
                    f.Status!=""&&x.CoDebtStatus!=f.Status)||
                    rows.Select(x=>x.Id).Distinct().Count()!=rows.Count||rows.Select(x=>x.DeclNo).Distinct(StringComparer.Ordinal).Count()!=rows.Count)
                    throw new InvalidOperationException("Customs source ambiguous.");
                // Never infer a clearance, a statutory deadline, tariff, or a matched C/O from number alone.
                var ids=rows.Where(x=>x.CoCertificateId is >0&&Key(x.CoNumber)).Select(x=>x.CoCertificateId!.Value).Distinct().ToArray();
                var links=ids.Length==0?new List<CoLinkSource>():await db.CoCertificates.AsNoTracking().Where(x=>x.OrgId==org&&ids.Contains(x.Id))
                    .Select(x=>new CoLinkSource(x.Id,x.CoNumber)).ToListAsync(ct);
                var items=rows.Select(x=>new{x.Id,x.OrgId,code=x.DeclNo,channel=Recorded(x.ChannelColor,"Green","Yellow","Red"),
                    status=Recorded(x.CoDebtStatus,"Cleared","PendingCO","Overdue"),createdAt=x.RegisteredAt,dueAt=x.CoDueDate,clearedAt=x.ClearedAt,
                    coLink=links.SingleOrDefault(l=>l.Id==x.CoCertificateId&&l.Code==x.CoNumber&&Key(l.Code))}).ToArray();
                await snapshot.RollbackAsync(ct);
                return new{orgId=org,kind,page=f.Page,pageSize=PageSize,total,filters=new{code=f.Code,status=f.Status},items};
            }
            throw new InvalidOperationException("Unknown Origin record family.");
        }
        finally{await db.Database.CloseConnectionAsync();}
    }
    public static VinaStrictReadRoute[] Routes(string issuer,string connectionString,IConfiguration configuration)
    {
        async Task<VinaResolvedNativeOrg?> Native(HttpContext c,VinaSignedWorkspaceIdentity id,VinaAuthorityReceipt a,CancellationToken ct)
        {await using var scope=c.RequestServices.CreateAsyncScope();return await ResolveNativeAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(),configuration,id,a,ct);}
        async Task<bool> Allowed(HttpContext c,VinaVerifiedWorkspace w,CancellationToken ct)
        {
            if(!CanRead(w.Roles))return false;
            var ticket=await c.AuthenticateAsync("Bearer");
            return ticket.Succeeded&&ticket.Principal is not null&&!AccessRules.IsExternal(ticket.Principal);
        }
        async Task<DbConnection?> Policy(HttpContext c,VinaVerifiedWorkspace w,CancellationToken ct)
        {if(!DbUtil.IsPostgres(connectionString))return null;var conn=new NpgsqlConnection(DbUtil.ToNpgsql(connectionString));try{await conn.OpenAsync(ct);return conn;}catch{await conn.DisposeAsync();return null;}}
        VinaStrictReadRoute Route(string kind,bool read)
        {
            var path=$"/api/v1/strict-origin/{kind}/"+(read?"list":"proof");
            var screen=kind=="lot"?"/lots":kind=="co"?"/co-certificates":"/customs";
            async Task<object?> Projection(HttpContext c,VinaVerifiedWorkspace w,CancellationToken ct)
            {
                var f=RequestedList(c.Request,kind);if(f is null||!w.IsFresh)throw new InvalidOperationException("Strict record source unavailable.");
                await using var scope=c.RequestServices.CreateAsyncScope();
                var tenant=scope.ServiceProvider.GetRequiredService<ITenantContext>();tenant.OrgId=w.Native.EffectiveOrgId;
                return await ReadListAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(),tenant.OrgId,kind,f,ct);
            }
            return new(path,AppCode,GroupId,screen,true,(c,ct)=>Task.FromResult(Request(c,issuer,kind,read)),Native,Allowed,Policy,read?Projection:null);
        }
        return [Route("lot",false),Route("lot",true),Route("co",false),Route("co",true),Route("customs",false),Route("customs",true)];
    }
    public static bool HeldApi(PathString p)=>p.StartsWithSegments("/api/v1/strict-origin");
    public static async Task HoldUnknownAsync(HttpContext c,RequestDelegate next)
    {if(!HeldApi(c.Request.Path)){await next(c);return;}c.Response.StatusCode=403;c.Response.Headers.CacheControl="no-store, private";await c.Response.WriteAsJsonAsync(new{state="UNKNOWN",operation="READ"},c.RequestAborted);}
}
