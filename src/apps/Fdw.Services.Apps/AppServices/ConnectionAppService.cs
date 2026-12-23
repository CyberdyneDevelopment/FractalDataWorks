using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Apps;

/// <summary>Connections to the systems data is read from and written to.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(AppServices), ServiceName)]
public sealed class ConnectionAppService : AppServiceBase
{
    /// <summary>The service's name, which <c>app.AppService.ServiceName</c> stores.</summary>
    public const string ServiceName = "Connection";

    /// <summary>Initializes a new instance of the <see cref="ConnectionAppService"/> class.</summary>
    public ConnectionAppService()
        : base(ServiceName)
    {
    }
}
