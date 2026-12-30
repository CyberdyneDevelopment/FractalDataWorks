using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.DataTests.Configuration;

/// <summary>A case of a data test suite: one scenario of its text, or one Examples row of an outline.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Testing")]
public sealed partial class DataTestCaseConfiguration : IGenericConfiguration
{
    /// <summary>Gets or sets the row's id.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Gets or sets the scenario's name; the rows of one outline share it.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets where the case comes in the text, from 0.</summary>
    public int Ordinal { get; set; }
}
