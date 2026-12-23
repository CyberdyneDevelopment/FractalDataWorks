using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Apps;

/// <summary>Data stores: the databases, folders and services a connection reaches.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(AppServices), ServiceName)]
public sealed class DataStoreAppService : AppServiceBase
{
    /// <summary>The service's name, which <c>app.AppService.ServiceName</c> stores.</summary>
    public const string ServiceName = "DataStore";

    /// <summary>Initializes a new instance of the <see cref="DataStoreAppService"/> class.</summary>
    public DataStoreAppService()
        : base(ServiceName)
    {
    }
}
