using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SocialWorker.VisualClients.Charts.Datasources.Models;

namespace SocialWorker.VisualClients.Charts.Datasources.Services;

public interface IChartDatasourceOrchestrator
{
    IReadOnlyList<DatasourceDescriptor> ListDatasources();
    Task<DatasourceResolutionResult> ResolveAsync(ChartDatasourceSpec spec, CancellationToken ct = default);
}
