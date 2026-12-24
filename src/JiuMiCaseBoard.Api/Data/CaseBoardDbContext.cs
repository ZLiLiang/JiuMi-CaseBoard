using JiuMiCaseBoard.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JiuMiCaseBoard.Api.Data;

public sealed class CaseBoardDbContext(DbContextOptions<CaseBoardDbContext> options) : DbContext(options)
{
    public DbSet<UserAccount> UserAccounts => Set<UserAccount>();
    public DbSet<CaseRecord> Cases => Set<CaseRecord>();
    public DbSet<TimelineEvent> TimelineEvents => Set<TimelineEvent>();
    public DbSet<EvidenceFile> EvidenceFiles => Set<EvidenceFile>();
    public DbSet<ChatOcrMessage> ChatOcrMessages => Set<ChatOcrMessage>();
    public DbSet<SeveranceConfig> SeveranceConfigs => Set<SeveranceConfig>();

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

        modelBuilder.Entity<CaseRecord>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CaseNo).IsRequired().HasMaxLength(32);
            entity.HasIndex(x => x.CaseNo).IsUnique();
            entity.Property(x => x.EmployeeName).IsRequired().HasMaxLength(100);
            entity.Property(x => x.EmployeeCode).IsRequired().HasMaxLength(64);
            entity.Property(x => x.TenureYears).HasPrecision(5, 2);
            entity.Property(x => x.Department).IsRequired().HasMaxLength(100);
            entity.Property(x => x.Category).HasConversion<string>().HasMaxLength(64);
            entity.Property(x => x.Stage).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.EstimatedSeverance).HasPrecision(18, 2);
            entity.Property(x => x.Summary).IsRequired();
        });

        modelBuilder.Entity<EvidenceFile>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.OriginalFileName).IsRequired().HasMaxLength(260);
            entity.Property(x => x.StorageRelativePath).IsRequired().HasMaxLength(500);
            entity.Property(x => x.Sha256Hash).IsRequired().HasMaxLength(64);
            entity.Property(x => x.ContentType).IsRequired().HasMaxLength(128);
            entity.Property(x => x.OcrStatus).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.OcrError).HasMaxLength(1000);
            entity.HasIndex(x => new { x.CaseId, x.IsArchived, x.SortOrder });

            entity.HasOne(x => x.Case)
                .WithMany(c => c.EvidenceFiles)
                .HasForeignKey(x => x.CaseId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TimelineEvent>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Description).IsRequired().HasMaxLength(2000);
            entity.HasIndex(x => new { x.CaseId, x.EventDate });

            entity.HasOne(x => x.Case)
                .WithMany(c => c.TimelineEvents)
                .HasForeignKey(x => x.CaseId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.LinkedEvidence)
                .WithMany()
                .HasForeignKey(x => x.LinkedEvidenceId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<ChatOcrMessage>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.SpeakerRole).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.MessageTimeText).HasMaxLength(128);
            entity.Property(x => x.TextContent).IsRequired();
            entity.Property(x => x.BboxJson).IsRequired().HasMaxLength(256);
            entity.HasIndex(x => new { x.CaseId, x.EvidenceFileId, x.SequenceNo });

            entity.HasOne(x => x.Case)
                .WithMany()
                .HasForeignKey(x => x.CaseId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.EvidenceFile)
                .WithMany()
                .HasForeignKey(x => x.EvidenceFileId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<SeveranceConfig>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.LocalThreeTimesAvgWageCap).HasPrecision(18, 2);
            entity.Property(x => x.DefaultRoundingRule).HasConversion<string>().HasMaxLength(32);
        });
    }
}
