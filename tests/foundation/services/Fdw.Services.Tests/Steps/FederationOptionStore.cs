using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// The real Federated and Graph data set implementation providers over <see cref="FederationOptionGateway"/>, driven through the calls the data set
/// domain provider makes of them: attached to the domain container, then saving a record under its domain row in a unit of work, and reading it back
/// with its children.
/// </summary>
internal sealed class FederationOptionStore
{
    /// <summary>The table ConfigurationDb keeps a data set's federation options in (data.DataSetFederationOption, FDW-6901).</summary>
    internal const string OptionContainer = "DataSetFederationOption";

    private readonly FederationOptionGateway _gateway;
    private readonly IDataContainer _domain;
    private readonly IConfigurationWriteParticipant<IDataSetImplementationConfiguration> _federated;
    private readonly IConfigurationWriteParticipant<IDataSetImplementationConfiguration> _graph;

    internal FederationOptionStore()
    {
        var store = FederationOptionTree.Build(typeof(FederatedDataSetConfiguration), typeof(GraphDataSetConfiguration));
        _gateway = new FederationOptionGateway(store);
        _domain = store.Path(FederationOptionTree.PathName).ShouldHaveSucceeded()!.Container(FederationOptionTree.DomainContainer).ShouldHaveSucceeded()!;

        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(provider => provider.KeyChunkSize).Returns(100);
        gateways.Setup(provider => provider.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(_gateway));

        _federated = Attached(new FederatedDataSetConfigurationProvider(
            NullLogger<FederatedDataSetConfigurationProvider>.Instance, gateways.Object,
            FederationOptionTree.StoreName, FederationOptionTree.PathName, nameof(FederatedDataSetConfiguration)));
        _graph = Attached(new GraphDataSetConfigurationProvider(
            NullLogger<GraphDataSetConfigurationProvider>.Instance, gateways.Object,
            FederationOptionTree.StoreName, FederationOptionTree.PathName, nameof(GraphDataSetConfiguration)));
    }

    /// <summary>Saves a data set under its domain row, made on its first save, in one unit of work committed when the save succeeds.</summary>
    /// <param name="record">The Federated or Graph data set.</param>
    /// <param name="cancellationToken">A token to cancel the save.</param>
    /// <returns>The save's result.</returns>
    internal async Task<Result> Save(IDataSetImplementationConfiguration record, CancellationToken cancellationToken)
    {
        var begun = await ConfigurationWriteScope.Begin(_gateway, FederationOptionTree.StoreName, NullLogger<FederationOptionStore>.Instance, cancellationToken).ConfigureAwait(false);
        if (!begun.HasSucceeded(out var begunUnit))
            return begun.WithoutValue();

        await using var unit = begunUnit!;
        var saved = await ProviderOf(record).Save(record, _domain, DomainRow(record), unit, cancellationToken).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            await unit.Rollback(cancellationToken).ConfigureAwait(false);
            return saved.WithoutValue();
        }

        return await unit.Commit(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads a saved data set back whole, its children included.</summary>
    /// <param name="record">The data set saved before, which says which provider reads it and its Id.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The read's result.</returns>
    internal Task<Result<IDataSetImplementationConfiguration>> Read(IDataSetImplementationConfiguration record, CancellationToken cancellationToken)
        => ProviderOf(record).Get(record.Id, ConfigurationLevels.WholeAggregate, cancellationToken);

    /// <summary>The current federation option rows, each with the option it states and the RowId of the data set row it hangs from.</summary>
    /// <param name="record">The data set whose kind gives the column the rows hang from.</param>
    /// <returns>The rows.</returns>
    internal IReadOnlyList<(string Option, string Value, object? Owner)> CurrentOptions(IDataSetImplementationConfiguration record)
        => [.. _gateway.Current(OptionContainer).Select(row => (
            (string)row[nameof(DataSetFederationOptionConfiguration.OptionName)]!,
            (string)row[nameof(DataSetFederationOptionConfiguration.OptionValue)]!,
            row.GetValueOrDefault(record.GetType().Name + FederationOptionTree.RowIdColumn)))];

    /// <summary>The RowId of the data set's current implementation row.</summary>
    /// <param name="record">The data set.</param>
    /// <returns>The RowId.</returns>
    internal object? CurrentRowId(IDataSetImplementationConfiguration record)
        => _gateway.Current(record.GetType().Name)
            .Single(row => Equals(row[FederationOptionTree.IdColumn], record.Id))[FederationOptionTree.RowIdColumn];

    private static IConfigurationWriteParticipant<IDataSetImplementationConfiguration> Attached(
        IConfigurationWriteParticipant<IDataSetImplementationConfiguration> provider)
    {
        provider.AttachDomain(FederationOptionTree.DomainContainer);
        return provider;
    }

    private IConfigurationWriteParticipant<IDataSetImplementationConfiguration> ProviderOf(IDataSetImplementationConfiguration record) => record switch
    {
        FederatedDataSetConfiguration => _federated,
        GraphDataSetConfiguration => _graph,
        _ => throw new ArgumentException($"FederationOptions.feature saves Federated and Graph data sets, not '{record.GetType().Name}'.", nameof(record)),
    };

    // The data set's domain row, as the domain provider has written it before the implementation is saved: its RowId and its durable Id.
    private Dictionary<string, object?> DomainRow(IDataSetImplementationConfiguration record)
    {
        // A second save of the same data set hangs from the row its first save made.
        if (_gateway.Current(FederationOptionTree.DomainContainer).SingleOrDefault(held => Equals(held[FederationOptionTree.IdColumn], record.Id)) is not { } row)
        {
            row = _gateway.Hold(FederationOptionTree.DomainContainer, new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [FederationOptionTree.IdColumn] = record.Id,
                [nameof(record.Name)] = record.Name,
            });
        }

        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [FederationOptionTree.RowIdColumn] = row[FederationOptionTree.RowIdColumn],
            [FederationOptionTree.IdColumn] = record.Id,
        };
    }
}
