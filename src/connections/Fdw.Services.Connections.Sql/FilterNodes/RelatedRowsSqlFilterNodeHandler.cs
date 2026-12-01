using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;

namespace Fdw.Services.Connections.Sql.FilterNodes;

/// <summary>A related rows condition: an existence test over another container.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(SqlFilterNodeHandlers), "RelatedRows")]
public sealed class RelatedRowsSqlFilterNodeHandler : SqlFilterNodeHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="RelatedRowsSqlFilterNodeHandler"/> class.</summary>
    public RelatedRowsSqlFilterNodeHandler()
        : base("RelatedRows")
    {
    }

    /// <inheritdoc/>
    public override string Build(IFilterNode node, SqlBuildContext context) =>
        node is IRelatedRowsFilter related
            ? SqlWhereBuilder.BuildRelatedRows(related, context)
            : throw new InvalidOperationException($"Unknown filter node type: {node.GetType().Name}");
}
