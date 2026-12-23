namespace Fdw.Commands.Data.Abstractions;

/// <summary>
/// A write that can require an index seek on its filter's key (FDW-10448).
/// </summary>
/// <remarks>
/// A write that scans locks rows it does not change, so two transactions that write different rows can deadlock. A connection kind with no such
/// hint runs the write without it.
/// </remarks>
public interface IRowSeekCommand : IDataCommand
{
    /// <summary>
    /// Gets a value indicating whether the write finds its rows by an index seek on its filter's key and never by a scan. The table then requires an
    /// index that leads with the key and is not filtered on a true/false column.
    /// </summary>
    bool SeeksRows { get; }
}
