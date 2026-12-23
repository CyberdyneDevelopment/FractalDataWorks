using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.DataTests.Configuration;

/// <summary>The domain row of a data test suite: the fields a list of suites shows (FDW-9687).</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public partial class DataTestSuiteDomainConfiguration : DomainConfiguration
{
    /// <summary>Gets or sets who owns the suite.</summary>
    public string Owner { get; set; } = string.Empty;
}
