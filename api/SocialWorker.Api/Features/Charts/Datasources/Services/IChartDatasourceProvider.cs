using System;
using System.Threading;
using System.Threading.Tasks;
using SocialWorker.Api.Features.Charts.Datasources.Models;

namespace SocialWorker.Api.Features.Charts.Datasources.Services;

public interface IChartDatasourceProvider
{
    string Id { get; }
    DatasourceDescriptor Descriptor { get; }
    TimeSpan CacheTtl { get; }
    Task<DatasourceResolutionResult> ResolveAsync(ChartDatasourceSpec spec, CancellationToken ct = default);
}
