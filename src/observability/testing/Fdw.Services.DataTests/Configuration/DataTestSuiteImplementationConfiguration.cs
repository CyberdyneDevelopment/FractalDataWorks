using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.DataTests.Configuration;

/// <summary>The configuration of one data test suite (FDW-9687).</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Testing", ServiceType = "DataTestSuite")]
public sealed partial class DataTestSuiteImplementationConfiguration : IDataTestSuiteImplementationConfiguration
{
    /// <inheritdoc />
    public string Domain { get; set; } = string.Empty;

    /// <inheritdoc />
    public string Implementation { get; set; } = string.Empty;

    /// <inheritdoc />
    public Guid Id { get; set; }

    /// <inheritdoc />
    public string Name { get; set; } = string.Empty;

    /// <inheritdoc />
    public string Owner { get; set; } = string.Empty;

    /// <inheritdoc />
    public string FeatureText { get; set; } = string.Empty;

    /// <inheritdoc />
    public string Language { get; set; } = string.Empty;

    /// <inheritdoc />
    public IList<DataTestSuiteTagConfiguration> Tags { get; set; } = [];

    /// <inheritdoc />
    public IList<DataTestCaseConfiguration> Cases { get; set; } = [];
}
