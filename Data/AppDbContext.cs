using Microsoft.EntityFrameworkCore;
using MiniOrigin.Models;

namespace MiniOrigin.Data;

public class AppDbContext : DbContext
{
    private readonly Guid _orgId;
    internal Guid CurrentOrgId => _orgId;
    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant) : base(options) => _orgId = tenant.OrgId;

    public DbSet<Org> Orgs => Set<Org>();
    public DbSet<Gln> Glns => Set<Gln>();
    public DbSet<Cte> Ctes => Set<Cte>();
    public DbSet<KdeDef> Kdes => Set<KdeDef>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Lot> Lots => Set<Lot>();
    public DbSet<LotLink> LotLinks => Set<LotLink>();
    public DbSet<TraceEvent> Events => Set<TraceEvent>();
    public DbSet<FtaAgreement> FtaAgreements => Set<FtaAgreement>();
    public DbSet<HsCodeMaster> HsCodes => Set<HsCodeMaster>();
    public DbSet<ProductBomItem> BomItems => Set<ProductBomItem>();
    public DbSet<CoCertificate> CoCertificates => Set<CoCertificate>();
    public DbSet<CustomsDeclaration> CustomsDeclarations => Set<CustomsDeclaration>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        if (Database.IsNpgsql()) b.HasDefaultSchema("miniorigin");
        b.Entity<Org>().HasIndex(x => x.ApiKey).IsUnique();
        b.Entity<Gln>(e => { e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique(); e.HasQueryFilter(x => x.OrgId == _orgId); });
        b.Entity<Cte>(e => { e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique(); e.HasQueryFilter(x => x.OrgId == _orgId); });
        b.Entity<KdeDef>(e =>
        {
            e.Property(x => x.MinValue).HasPrecision(18, 3);
            e.Property(x => x.MaxValue).HasPrecision(18, 3);
            e.HasOne(x => x.Cte).WithMany(x => x.Kdes).HasForeignKey(x => x.CteId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<Product>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.NetWeightKg).HasPrecision(18, 3);
            e.Property(x => x.StandardYieldPct).HasPrecision(9, 2);
            e.Property(x => x.FobUnitPrice).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<Lot>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();            // GLOBAL — tra cứu công khai xuyên tenant
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.Property(x => x.FobUnitValue).HasPrecision(18, 2);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId);
            e.HasOne(x => x.OriginGln).WithMany().HasForeignKey(x => x.OriginGlnId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<LotLink>(e =>
        {
            e.HasIndex(x => new { x.ChildLotId, x.ParentLotId }).IsUnique();
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.Property(x => x.YieldPct).HasPrecision(9, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<TraceEvent>(e =>
        {
            e.HasIndex(x => x.LotId);
            e.HasOne(x => x.Lot).WithMany(x => x.Events).HasForeignKey(x => x.LotId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<FtaAgreement>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.DefaultRvcThresholdPct).HasPrecision(9, 2);
            e.Property(x => x.DeMinimisPct).HasPrecision(9, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<HsCodeMaster>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.HsCode }).IsUnique();
            e.Property(x => x.MfnTaxRatePct).HasPrecision(9, 2);
            e.Property(x => x.FtaTaxRatePct).HasPrecision(9, 2);
            e.Property(x => x.AtigaTaxPct).HasPrecision(9, 2);
            e.Property(x => x.AcftaTaxPct).HasPrecision(9, 2);
            e.Property(x => x.AkftaTaxPct).HasPrecision(9, 2);
            e.Property(x => x.EvftaTaxPct).HasPrecision(9, 2);
            e.Property(x => x.QuotaVolumeTon).HasPrecision(18, 2);
            e.Property(x => x.QuotaUsedTon).HasPrecision(18, 2);
            e.Property(x => x.RvcMinPct).HasPrecision(9, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<ProductBomItem>(e =>
        {
            e.Property(x => x.QtyPerUnit).HasPrecision(18, 4);
            e.Property(x => x.UnitCost).HasPrecision(18, 2);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<CoCertificate>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.CoNumber }).IsUnique();
            e.Property(x => x.FobTotalValue).HasPrecision(18, 2);
            e.Property(x => x.VnmTotalValue).HasPrecision(18, 2);
            e.Property(x => x.VomTotalValue).HasPrecision(18, 2);
            e.Property(x => x.CalculatedRvcPct).HasPrecision(9, 2);
            e.Property(x => x.RvcThresholdPct).HasPrecision(9, 2);
            e.Property(x => x.MfnDutyRatePct).HasPrecision(9, 2);
            e.Property(x => x.FtaDutyRatePct).HasPrecision(9, 2);
            e.Property(x => x.DutySavedAmount).HasPrecision(18, 2);
            e.Property(x => x.RvcBuildUpPct).HasPrecision(9, 2);
            e.HasOne(x => x.Lot).WithMany().HasForeignKey(x => x.LotId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<CustomsDeclaration>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.DeclNo }).IsUnique();
            e.Property(x => x.FobValueUsd).HasPrecision(18, 2);
            e.Property(x => x.MfnDutyUsd).HasPrecision(18, 2);
            e.Property(x => x.FtaDutyUsd).HasPrecision(18, 2);
            e.Property(x => x.DutySavedUsd).HasPrecision(18, 2);
            e.HasOne(x => x.CoCertificate).WithMany().HasForeignKey(x => x.CoCertificateId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        // Hai người cùng duyệt hay ghi sổ một chứng từ thì chỉ một lượt thắng: UPDATE kèm giá trị cũ, lệch thì DbUpdateConcurrencyException (API trả 409).
        foreach (var p in b.Model.GetEntityTypes().SelectMany(e => e.GetProperties()).Where(p => !p.IsPrimaryKey() && (p.Name.EndsWith("Status"))))
            p.IsConcurrencyToken = true;
    }

    public override int SaveChanges() { StampOrg(); return base.SaveChanges(); }
    public override Task<int> SaveChangesAsync(CancellationToken ct = default) { StampOrg(); return base.SaveChangesAsync(ct); }
    /// <summary>Tổ chức luôn lấy từ phiên: không nhận mã tổ chức trong thân yêu cầu khi thêm, không cho đổi tổ chức khi sửa.</summary>
    private void StampOrg()
    {
        foreach (var e in ChangeTracker.Entries<IOrgOwned>())
            if (e.State == EntityState.Added) e.Entity.OrgId = _orgId;
            else if (e.State == EntityState.Modified && e.Property(x => x.OrgId) is { IsModified: true } org)
            {
                org.CurrentValue = org.OriginalValue;
                org.IsModified = false;
            }
    }
}
