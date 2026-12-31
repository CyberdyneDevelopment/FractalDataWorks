using System.Threading;
using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Fdw.Workspace.Roslyn;

namespace Fdw.ResultCodeReport;

/// <summary>
/// <c>Fdw.ResultCodeReport fix refresh --moves &lt;moves.json&gt; --target &lt;slnx|csproj&gt; --include &lt;folder&gt;... --parallel &lt;n&gt; --json &lt;file&gt; --patch &lt;file&gt;</c>:
/// after messages and named result codes are renumbered, brings up to date the exact lists the fix wrote that name an old number (FDW-6097).
/// </summary>
/// <remarks>
/// Every argument is required; the exit code and the reason of a stop are on <see cref="RefreshOutcome"/>. The text goes to the console, the report
/// to the JSON file and the lines the run changes (or would have changed, when it refuses) to the patch. The moves file is made by
/// <c>public/tools/analyzers/moves_from_table.py</c>. The rule a member is held against is <see cref="RefreshReportText.Rule"/>.
/// </remarks>
public static class RefreshCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>Runs the command.</summary>
    /// <param name="args">The arguments after the words fix refresh.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>The exit code.</returns>
    public static async Task<int> Run(string[] args, CancellationToken cancellationToken = default)
    {
        var (arguments, refusal) = RefreshArguments.Parse(args);
        if (arguments is null)
        {
            await Console.Error.WriteLineAsync(("Fdw.ResultCodeReport fix refresh: " + refusal + Environment.NewLine + Usage).AsMemory(), cancellationToken).ConfigureAwait(false);
            return 2;
        }

        var (moves, moveRefusal) = MovesFile.Parse(await File.ReadAllTextAsync(arguments.Moves, cancellationToken).ConfigureAwait(false));
        if (moves is null)
        {
            await Console.Error.WriteLineAsync(("Fdw.ResultCodeReport fix refresh: " + moveRefusal).AsMemory(), cancellationToken).ConfigureAwait(false);
            return 2;
        }

        Action<string> progress = line => Console.Error.WriteLine(DateTime.UtcNow.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + " " + line);
        progress("loading " + arguments.Target);
        var workspace = await new RoslynWorkspaceFactory().CreateFromSolution(arguments.Target, cancellationToken).ConfigureAwait(false);
        var outcome = await RefreshRun.Run(workspace.CurrentSolution, arguments, moves, progress, cancellationToken).ConfigureAwait(false);
        if (outcome.Refusal is { } stopped)
        {
            await Console.Error.WriteLineAsync(("Fdw.ResultCodeReport fix refresh: " + stopped).AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        if (outcome.Report is { } report)
        {
            await Console.Out.WriteAsync(RefreshReportText.Text(report).AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        await WriteOutputs(outcome, arguments, cancellationToken).ConfigureAwait(false);
        return outcome.ExitCode;
    }

    /// <summary>Writes the JSON report and the patch of a run that got as far as the refresh, whether it refused or not.</summary>
    /// <param name="outcome">How the run ended.</param>
    /// <param name="arguments">The arguments, which say where the files go.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>A task that ends when both are written.</returns>
    public static async Task WriteOutputs(RefreshOutcome outcome, RefreshArguments arguments, CancellationToken cancellationToken = default)
    {
        if (outcome.Report is not { } report || outcome.Patch is not { } patch)
        {
            return;
        }

        foreach (var path in new[] { arguments.Json, arguments.Patch })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        }

        await File.WriteAllTextAsync(arguments.Json, JsonSerializer.Serialize(report, JsonOptions), cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(arguments.Patch, patch, cancellationToken).ConfigureAwait(false);
    }

    private static string Usage =>
        "usage: Fdw.ResultCodeReport fix refresh --moves <moves.json> --target <set.slnx|project.csproj> --include <folder> [<folder> ...] --parallel <n> --json <report.json> --patch <refresh.patch>" +
        Environment.NewLine + RefreshReportText.Rule;
}
