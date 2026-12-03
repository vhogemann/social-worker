using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SocialWorker.Api.Features.Charts.Datasources.Models;

namespace SocialWorker.Api.Features.Charts.Datasources.Services;

public interface IChartDatasourceOrchestrator
{
    IReadOnlyList<DatasourceDescriptor> ListDatasources();
    Task<DatasourceResolutionResult> ResolveAsync(ChartDatasourceSpec spec, CancellationToken ct = default);
}
