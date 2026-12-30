using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.DataTests.Configuration;
using Fdw.Testing.DataTests.Abstractions;

namespace Fdw.Services.DataTests;

/// <summary>Reads and writes data test suites (FDW-9687).</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDataTestSuiteConfigurationProvider
    : IDomainConfigurationProvider<IDataTestSuiteImplementationConfiguration>,
      IDomainRecordProvider<DataTestSuiteDomainConfiguration>
{
    /// <summary>Saves a suite under its name, with the cases made from its text, and says which steps no keyword reads.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="cancellationToken">A token to cancel the save.</param>
    /// <returns>The steps no keyword reads, each with why; the suite is kept with them. A failure when nothing was saved.</returns>
    Task<Result<IReadOnlyList<DataTestUndefinedStep>>> SaveSuite(
        IDataTestSuiteImplementationConfiguration suite, CancellationToken cancellationToken = default);
}
