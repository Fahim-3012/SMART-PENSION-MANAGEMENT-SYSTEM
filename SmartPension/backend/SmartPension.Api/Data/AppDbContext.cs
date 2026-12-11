using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Models;

namespace SmartPension.Api.Data;

/// <summary>
/// The application tables of the SRS (21 + pension ledger and withdrawals) (Users = AspNetUsers via ASP.NET Core Identity) plus the Identity tables.
/// </summary>
public class AppDbContext : IdentityDbContext<ApplicationUser>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Agent> Agents => Set<Agent>();
    public DbSet<ClaimOfficer> ClaimOfficers => Set<ClaimOfficer>();
    public DbSet<InsuranceType> InsuranceTypes => Set<InsuranceType>();
    public DbSet<InsurancePlan> InsurancePlans => Set<InsurancePlan>();
    public DbSet<Policy> Policies => Set<Policy>();
    public DbSet<PolicyDocument> PolicyDocuments => Set<PolicyDocument>();
    public DbSet<PremiumPayment> PremiumPayments => Set<PremiumPayment>();
    public DbSet<InsuranceClaim> Claims => Set<InsuranceClaim>();
    public DbSet<ClaimDocument> ClaimDocuments => Set<ClaimDocument>();
    public DbSet<ClaimPayment> ClaimPayments => Set<ClaimPayment>();
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<BankVerification> BankVerifications => Set<BankVerification>();
    public DbSet<Nominee> Nominees => Set<Nominee>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Complaint> Complaints => Set<Complaint>();
    public DbSet<Commission> Commissions => Set<Commission>();
    public DbSet<FaceVerification> FaceVerifications => Set<FaceVerification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<PensionRecord> PensionRecords => Set<PensionRecord>();
    public DbSet<PensionTransaction> PensionTransactions => Set<PensionTransaction>();
    public DbSet<PensionWithdrawal> PensionWithdrawals => Set<PensionWithdrawal>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Store every enum as a readable string column.
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(30);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<Customer>(e =>
        {
            e.HasOne(c => c.User).WithOne(u => u.Customer)
                .HasForeignKey<Customer>(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(c => c.Agent).WithMany(a => a.Customers)
                .HasForeignKey(c => c.AgentId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(c => c.UserId).IsUnique();
            e.HasIndex(c => c.NidNumber).IsUnique();
            e.HasIndex(c => c.CustomerCode).IsUnique();
            e.HasIndex(c => c.Phone);
            e.HasIndex(c => c.Status);
            e.HasIndex(c => c.KycStatus);
            e.HasIndex(c => c.PensionId);
        });

        b.Entity<Agent>(e =>
        {
            e.HasOne(a => a.User).WithOne(u => u.Agent)
                .HasForeignKey<Agent>(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(a => a.UserId).IsUnique();
            e.HasIndex(a => a.AgentCode).IsUnique();
        });

        b.Entity<ClaimOfficer>(e =>
        {
            e.HasOne(o => o.User).WithOne(u => u.ClaimOfficer)
                .HasForeignKey<ClaimOfficer>(o => o.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(o => o.UserId).IsUnique();
            e.HasIndex(o => o.OfficerCode).IsUnique();
        });

        b.Entity<InsuranceType>(e => e.HasIndex(t => t.Code).IsUnique());

        b.Entity<InsurancePlan>(e =>
        {
            e.HasOne(p => p.InsuranceType).WithMany(t => t.Plans)
                .HasForeignKey(p => p.InsuranceTypeId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(p => p.Code).IsUnique();
        });

        b.Entity<Policy>(e =>
        {
            e.HasOne(p => p.Customer).WithMany(c => c.Policies)
                .HasForeignKey(p => p.CustomerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(p => p.InsurancePlan).WithMany()
                .HasForeignKey(p => p.InsurancePlanId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(p => p.Agent).WithMany(a => a.Policies)
                .HasForeignKey(p => p.AgentId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(p => p.PolicyNumber).IsUnique();
            e.HasIndex(p => p.Status);
            e.HasIndex(p => p.EndDate);
        });

        b.Entity<PolicyDocument>(e =>
            e.HasOne(d => d.Policy).WithMany(p => p.Documents)
                .HasForeignKey(d => d.PolicyId).OnDelete(DeleteBehavior.Cascade));

        b.Entity<PremiumPayment>(e =>
        {
            e.HasOne(x => x.Policy).WithMany(p => p.Premiums)
                .HasForeignKey(x => x.PolicyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.PolicyId, x.InstallmentNumber }).IsUnique();
            e.HasIndex(x => x.InvoiceNumber).IsUnique();
            e.HasIndex(x => x.ReceiptNumber).IsUnique();
            e.HasIndex(x => new { x.Status, x.DueDate });
            e.HasIndex(x => x.PaidAt);
        });

        b.Entity<InsuranceClaim>(e =>
        {
            e.ToTable("Claims");
            e.HasOne(c => c.Policy).WithMany(p => p.Claims)
                .HasForeignKey(c => c.PolicyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.Customer).WithMany(cu => cu.Claims)
                .HasForeignKey(c => c.CustomerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(c => c.BankAccount).WithMany()
                .HasForeignKey(c => c.BankAccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.AssignedOfficer).WithMany()
                .HasForeignKey(c => c.AssignedOfficerId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(c => c.ClaimNumber).IsUnique();
            e.HasIndex(c => c.Status);
        });

        b.Entity<ClaimDocument>(e =>
            e.HasOne(d => d.Claim).WithMany(c => c.Documents)
                .HasForeignKey(d => d.ClaimId).OnDelete(DeleteBehavior.Cascade));

        b.Entity<ClaimPayment>(e =>
        {
            e.HasOne(p => p.Claim).WithOne(c => c.Payment)
                .HasForeignKey<ClaimPayment>(p => p.ClaimId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(p => p.BankAccount).WithMany()
                .HasForeignKey(p => p.BankAccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(p => p.ClaimId).IsUnique();
            e.HasIndex(p => p.Status);
        });

        b.Entity<BankAccount>(e =>
        {
            e.HasOne(x => x.Customer).WithMany(c => c.BankAccounts)
                .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.Status);
        });

        b.Entity<BankVerification>(e =>
            e.HasOne(v => v.BankAccount).WithMany(a => a.Verifications)
                .HasForeignKey(v => v.BankAccountId).OnDelete(DeleteBehavior.Cascade));

        b.Entity<Nominee>(e =>
        {
            e.HasOne(x => x.Customer).WithMany(c => c.Nominees)
                .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.Status);
        });

        b.Entity<Complaint>(e =>
        {
            e.HasOne(x => x.Customer).WithMany(c => c.Complaints)
                .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.ComplaintNumber).IsUnique();
        });

        b.Entity<Commission>(e =>
        {
            e.HasOne(x => x.Agent).WithMany(a => a.Commissions)
                .HasForeignKey(x => x.AgentId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Policy).WithMany()
                .HasForeignKey(x => x.PolicyId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.PremiumPayment).WithMany()
                .HasForeignKey(x => x.PremiumPaymentId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.Status);
        });

        b.Entity<FaceVerification>(e =>
        {
            e.HasOne(x => x.Customer).WithMany(c => c.FaceVerifications)
                .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.Status);
        });

        b.Entity<PensionRecord>(e =>
        {
            e.HasIndex(r => r.PensionId).IsUnique();
            e.HasIndex(r => r.NidNumber).IsUnique();
            e.HasIndex(r => r.ClaimedByCustomerId);
        });

        b.Entity<PensionTransaction>(e =>
        {
            e.HasOne(t => t.Customer).WithMany().HasForeignKey(t => t.CustomerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(t => t.Withdrawal).WithMany().HasForeignKey(t => t.WithdrawalId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(t => new { t.CustomerId, t.CreatedAt });
            // One monthly credit per customer and month (MySQL allows many NULL periods for withdrawals).
            e.HasIndex(t => new { t.CustomerId, t.Period }).IsUnique();
        });

        b.Entity<PensionWithdrawal>(e =>
        {
            e.HasOne(w => w.Customer).WithMany().HasForeignKey(w => w.CustomerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(w => w.BankAccount).WithMany().HasForeignKey(w => w.BankAccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(w => w.WithdrawalNumber).IsUnique();
            e.HasIndex(w => w.Status);
            e.HasIndex(w => new { w.CustomerId, w.RequestedAt });
        });

        b.Entity<Notification>(e => e.HasIndex(x => new { x.UserId, x.IsRead }));
        b.Entity<AuditLog>(e => { e.HasIndex(x => x.CreatedAt); e.HasIndex(x => x.Action); e.HasIndex(x => x.UserId); });
    }
}
