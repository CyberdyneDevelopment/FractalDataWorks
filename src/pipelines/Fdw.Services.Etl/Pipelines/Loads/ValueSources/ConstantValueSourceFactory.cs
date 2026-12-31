using System;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.ValueSources;
using Fdw.Data.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Pipelines.Loads.ValueSources;

/// <summary>A constant, stored as text with the type that reads it.</summary>
[TypeOption(typeof(ValueSourceFactories), "Constant")]
public sealed class ConstantValueSourceFactory : ValueSourceFactoryBase
{
    /// <summary>Initializes a new instance of the <see cref="ConstantValueSourceFactory"/> class.</summary>
    public ConstantValueSourceFactory() : base("Constant", suppliesRowValue: true)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(20025, 20211)]
    public override Result<ColumnValueSource> Create(PipelineLoadValueSourceConfiguration source, string owner, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(source.ConstantDataType) || source.ConstantValue is null)
        {
            return Failure.From(PipelineLoadLog<ConstantValueSourceFactory>.ValueSourceOptionMissing(logger.ForOwner<ConstantValueSourceFactory>(), owner, source.ColumnName, "a constant value and the type that reads it"));
        }

        var type = DataTypes.ByName(source.ConstantDataType);
        object? value = null;
        if (ReferenceEquals(type, DataTypes.NotFound) || !type.Reads(source.ConstantValue, out value))
        {
            return Failure.From(PipelineRunLog<ConstantValueSourceFactory>.ConstantUnreadable(logger.ForOwner<ConstantValueSourceFactory>(), owner, source.ColumnName, source.ConstantDataType));
        }

        return Result<ColumnValueSource>.Succeeded(new ConstantValueSource(value));
    }

    /// <inheritdoc/>
    public override Func<object?> RowValueProducer(ColumnValueSource source, DateTimeOffset now) => () => ((ConstantValueSource)source).Value;
}
