using Fdw.Services.Results;
using Xunit;

namespace Fdw.Services.Tests;

/// <summary>
/// Fixture that ensures ServicesResultCodes TypeCollection is fully initialized before any tests run.
/// </summary>
/// <remarks>
/// The assembly's own test options, commands and mappers are registered by <see cref="TestTypeOptionRegistration"/>, before any code of the assembly runs
/// (FDW-8208): registered here, they were refused once a scenario of the same assembly had read their collection first.
/// </remarks>
public sealed class ServicesTypeCollectionFixture
{
    public ServicesTypeCollectionFixture()
    {
        _ = ServicesResultCodes.All();
    }
}

/// <summary>
/// The collection the test classes that read or override the workspace and place declared defaults share. It runs alone, after the parallel
/// collections (FDW-7930): ServiceTypeDefaults.Override is process-wide, so no class outside it may read a default while one inside overrides it.
/// </summary>
[CollectionDefinition(nameof(ServicesTestCollection), DisableParallelization = true)]
public sealed class ServicesTestCollection : ICollectionFixture<ServicesTypeCollectionFixture>
{
}
