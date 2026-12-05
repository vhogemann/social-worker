using System.Collections.Generic;

namespace SocialWorker.BackgroundTasks.Models;

public sealed class BackgroundTasksHostOptions
{
    public List<WorkerOptions> DefaultWorkers { get; init; } = new();
}
