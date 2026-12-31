using Microsoft.EntityFrameworkCore;
using SocialWorker.BackgroundTasks.Abstractions;
using SocialWorker.BackgroundTasks.Data;
using SocialWorker.BackgroundTasks.Entities;
using SocialWorker.VideoApi.Data.Entities;

namespace SocialWorker.VideoApi.Data;

public class VideoStudioDbContext : DbContext, IBackgroundTaskDbContext
{
    public VideoStudioDbContext(DbContextOptions<VideoStudioDbContext> options) : base(options)
    {
    }

    public DbSet<BackgroundTask> BackgroundTasks => Set<BackgroundTask>();
    public DbSet<VideoProject> VideoProjects => Set<VideoProject>();
    public DbSet<VideoProjectVersion> VideoProjectVersions => Set<VideoProjectVersion>();
    public DbSet<VideoSourceClip> VideoSourceClips => Set<VideoSourceClip>();
    public DbSet<VideoUploadSession> VideoUploadSessions => Set<VideoUploadSession>();
    public DbSet<VideoEdlRevision> VideoEdlRevisions => Set<VideoEdlRevision>();
    public DbSet<VideoVisualAsset> VideoVisualAssets => Set<VideoVisualAsset>();
    public DbSet<SharedLlmProviderRecord> LlmProviders => Set<SharedLlmProviderRecord>();
    public DbSet<SharedUserRecord> Users => Set<SharedUserRecord>();
    public DbSet<SharedTemplateRecord> Templates => Set<SharedTemplateRecord>();
    public DbSet<SharedMediaAssetRecord> MediaAssets => Set<SharedMediaAssetRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ConfigureBackgroundTasks();

