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

[CollectionDefinition(nameof(ServicesTestCollection))]
public sealed class ServicesTestCollection : ICollectionFixture<ServicesTypeCollectionFixture>
{
}
