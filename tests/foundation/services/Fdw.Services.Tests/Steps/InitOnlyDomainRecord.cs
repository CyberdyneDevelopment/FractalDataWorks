using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Tests.Steps;

/// <summary>A domain record with an init-only property, which a page of the domain cannot copy (InitOnlyAtStart.feature, FDW-8590).</summary>
[GenerateMapper]
public sealed class InitOnlyDomainRecord : DomainConfiguration
{
    /// <summary>Gets the init-only property.</summary>
    public string Label { get; init; } = string.Empty;
}