        modelBuilder.Entity<VideoProject>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Description).HasColumnType("text");
            e.Property(x => x.GoalPrompt).HasColumnType("text");
            e.Property(x => x.Language).HasMaxLength(16);
            e.Property(x => x.StatusMessage).HasMaxLength(1000);
            e.Property(x => x.ErrorMessage).HasColumnType("text");
            e.Property(x => x.RawVideoPath).HasMaxLength(500);
            e.Property(x => x.AudioPath).HasMaxLength(500);
            e.Property(x => x.ProxyVideoPath).HasMaxLength(500);
            e.Property(x => x.TranscriptPath).HasMaxLength(500);
            e.Property(x => x.OutputVideoPath).HasMaxLength(500);
            e.Property(x => x.CurrentRenderJobId).HasMaxLength(100);
            e.Property(x => x.RenderEncoder).HasMaxLength(64);
            e.Property(x => x.SilenceIntervalsJson).HasColumnType("text");
            e.Property(x => x.WaveformPeaksJson).HasColumnType("text");
            e.Property(x => x.CurrentEdlJson).HasColumnType("text");
            e.Property(x => x.TagsJson).HasColumnType("text");
            e.Property(x => x.SpeakerNamesJson).HasColumnType("text");
            e.Property(x => x.AgentMessagesJson).HasColumnType("text");
            e.Property(x => x.PendingQuestionsJson).HasColumnType("text");
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => x.Status);
        });

        modelBuilder.Entity<VideoUploadSession>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.FileName).HasMaxLength(255);
            e.Property(x => x.ContentType).HasMaxLength(100);
            e.Property(x => x.ReceivedChunksJson).HasColumnType("text");
            e.Property(x => x.TempDirectory).HasMaxLength(500);
            e.Property(x => x.ErrorMessage).HasColumnType("text");
            e.HasIndex(x => x.ProjectId);
            e.HasIndex(x => x.ClipId);
            e.HasIndex(x => new { x.Status, x.ExpiresAt });
            e.HasOne(x => x.Project)
                .WithMany(x => x.UploadSessions)
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Clip)
                .WithMany()
                .HasForeignKey(x => x.ClipId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<VideoSourceClip>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.StatusMessage).HasMaxLength(1000);
            e.Property(x => x.ErrorMessage).HasColumnType("text");
            e.Property(x => x.RawVideoPath).HasMaxLength(500);
            e.Property(x => x.AudioPath).HasMaxLength(500);
            e.Property(x => x.ProxyVideoPath).HasMaxLength(500);
            e.Property(x => x.TranscriptPath).HasMaxLength(500);
            e.Property(x => x.SilenceIntervalsJson).HasColumnType("text");
            e.Property(x => x.WaveformPeaksJson).HasColumnType("text");
            e.HasIndex(x => new { x.ProjectId, x.ClipIndex });
            e.HasOne(x => x.Project)
                .WithMany(x => x.SourceClips)
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<VideoProjectVersion>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Description).HasColumnType("text");
            e.Property(x => x.GoalPrompt).HasColumnType("text");
            e.Property(x => x.StatusMessage).HasMaxLength(1000);
            e.Property(x => x.ErrorMessage).HasColumnType("text");
            e.Property(x => x.CurrentEdlJson).HasColumnType("text");
            e.Property(x => x.OutputVideoPath).HasMaxLength(500);
            e.Property(x => x.CurrentRenderJobId).HasMaxLength(100);
            e.Property(x => x.RenderEncoder).HasMaxLength(64);
            e.Property(x => x.TagsJson).HasColumnType("text");
            e.Property(x => x.AgentMessagesJson).HasColumnType("text");
            e.Property(x => x.PendingQuestionsJson).HasColumnType("text");
            e.HasIndex(x => new { x.ProjectId, x.VersionIndex });
            e.HasIndex(x => x.ProjectId)
                .IsUnique()
                .HasFilter(Database.IsNpgsql() ? "\"IsPrimary\" = true" : "\"IsPrimary\" = 1");
            e.HasOne(x => x.Project)
                .WithMany(x => x.Versions)
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.SourceVersion)
                .WithMany()
                .HasForeignKey(x => x.SourceVersionId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<VideoEdlRevision>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Summary).HasMaxLength(500);
            e.Property(x => x.EdlJson).HasColumnType("text");
            e.HasIndex(x => x.ProjectId);
            e.HasIndex(x => new { x.VersionId, x.RevisionNumber })
                .IsUnique()
                .HasFilter("\"VersionId\" IS NOT NULL");
            e.HasOne(x => x.Project)
                .WithMany(x => x.EdlRevisions)
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Version)
                .WithMany(x => x.EdlRevisions)
                .HasForeignKey(x => x.VersionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<VideoVisualAsset>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.PromptOrSpecJson).HasColumnType("text");
            e.Property(x => x.FilePath).HasMaxLength(500);
            e.Property(x => x.MimeType).HasMaxLength(100);
            e.Property(x => x.PosterFilePath).HasMaxLength(500);
            e.HasIndex(x => x.ProjectId);
            e.HasOne(x => x.Project)
                .WithMany(x => x.VisualAssets)
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SharedLlmProviderRecord>(e =>
        {
            e.ToTable("LlmProviders");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.ProviderType).HasMaxLength(50);
            e.Property(x => x.BaseUrl).HasMaxLength(500);
            e.Property(x => x.ApiKey).HasMaxLength(500);
            e.Property(x => x.Model).HasMaxLength(200);
        });

        modelBuilder.Entity<SharedUserRecord>(e =>
        {
            e.ToTable("Users");
            e.HasKey(x => x.Id);
        });

        modelBuilder.Entity<SharedTemplateRecord>(e =>
        {
            e.ToTable("Templates");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(150);
            e.Property(x => x.Description).HasMaxLength(1000);
            e.Property(x => x.Schema).HasColumnType("text");
        });

        modelBuilder.Entity<SharedMediaAssetRecord>(e =>
        {
            e.ToTable("MediaAssets");
            e.HasKey(x => x.Id);
            e.Property(x => x.FilePath).HasMaxLength(500);
            e.Property(x => x.MimeType).HasMaxLength(100);
        });
    }
}
