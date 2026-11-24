using Microsoft.EntityFrameworkCore;

namespace BiliFlow.Infrastructure.Data;

/// <summary>
/// 历史库上下文。表结构由 <see cref="SqliteSchemaMigrator"/> 的 DDL 建立，
/// EF 只负责映射与查询，因此模型与 DDL 必须保持同名同义（有集成测试兜底）。
/// </summary>
public sealed class BiliFlowDbContext : DbContext
{
    /// <summary>创建上下文。</summary>
    public BiliFlowDbContext(DbContextOptions<BiliFlowDbContext> options)
        : base(options)
    {
    }

    /// <summary>下载历史主表。</summary>
    public DbSet<DownloadItemEntity> DownloadItems => Set<DownloadItemEntity>();

    /// <summary>尝试记录表。</summary>
    public DbSet<DownloadAttemptEntity> DownloadAttempts => Set<DownloadAttemptEntity>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<DownloadItemEntity>(entity =>
        {
            entity.ToTable("DownloadItems");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Id).HasColumnName("Id");
            entity.Property(item => item.VideoId).HasColumnName("VideoId").IsRequired();
            entity.Property(item => item.PageIndex).HasColumnName("PageIndex");
            entity.Property(item => item.Title).HasColumnName("Title").IsRequired();
            entity.Property(item => item.PartTitle).HasColumnName("PartTitle");
            entity.Property(item => item.UploaderName).HasColumnName("UploaderName");
            entity.Property(item => item.ThumbnailUrl).HasColumnName("ThumbnailUrl");
            entity.Property(item => item.DurationSeconds).HasColumnName("DurationSeconds");
            entity.Property(item => item.Container).HasColumnName("Container").IsRequired();
            entity.Property(item => item.QualityLabel).HasColumnName("QualityLabel");
            entity.Property(item => item.VideoFormatId).HasColumnName("VideoFormatId");
            entity.Property(item => item.VideoCodec).HasColumnName("VideoCodec");
            entity.Property(item => item.AudioFormatId).HasColumnName("AudioFormatId");
            entity.Property(item => item.AudioCodec).HasColumnName("AudioCodec");
            entity.Property(item => item.Height).HasColumnName("Height");
            entity.Property(item => item.Width).HasColumnName("Width");
            entity.Property(item => item.FilePath).HasColumnName("FilePath");
            entity.Property(item => item.FileSizeBytes).HasColumnName("FileSizeBytes");
            entity.Property(item => item.Outcome).HasColumnName("Outcome");
            entity.Property(item => item.FailureCode).HasColumnName("FailureCode");
            entity.Property(item => item.FailureMessage).HasColumnName("FailureMessage");
            entity.Property(item => item.AttemptCount).HasColumnName("AttemptCount");
            entity.Property(item => item.SourceUrl).HasColumnName("SourceUrl").IsRequired();
            entity.Property(item => item.CreatedAtUtc).HasColumnName("CreatedAtUtc");
            entity.Property(item => item.StartedAtUtc).HasColumnName("StartedAtUtc");
            entity.Property(item => item.CompletedAtUtc).HasColumnName("CompletedAtUtc");
            entity.Property(item => item.LastUpdatedUtc).HasColumnName("LastUpdatedUtc");

            entity.HasIndex(item => item.CreatedAtUtc).HasDatabaseName("IX_DownloadItems_CreatedAtUtc");
            entity.HasIndex(item => item.Outcome).HasDatabaseName("IX_DownloadItems_Status");
            entity.HasIndex(item => new { item.VideoId, item.PageIndex }).HasDatabaseName("IX_DownloadItems_VideoId_PageIndex");
            entity.HasIndex(item => item.FilePath).HasDatabaseName("IX_DownloadItems_FilePath");
        });

        modelBuilder.Entity<DownloadAttemptEntity>(entity =>
        {
            entity.ToTable("DownloadAttempts");
            entity.HasKey(attempt => attempt.Id);
            entity.Property(attempt => attempt.Id).HasColumnName("Id");
            entity.Property(attempt => attempt.DownloadItemId).HasColumnName("DownloadItemId");
            entity.Property(attempt => attempt.AttemptNumber).HasColumnName("AttemptNumber");
            entity.Property(attempt => attempt.StartedAtUtc).HasColumnName("StartedAtUtc");
            entity.Property(attempt => attempt.EndedAtUtc).HasColumnName("EndedAtUtc");
            entity.Property(attempt => attempt.Outcome).HasColumnName("Outcome");
            entity.Property(attempt => attempt.FailureCode).HasColumnName("FailureCode");
            entity.Property(attempt => attempt.ErrorMessage).HasColumnName("ErrorMessage");
            entity.Property(attempt => attempt.BytesDownloaded).HasColumnName("BytesDownloaded");
            entity.Property(attempt => attempt.AverageSpeedBytesPerSecond).HasColumnName("AverageSpeedBytesPerSecond");
            entity.Property(attempt => attempt.YtDlpVersion).HasColumnName("YtDlpVersion");

            entity.HasIndex(attempt => attempt.DownloadItemId).HasDatabaseName("IX_DownloadAttempts_DownloadItemId");
            entity.HasIndex(attempt => attempt.StartedAtUtc).HasDatabaseName("IX_DownloadAttempts_StartedAtUtc");

            entity.HasOne(attempt => attempt.Item)
                .WithMany(item => item.Attempts)
                .HasForeignKey(attempt => attempt.DownloadItemId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
