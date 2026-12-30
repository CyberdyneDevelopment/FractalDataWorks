using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Apps;

/// <summary>Calculations.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(AppServices), ServiceName)]
public sealed class CalculationAppService : AppServiceBase
{
    /// <summary>The service's name, which <c>app.AppService.ServiceName</c> stores.</summary>
    public const string ServiceName = "Calculation";

    /// <summary>Initializes a new instance of the <see cref="CalculationAppService"/> class.</summary>
    public CalculationAppService()
        : base(ServiceName)
    {
    }
}
