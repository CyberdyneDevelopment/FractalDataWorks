using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Schema;

/// <summary>Data that says who may see the record, not data about it: the tenant column. More than metadata, so asking for metadata never returns it.</summary>
/// <remarks>
/// Withheld from every read that names no columns of its own, whatever it includes, except one that states IncludePrivileged: the data gateway admits that
/// read only for a caller that holds the permission the gateway's PrivilegedReadPermission option names (FDW-8718). Filters on it still work, since a filter
/// needs no selecting. A record read without it and written back is refused by UpdateScope the way any withheld field is. Never shown to a person.
/// </remarks>
[TypeOption(typeof(DatumTypes), "Privileged")]
[ExcludeFromCodeCoverage]
public sealed class PrivilegedDatumType : DatumTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="PrivilegedDatumType"/> class.</summary>
    public PrivilegedDatumType()
        : base(
            name: "Privileged",
            description: "Data that says who may see the record: the tenant. Never returned for a request for metadata.",
            isKeyRole: false,
            isIndexable: true,
            isAggregatable: false,
            isOrderable: false,
            isGroupable: false,
            isPointInTime: false,
            isLowerDateBoundary: false,
            isUpperDateBoundary: false,
            isDisplayable: false,
            allowedOperators: EqualityOperators)
    {
    }

    /// <inheritdoc />
    /// <remarks>Only when the query includes privileged columns, which the data gateway admits for a permitted caller only.</remarks>
    public override bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys, bool includePrivileged) => includePrivileged;
}
