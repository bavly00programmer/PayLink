using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Accounts.Domain.Entities;

namespace PayLink.Modules.Accounts.Infrastructure.Persistence;

public sealed class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;
    public bool IsBlocked { get; set; }
    public DateTime? BlockedUntilUtc { get; set; }
}

public sealed class AccountsDbContext(DbContextOptions<AccountsDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole, string>(options)
{
    public DbSet<CustomerProfile> CustomerProfiles => Set<CustomerProfile>();
    public DbSet<AgentProfile> AgentProfiles => Set<AgentProfile>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<WalletHold> WalletHolds => Set<WalletHold>();
    public DbSet<WalletTopUp> WalletTopUps => Set<WalletTopUp>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("accounts");

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.BlockedUntilUtc);
        });

        builder.Entity<CustomerProfile>(entity =>
        {
            entity.ToTable("customer_profiles");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.UserId).HasMaxLength(450).IsRequired();
            entity.HasIndex(x => x.UserId).IsUnique();
            entity.Property(x => x.VerificationLevel).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AgentProfile>(entity =>
        {
            entity.ToTable("agent_profiles");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.UserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.TerminalCode).HasMaxLength(64).IsRequired();
            entity.HasAlternateKey(x => x.UserId);
            entity.HasIndex(x => x.TerminalCode).IsUnique();
            entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Wallet>(entity =>
        {
            entity.ToTable("wallets");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.OwnerUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            entity.HasIndex(x => x.OwnerUserId).IsUnique();
            entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<LedgerEntry>(entity =>
        {
            entity.ToTable("ledger_entries");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.EntryType).HasConversion<string>().HasMaxLength(24).IsRequired();
            entity.Property(x => x.BalanceBucket).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(x => x.ReferenceType).HasMaxLength(32).IsRequired();
            entity.Property(x => x.ReferenceId).HasMaxLength(128).IsRequired();
            entity.HasIndex(x => new { x.WalletId, x.BalanceBucket, x.Id });
            entity.HasOne<Wallet>().WithMany().HasForeignKey(x => x.WalletId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<WalletHold>(entity =>
        {
            entity.ToTable("wallet_holds");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.PaymentReference).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.HasIndex(x => x.PaymentReference).IsUnique();
            entity.HasOne<Wallet>().WithMany().HasForeignKey(x => x.WalletId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<WalletTopUp>(entity =>
        {
            entity.ToTable("wallet_top_ups");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.Method).HasConversion<string>().HasMaxLength(24).IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(x => x.Reference).HasMaxLength(64).IsRequired();
            entity.Property(x => x.AgentUserId).HasMaxLength(450);
            entity.HasIndex(x => x.Reference).IsUnique();
            entity.HasOne<Wallet>().WithMany().HasForeignKey(x => x.WalletId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AgentProfile>().WithMany().HasForeignKey(x => x.AgentUserId)
                .HasPrincipalKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
