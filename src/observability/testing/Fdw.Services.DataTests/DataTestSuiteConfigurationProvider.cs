using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.DataTests.Configuration;
using Fdw.Services.DataTests.Logging;
using Fdw.Testing.DataTests.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.DataTests;

/// <summary>Supplies data test suite configuration, and makes a suite's cases from its text on every write (FDW-9687).</summary>
public sealed class DataTestSuiteConfigurationProvider
    : DomainConfigurationProviderBase<IDataTestSuiteImplementationConfiguration, DataTestSuiteDomainConfiguration>,
      IDataTestSuiteConfigurationProvider,
      IConfigurationWritePreparer<IDataTestSuiteImplementationConfiguration>,
      IConfigurationWriteObserver<IDataTestSuiteImplementationConfiguration>,
      IConfigurationTableCarriesTenant
{
    /// <summary>The domain and implementation name of a data test suite.</summary>
    public const string SuiteName = "DataTestSuite";

    private readonly ILogger<DataTestSuiteConfigurationProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataTestSuiteConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    public DataTestSuiteConfigurationProvider(
        ILogger<DataTestSuiteConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _logger = logger ?? NullLogger<DataTestSuiteConfigurationProvider>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<DataTestUndefinedStep>>> SaveSuite(
        IDataTestSuiteImplementationConfiguration suite, CancellationToken cancellationToken = default)
    {
        var read = DataTestSuiteText.Read(suite, _logger);
        if (!read.HasSucceeded(out var readValue))
            return read.PassUp<IReadOnlyList<DataTestUndefinedStep>>();

        var saved = await Save(suite, SuiteName, SuiteName, suite.Name, cancellationToken).ConfigureAwait(false);
        return !saved.IsSuccess
            ? saved.PassUp<IReadOnlyList<DataTestUndefinedStep>>()
            : Result<IReadOnlyList<DataTestUndefinedStep>>.Succeeded(
                [
                    .. readValue!.Pickles.SelectMany(pickle => pickle.Steps.Where(step => step.IsUndefined).Select(
                        step => new DataTestUndefinedStep(pickle.Name, step.Line, step.PickleStep.Text, step.Reason?.Message ?? string.Empty))),
                ]);
    }

    /// <summary>Makes the suite's cases from its text before the write's unit opens.</summary>
    /// <param name="record">The suite about to be written.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success once the cases are set; otherwise why the text cannot be read, and nothing is written.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Task<Result> Prepare(IDataTestSuiteImplementationConfiguration record, CancellationToken cancellationToken = default)
    {
        var read = DataTestSuiteText.Read(record, _logger);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } document)
            return Task.FromResult(read.PassUp());

        record.Cases = DataTestSuiteText.Cases(document);
        return Task.FromResult(Result.Succeeded());
    }

    /// <summary>Refuses a write whose cases are not those of its text: a write into a caller's own unit runs no preparer.</summary>
    /// <param name="record">The suite written.</param>
    /// <param name="unit">The unit of the write.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or the refusal that rolls the write back.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Task<Result> Written(
        IDataTestSuiteImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var read = DataTestSuiteText.Read(record, _logger);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } document)
            return Task.FromResult(read.PassUp());

        var made = DataTestSuiteText.Cases(document).Select(c => (c.Name, c.Ordinal));
        return Task.FromResult(record.Cases.Select(c => (c.Name, c.Ordinal)).SequenceEqual(made)
            ? Result.Succeeded()
            : Failure.From(DataTestSuiteLog<DataTestSuiteConfigurationProvider>.CasesNotOfText(_logger, record.Name)));
    }
}
