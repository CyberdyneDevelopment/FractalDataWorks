using Fdw.Services.Abstractions;
using Fdw.Services.DataTests.Configuration;

namespace Fdw.Services.DataTests;

/// <summary>Reads and writes the implementation rows of data test suites.</summary>
public interface IDataTestSuiteImplementationConfigurationProvider
    : IImplementationConfigurationProvider<IDataTestSuiteImplementationConfiguration>
{
}
