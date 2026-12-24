using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>The calls a test host made to SQL Server, with their times (FDW-10512).</summary>
internal sealed class ServerCalls
{
    private const int Shown = 5;
    private const int ShownLength = 90;

    private readonly ConcurrentQueue<Call> _calls = new();

    /// <summary>Makes a call and keeps its time.</summary>
    /// <typeparam name="T">The type of the answer.</typeparam>
    /// <param name="name">The call.</param>
    /// <param name="call">Makes the call.</param>
    /// <returns>The answer.</returns>
    public async Task<T> Time<T>(string name, Func<Task<T>> call)
    {
        var made = new Call(name);
        _calls.Enqueue(made);
        try
        {
            return await call();
        }
        finally
        {
            made.End();
        }
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        var calls = _calls.ToArray();
        return $"{calls.Length} calls to SQL Server took {calls.Sum(call => call.Elapsed.TotalSeconds):F1}s; the longest: "
            + string.Join("; ", calls.OrderByDescending(call => call.Elapsed).Take(Shown));
    }

    private sealed class Call(string name)
    {
        private readonly Stopwatch _time = Stopwatch.StartNew();

        public TimeSpan Elapsed => _time.Elapsed;

        public void End() => _time.Stop();

        public override string ToString()
            => $"{Elapsed.TotalSeconds:F1}s{(_time.IsRunning ? " and still open" : string.Empty)} {(name.Length > ShownLength ? name[..ShownLength] : name).ReplaceLineEndings(" ")}";
    }
}
