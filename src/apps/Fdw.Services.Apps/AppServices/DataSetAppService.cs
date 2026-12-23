using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Apps;

/// <summary>Data sets.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(AppServices), ServiceName)]
public sealed class DataSetAppService : AppServiceBase
{
    /// <summary>The service's name, which <c>app.AppService.ServiceName</c> stores.</summary>
    public const string ServiceName = "DataSet";

    /// <summary>Initializes a new instance of the <see cref="DataSetAppService"/> class.</summary>
    public DataSetAppService()
        : base(ServiceName)
    {
    }
}
