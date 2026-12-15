using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Tests.Steps;

/// <summary>A domain record that lists one field beyond the four every domain has, with a setter (InitOnlyAtStart.feature, FDW-8590).</summary>
[GenerateMapper]
public sealed class InitOnlyListDomainRecord : DomainConfiguration
{
    /// <summary>Gets or sets the listed field.</summary>
    public string Tier { get; set; } = string.Empty;
}
