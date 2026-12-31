using System;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.ValueSources;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Pipelines.Loads.ValueSources;

/// <summary>The next value of a sequence, numbering a batch in the order of the ordering columns (set-based loads only).</summary>
[TypeOption(typeof(ValueSourceFactories), "NextSequenceValue")]
public sealed class NextSequenceValueSourceFactory : ValueSourceFactoryBase
{
    /// <summary>Initializes a new instance of the <see cref="NextSequenceValueSourceFactory"/> class.</summary>
    public NextSequenceValueSourceFactory() : base("NextSequenceValue", suppliesRowValue: false)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(20025)]
    public override Result<ColumnValueSource> Create(PipelineLoadValueSourceConfiguration source, string owner, ILogger logger)
        => string.IsNullOrWhiteSpace(source.SequenceName)
            ? Failure.From(PipelineLoadLog<NextSequenceValueSourceFactory>.ValueSourceOptionMissing(logger.ForOwner<NextSequenceValueSourceFactory>(), owner, source.ColumnName, "a sequence name"))
            : Result<ColumnValueSource>.Succeeded(new NextSequenceValueSource(
                source.SequenceName, LoadColumns.SequenceOrder(source), source.SequenceSchema, source.SequenceDatabase));
}
