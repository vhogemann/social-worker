using DbUp;

namespace SocialWorker.VideoApi.Data;

public static class VideoStudioMigrator
{
    public static void ApplyMigrations(string connectionString, ILogger logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var migrationsPath = Path.Combine(AppContext.BaseDirectory, "Data", "Migrations");
        if (!Directory.Exists(migrationsPath))
        {
            migrationsPath = Path.Combine(Directory.GetCurrentDirectory(), "Data", "Migrations");
        }

        if (!Directory.Exists(migrationsPath))
        {
            throw new DirectoryNotFoundException($"Video Studio migrations directory not found at '{migrationsPath}'.");
        }

        EnsureDatabase.For.PostgresqlDatabase(connectionString);

        var upgrader = DeployChanges.To
            .PostgresqlDatabase(connectionString)
            .WithScriptsFromFileSystem(migrationsPath)
            .JournalToPostgresqlTable("public", "VideoStudioSchemaVersions")
            .LogToConsole()
            .Build();

        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
        {
            logger.LogError(result.Error, "Video Studio database migration failed.");
            throw new InvalidOperationException("Video Studio database migration failed.", result.Error);
        }

        logger.LogInformation("Video Studio database migrations applied successfully.");
    }
}
