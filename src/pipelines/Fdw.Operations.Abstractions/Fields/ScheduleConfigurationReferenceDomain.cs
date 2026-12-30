using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>A schedule, by its Id.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationReferenceDomains), "Schedule")]
public sealed class ScheduleConfigurationReferenceDomain : ConfigurationReferenceDomainBase
{
    /// <summary>Initializes a new instance of the <see cref="ScheduleConfigurationReferenceDomain"/> class.</summary>
    public ScheduleConfigurationReferenceDomain()
        : base("Schedule", "A schedule, by its Id.", "/schedules")
    {
    }
}
