using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;

namespace Fdw.Services.Apps;

/// <summary>A data portal: the app the data management services are used through (FDW-9993).</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(AppTypes), TypeName)]
public sealed class DataPortalAppType : AppTypeBase
{
    /// <summary>The type's name, which the row of a data portal states as its <c>Implementation</c>.</summary>
    public const string TypeName = "DataPortal";

    /// <summary>Initializes a new instance of the <see cref="DataPortalAppType"/> class.</summary>
    public DataPortalAppType()
        : base(
            name: TypeName,
            displayName: "Data Portal",
            description: "The data management services in one app: workspaces, connections, data stores, data sets, pipelines, calculations, schedules, quality and tags",
            offeredServices:
            [
                WorkspaceAppService.ServiceName, ConnectionAppService.ServiceName, DataStoreAppService.ServiceName, DataSetAppService.ServiceName,
                PipelineAppService.ServiceName, CalculationAppService.ServiceName, ScheduleAppService.ServiceName, QualityAppService.ServiceName,
                TagAppService.ServiceName,
            ])
    {
    }
}
