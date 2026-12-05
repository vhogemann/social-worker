using Microsoft.EntityFrameworkCore;
using SocialWorker.BackgroundTasks.Entities;

namespace SocialWorker.BackgroundTasks.Data;

public static class BackgroundTasksModelBuilderExtensions
{
    public static ModelBuilder ConfigureBackgroundTasks(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BackgroundTask>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.TaskType).HasMaxLength(100);
            e.Property(x => x.PayloadJson).HasColumnType("text");
            e.Property(x => x.LockedByWorker).HasMaxLength(150);
            e.Property(x => x.LastError).HasColumnType("text");
            e.Property(x => x.DeduplicationKey).HasMaxLength(300);
            e.HasIndex(x => new { x.Status, x.NextAttemptAt });
            e.HasIndex(x => x.LockedUntil);
            e.HasIndex(x => new { x.TaskType, x.CreatedAt });
            e.HasIndex(x => x.DeduplicationKey);
            e.HasIndex(x => x.DeduplicationKey, "IX_BackgroundTasks_Active_DeduplicationKey")
                .HasFilter("\"DeduplicationKey\" IS NOT NULL AND \"Status\" IN (0, 1)")
                .IsUnique();
        });

        return modelBuilder;
    }
}
