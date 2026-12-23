using Fdw.Services.Connections.Abstractions;
using System.Runtime.CompilerServices;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using IDataField = Fdw.Data.Abstractions.IDataField;

namespace Fdw.Testing.DataTests.Xunit.Tests;

/// <summary>
/// The connection of this project's generated tests: the data set "Orders" with two rows, and the containers of Schema/configurationSchema.json with
/// rows that keep what their definitions promise, held in the test.
/// </summary>
public sealed class OrdersDataTestConnection : IDataTestConnection
{
    public Task<IGenericResult<DataTestRunContext>> Open(CancellationToken cancellationToken = default)
    {
        var dataSets = new Mock<IDataSetConfigurationProvider>();
        dataSets.Setup(provider => provider.Get("Orders", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataSetImplementationConfiguration>.Success(Mock.Of<IDataSetImplementationConfiguration>()));
        var gateway = new Mock<IDataGateway>();
        gateway.Setup(found => found.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<DataSetTarget>(), It.IsAny<CancellationToken>()))
            .Returns(() => Task.FromResult<IGenericResult<IRecordSource<DataRecord>>>(
                GenericResult<IRecordSource<DataRecord>>.Success(new Rows(["Id"], [[0], [1]]))));
        Holds(gateway, "Customer", ["RowId", "Id", "Region", "IsCurrent"],
            [1, Guid.Parse("0b000000-0000-0000-0000-000000000001"), null, true], [2, Guid.Parse("0b000000-0000-0000-0000-000000000002"), "west", true]);
        Holds(gateway, "CustomerNote", ["CustomerRowId"], [2], [null]);

        return Task.FromResult<IGenericResult<DataTestRunContext>>(
            GenericResult<DataTestRunContext>.Success(new DataTestRunContext(gateway.Object, dataSets.Object, Mock.Of<IConnectionConfigurationProvider>(), TimeProvider.System)));
    }

    private static void Holds(Mock<IDataGateway> gateway, string container, string[] fields, params object?[][] rows) =>
        gateway.Setup(found => found.OpenRecordSource(
                It.IsAny<IDataCommand>(), new DataStoreTarget("Shop", "dbo", container), It.IsAny<CancellationToken>()))
            .Returns(() => Task.FromResult<IGenericResult<IRecordSource<DataRecord>>>(
                GenericResult<IRecordSource<DataRecord>>.Success(new Rows(fields, rows))));

    private sealed class Rows(string[] fields, object?[][] rows) : IRecordSource<DataRecord>
    {
        public RecordSchema Schema { get; } = new([.. fields.Select(name => Mock.Of<IDataField>(field => field.Name == name))]);

        public IEnumerable<IGenericResult<DataRecord>> Read() =>
            rows.Select(row => GenericResult<DataRecord>.Success(new DataRecord(Schema, row)));

        public async IAsyncEnumerable<IGenericResult<DataRecord>> Read([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var record in Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return record;
                await Task.Yield();
            }
        }

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
