using Xunit;

namespace Fdw.Services.Abstractions.Tests;

/// <summary>
/// FDW-7930: the test classes that call <c>ServiceTypeDefaults.Override</c> run in this collection, alone and after the parallel collections. The override
/// store is process-wide, so a class that overrides a declared default while another class reads it would hand that reader the override (r337).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ServicesAbstractionsDeclaredDefaultsCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "Fdw.Services.Abstractions.Tests declared defaults";
}
