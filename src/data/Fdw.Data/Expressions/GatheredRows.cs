using Fdw.Data.Abstractions;

namespace Fdw.Data;

/// <summary>The gathered form of a join: see <see cref="IGatheredRows"/>. Each result column is the alias followed by what it holds.</summary>
public sealed class GatheredRows : IGatheredRows
{
    /// <inheritdoc />
    public required string Alias { get; init; }

    /// <inheritdoc />
    public IFilterNode? Filter { get; init; }

    /// <inheritdoc />
    public required string OrderField { get; init; }

    /// <inheritdoc />
    public required string TextField { get; init; }

    /// <inheritdoc />
    public string TextColumn => Alias + "Text";

    /// <inheritdoc />
    public string CountColumn => Alias + "Count";

    /// <inheritdoc />
    public string DistinctColumn => Alias + "Distinct";

    /// <inheritdoc />
    public string FirstColumn => Alias + "First";

    /// <inheritdoc />
    public string LastColumn => Alias + "Last";
}
