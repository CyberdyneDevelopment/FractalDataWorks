using System.Threading;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Fdw.Workspace.Roslyn;

namespace Fdw.ResultCodeReport;

/// <summary>
/// Reports, from symbols, the interface and abstract members a run of the result-code fix left on a closed set (FDW-5777).
/// </summary>
/// <remarks>
/// <para>
/// <c>Fdw.ResultCodeReport --solution &lt;set.slnx&gt; --json &lt;report.json&gt;</c>; with the word <c>fix</c> first the tool applies the result-code
/// fix over a whole solution instead (<see cref="FixCommand"/>). Both arguments are required; a missing one stops the
/// run and names it. With the words <c>fix refresh</c> it brings the exact lists the fix wrote up to date after a renumbering instead
/// (<see cref="RefreshCommand"/>). The set is opened with the repository's own loader, in the configuration MSBuild opens it in, Debug, which is
/// what dotnet format loads. A set that does not compile or whose generator failed is not reported on: the project and the first
/// errors are named and the exit code is 1. The tool reads the set and writes only the JSON file.
/// </para>
/// </remarks>
public static class Program
{
    private const string SolutionArgument = "--solution";

    private const string JsonArgument = "--json";

    /// <summary>The entry point.</summary>
    /// <param name="args">The arguments.</param>
    /// <returns>0 when the report was made; 1 when the set cannot be relied on; 2 when an argument is missing.</returns>
    public static async Task<int> Main(string[] args)
    {
        using var stop = new CancellationTokenSource();
        // Ctrl+C ends the work: the process is kept until what is under way has stopped.
        Console.CancelKeyPress += (_, pressed) =>
        {
            pressed.Cancel = true;
            stop.Cancel();
        };

        if (args.Length > 1 && string.Equals(args[0], "fix", StringComparison.Ordinal) && string.Equals(args[1], "refresh", StringComparison.Ordinal))
        {
            return await RefreshCommand.Run(args[2..], stop.Token).ConfigureAwait(false);
        }

        if (args.Length > 0 && string.Equals(args[0], "fix", StringComparison.Ordinal))
        {
            return await FixCommand.Run(args[1..], stop.Token).ConfigureAwait(false);
        }

        var given = Read(args);
        foreach (var required in new[] { SolutionArgument, JsonArgument })
        {
            if (!given.ContainsKey(required))
            {
                await Console.Error.WriteLineAsync(("Fdw.ResultCodeReport: the argument " + required + " is required.").AsMemory(), stop.Token).ConfigureAwait(false);
                return 2;
            }
        }

        var workspace = await new RoslynWorkspaceFactory().CreateFromSolution(given[SolutionArgument], stop.Token).ConfigureAwait(false);
        var refusals = await WorkspaceReadiness.Refusals(workspace.CurrentSolution.Projects, stop.Token).ConfigureAwait(false);
        if (!refusals.IsEmpty)
        {
            await Console.Error.WriteLineAsync(("Fdw.ResultCodeReport: the set cannot be relied on, so nothing is reported. " + string.Join(" ## ", refusals)).AsMemory(), stop.Token).ConfigureAwait(false);
            return 1;
        }

        var rows = await ResultCodeReportBuilder.Build(workspace.CurrentSolution, stop.Token).ConfigureAwait(false);
        await Console.Out.WriteAsync(ReportText.Table(rows).AsMemory(), stop.Token).ConfigureAwait(false);
        await File.WriteAllTextAsync(given[JsonArgument], ReportText.Json(rows), stop.Token).ConfigureAwait(false);
        return 0;
    }

    private static Dictionary<string, string> Read(string[] args)
    {
        var given = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index + 1 < args.Length; index += 2)
        {
            given[args[index]] = args[index + 1];
        }

        return given;
    }
}
