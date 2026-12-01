namespace Fdw.Data.Abstractions;

/// <summary>
/// States that a join does not join a container's rows as they are, but the rows of it that meet a filter gathered into one row for each value of the join's key.
/// </summary>
/// <remarks>
/// The gathered row holds the key fields, the text field of the gathered rows put together in the order of the order field with nothing between them, and four numbers that
/// let a reader check the rows are the ones it expects: how many rows were gathered, how many distinct order values they hold, and the first and last order value. A row of
/// the queried container joins at most one gathered row, so a query pages and counts its own rows. A gathered join is a left join or an inner join over the key fields.
/// </remarks>
public interface IGatheredRows
{
    /// <summary>Gets the name the gathered rows are joined under.</summary>
    string Alias { get; }

    /// <summary>Gets the filter the gathered rows meet, over the target container's fields, or <see langword="null"/> when every row is gathered.</summary>
    IFilterNode? Filter { get; }

    /// <summary>Gets the target field the rows are put in order by; it holds whole numbers.</summary>
    string OrderField { get; }

    /// <summary>Gets the target field whose values are put together.</summary>
    string TextField { get; }

    /// <summary>Gets the result column that holds the text put together.</summary>
    string TextColumn { get; }

    /// <summary>Gets the result column that holds how many rows were gathered.</summary>
    string CountColumn { get; }

    /// <summary>Gets the result column that holds how many distinct order values the gathered rows hold.</summary>
    string DistinctColumn { get; }

    /// <summary>Gets the result column that holds the lowest order value.</summary>
    string FirstColumn { get; }

    /// <summary>Gets the result column that holds the highest order value.</summary>
    string LastColumn { get; }
}
