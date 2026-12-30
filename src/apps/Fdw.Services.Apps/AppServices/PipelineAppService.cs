using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Apps;

/// <summary>Pipelines, and their runs.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(AppServices), ServiceName)]
public sealed class PipelineAppService : AppServiceBase
{
    /// <summary>The service's name, which <c>app.AppService.ServiceName</c> stores.</summary>
    public const string ServiceName = "Pipeline";

    /// <summary>Initializes a new instance of the <see cref="PipelineAppService"/> class.</summary>
    public PipelineAppService()
        : base(ServiceName)
    {
    }
}
