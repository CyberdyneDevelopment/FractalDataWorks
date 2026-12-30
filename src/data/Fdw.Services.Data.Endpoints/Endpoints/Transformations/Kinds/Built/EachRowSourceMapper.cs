using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.Sets;
using Fdw.Services.Data.Clients.Models;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>The Each rows source: one row per row of a table, optionally the ones a condition keeps.</summary>
[TypeOption(typeof(RowSourceMappers), "Each", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EachRowSourceMapper : RowSourceMapperBase
{
    /// <summary>Initializes a new instance of the <see cref="EachRowSourceMapper"/> class.</summary>
    public EachRowSourceMapper()
        : base("Each")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21572, 91010)]
    [ReturnsResultCodeRange(21553, 21555)]
    public override Result<RowSourceDefinition> Map(string output, RowSourcePayload rows, int maxDepth, ILogger logger)
    {
        if (rows.Table is not { } table)
        {
            return NotStated(output, rows.Kind, logger.ForOwner<EachRowSourceMapper>());
        }

        if (rows.Count is not null || rows.IndexColumn is not null || rows.By is { Count: > 0 })
        {
            return Refused(output, "an Each source takes a table and optionally a where condition, not count, indexColumn or by", logger.ForOwner<EachRowSourceMapper>());
        }

        if (rows.Where is null)
        {
            return Result<RowSourceDefinition>.Succeeded(new EachRowSource(table, null));
        }

        var where = BuiltFormulaMapper.ToNode(string.Concat(output, "/where"), rows.Where, maxDepth, logger.ForOwner<TransformationKindContext>());
        return !where.HasSucceeded(out var whereValue) ? where.PassUp<RowSourceDefinition>() : Result<RowSourceDefinition>.Succeeded(new EachRowSource(table, whereValue!));
    }
}
