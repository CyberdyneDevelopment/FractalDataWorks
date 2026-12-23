using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Apps;

/// <summary>Schedules, and what they start.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(AppServices), ServiceName)]
public sealed class ScheduleAppService : AppServiceBase
{
    /// <summary>The service's name, which <c>app.AppService.ServiceName</c> stores.</summary>
    public const string ServiceName = "Schedule";

    /// <summary>Initializes a new instance of the <see cref="ScheduleAppService"/> class.</summary>
    public ScheduleAppService()
        : base(ServiceName)
    {
    }
}
