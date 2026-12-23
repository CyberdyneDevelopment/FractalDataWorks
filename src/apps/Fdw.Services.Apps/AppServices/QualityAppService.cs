using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Apps;

/// <summary>Data quality: the rules, the glossary and the annotations of the data catalog.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(AppServices), ServiceName)]
public sealed class QualityAppService : AppServiceBase
{
    /// <summary>The service's name, which <c>app.AppService.ServiceName</c> stores.</summary>
    public const string ServiceName = "Quality";

    /// <summary>Initializes a new instance of the <see cref="QualityAppService"/> class.</summary>
    public QualityAppService()
        : base(ServiceName)
    {
    }
}
