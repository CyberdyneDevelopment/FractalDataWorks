using System.Threading;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Fdw.Workspace.Roslyn;

namespace Fdw.LogOwners;

/// <summary>
/// <c>Fdw.LogOwners &lt;set.slnx&gt; &lt;report.json&gt;</c>: makes the Log classes of a solution generic over the class that logs through them
/// (<see cref="LogOwnerRun"/>), writes the changed files and reports what is left to a person.
/// </summary>
/// <remarks>
/// With <c>--moved-packages</c> the solution restores packages whose own Log classes are generic already, so its calls of them do not compile until the run
/// has written their owners. What does not compile before the run is printed and does not stop it; what still does not compile after it is in the report.
/// </remarks>
public static class Program
{
    private const string MovedPackages = "--moved-packages";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>The entry point.</summary>
    /// <param name="args">The solution, the file for the report and, for a solution that was moved to newer packages, <c>--moved-packages</c>.</param>
    /// <returns>0 when the files were written; 1 when the set cannot be relied on, so nothing was; 2 when an argument is missing.</returns>
    public static async Task<int> Main(string[] args)
    {
        using var stop = new CancellationTokenSource();
        // Ctrl+C ends the work: the process is kept until what is under way has stopped.
        Console.CancelKeyPress += (_, pressed) =>
        {
            pressed.Cancel = true;
            stop.Cancel();
        };

        if (args is not [var target, var json, .. var mode] || mode is not ([] or [MovedPackages]))
        {
            await Console.Error.WriteLineAsync(("Fdw.LogOwners: give the solution, the file for the report and, after a move to newer packages, " + MovedPackages + ".").AsMemory(), stop.Token).ConfigureAwait(false);
            return 2;
        }

        Action<string> progress = line => Console.Error.WriteLine(DateTime.UtcNow.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " " + line);
        progress("loading " + target);
        var before = (await new RoslynWorkspaceFactory().CreateFromSolution(target, stop.Token).ConfigureAwait(false)).CurrentSolution;
        var refusals = await WorkspaceReadiness.Refusals(before.Projects, stop.Token).ConfigureAwait(false);
        if (!refusals.IsEmpty && mode is [MovedPackages])
        {
            progress(refusals.Length + " findings before the run: " + string.Join(" ## ", refusals));
        }
        else if (!refusals.IsEmpty)
        {
            await Console.Error.WriteLineAsync(("Fdw.LogOwners: the set cannot be relied on, so nothing is written. " + string.Join(" ## ", refusals)).AsMemory(), stop.Token).ConfigureAwait(false);
            return 1;
        }

        var result = await LogOwnerRun.Run(before, progress, stop.Token).ConfigureAwait(false);
        foreach (var id in result.Solution.GetChanges(before).GetProjectChanges().SelectMany(project => project.GetChangedDocuments()))
        {
            var document = result.Solution.GetDocument(id)!;
            var text = await document.GetTextAsync(stop.Token).ConfigureAwait(false);
            await File.WriteAllTextAsync(document.FilePath!, text.ToString(), text.Encoding!, stop.Token).ConfigureAwait(false);
        }

        await File.WriteAllTextAsync(json, JsonSerializer.Serialize(new { result.Loggers, result.Calls, result.Left, result.Errors }, JsonOptions), stop.Token).ConfigureAwait(false);
        progress(result.Left.Count + " places left to a person, " + result.Errors.Count + " errors in the changed solution");
        return 0;
    }
}
