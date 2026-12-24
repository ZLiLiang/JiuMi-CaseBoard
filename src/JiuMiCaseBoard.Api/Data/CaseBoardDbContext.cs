using JiuMiCaseBoard.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JiuMiCaseBoard.Api.Data;

public sealed class CaseBoardDbContext(DbContextOptions<CaseBoardDbContext> options) : DbContext(options)
{
    public DbSet<UserAccount> UserAccounts => Set<UserAccount>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<UserAccount>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Username).IsRequired().HasMaxLength(100);
            entity.HasIndex(x => x.Username).IsUnique();
            entity.Property(x => x.PasswordHash).IsRequired().HasMaxLength(512);
            entity.Property(x => x.Role).IsRequired().HasMaxLength(32);
            entity.Property(x => x.ExternalAdSid).HasMaxLength(128);
        });
    }
}
