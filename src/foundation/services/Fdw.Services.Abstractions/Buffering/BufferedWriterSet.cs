using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Buffering;

/// <summary>The writers a scope's end drains (FDW-9639): each writer of the scope joins it when it is resolved.</summary>
public abstract class BufferedWriterSet
{
    private readonly List<IBufferedWriter> _writers = [];

    /// <summary>Gets how many writers the scope holds.</summary>
    public int Count
    {
        get
        {
            lock (_writers)
            {
                return _writers.Count;
            }
        }
    }

    /// <summary>Joins a writer of the scope.</summary>
    /// <param name="writer">The writer.</param>
    public void Join(IBufferedWriter writer)
    {
        lock (_writers)
        {
            _writers.Add(writer);
        }
    }

    /// <summary>Drains every writer of the scope, one after another, each within its own drain limit.</summary>
    /// <param name="cancellationToken">Ends every wait sooner.</param>
    /// <returns>How many calls were not written, over every writer.</returns>
    public async Task<int> Drain(CancellationToken cancellationToken = default)
    {
        IBufferedWriter[] writers;
        lock (_writers)
        {
            writers = [.. _writers];
        }

        var unwritten = 0;
        foreach (var writer in writers)
        {
            unwritten += await writer.Drain(cancellationToken).ConfigureAwait(false);
        }

        return unwritten;
    }
}
