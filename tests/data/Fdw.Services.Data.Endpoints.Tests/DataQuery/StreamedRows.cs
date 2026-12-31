using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Moq;

namespace Fdw.Services.Data.Endpoints.Tests.DataQuery;

/// <summary>An open query over batches given in advance, which knows whether it was closed.</summary>
internal sealed class StreamedRows(params Func<Result<IReadOnlyList<Dictionary<string, object?>>>>[] batches) : IDataSetRowBatches
{
    public int TimesClosed { get; private set; }

    public bool Continues { get; init; }

    public static Func<Result<IReadOnlyList<Dictionary<string, object?>>>> Batch(params string[] names) =>
        () => Result<IReadOnlyList<Dictionary<string, object?>>>.Succeeded([.. names.Select(name => DataSetQueryTests.Row(("Name", name), ("SSN", "123-45-6789")))]);

    /// <summary>A gateway that streams these rows and answers every page with <paramref name="page"/>.</summary>
    public Mock<IDataGateway> Gateway(params string[] page)
    {
        var gateway = DataSetQueryTests.Gateway([.. page.Select(name => DataSetQueryTests.Row(("Name", name)))]);
        gateway.As<IDataSetStreamGateway>()
            .Setup(g => g.OpenRowBatches(It.IsAny<IDataCommand>(), It.IsAny<DataSetTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataSetRowBatches?>.Succeeded(this));
        return gateway;
    }

    public async IAsyncEnumerable<Result<IReadOnlyList<Dictionary<string, object?>>>> Batches([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var batch in batches)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return batch();
        }
    }

    public ValueTask DisposeAsync()
    {
        TimesClosed++;
        return ValueTask.CompletedTask;
    }
}
