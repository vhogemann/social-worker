using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using SocialWorker.BackgroundTasks.Entities;

namespace SocialWorker.BackgroundTasks.Abstractions;

public interface IBackgroundTaskDbContext
{
    DbSet<BackgroundTask> BackgroundTasks { get; }
    DatabaseFacade Database { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    EntityEntry Entry(object entity);
}
