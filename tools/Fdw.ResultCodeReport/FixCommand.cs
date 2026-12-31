using System.Threading;
using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Fdw.Workspace.Roslyn;

namespace Fdw.ResultCodeReport;

/// <summary>
/// <c>Fdw.ResultCodeReport fix --target &lt;slnx|csproj&gt; --include &lt;folder&gt;... --rules FDW066 [FDW065] --contract-members write|print
/// --parallel &lt;n&gt; --json &lt;file&gt;</c>: FDW's own runner of the result-code fix over a whole solution (FDW-5794).
/// </summary>
/// <remarks>
/// Why not dotnet format: its diagnostic pass walks every project reference of every project without a memo, and over the framework's
/// solution it did not finish in half an hour. Every argument is required; the exit code and the reason of a stop are on
/// <see cref="FixOutcome"/>. The text goes to the console and the same report to the JSON file.
/// </remarks>
public static class FixCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>Runs the command.</summary>
    /// <param name="args">The arguments after the word fix.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>The exit code.</returns>
    public static async Task<int> Run(string[] args, CancellationToken cancellationToken = default)
    {
        var (arguments, refusal) = FixArguments.Parse(args);
        if (arguments is null)
        {
            await Console.Error.WriteLineAsync(("Fdw.ResultCodeReport fix: " + refusal).AsMemory(), cancellationToken).ConfigureAwait(false);
            return 2;
        }

        Action<string> progress = line => Console.Error.WriteLine(DateTime.UtcNow.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + " " + line);
        progress("loading " + arguments.Target);
        var workspace = await new RoslynWorkspaceFactory().CreateFromSolution(arguments.Target, cancellationToken).ConfigureAwait(false);
        var outcome = await FixRun.Run(workspace.CurrentSolution, arguments, progress, cancellationToken).ConfigureAwait(false);
        if (outcome.Refusal is { } stopped)
        {
            await Console.Error.WriteLineAsync(("Fdw.ResultCodeReport fix: " + stopped).AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        if (outcome.Report is { } report)
        {
            await Console.Out.WriteAsync(FixReportText.Text(report).AsMemory(), cancellationToken).ConfigureAwait(false);
            await File.WriteAllTextAsync(arguments.Json, JsonSerializer.Serialize(report, JsonOptions), cancellationToken).ConfigureAwait(false);
            await WriteDomainTables(report, arguments.Json, cancellationToken).ConfigureAwait(false);
        }

        return outcome.ExitCode;
    }

    // Why a folder beside the JSON: a consultant is pointed at one file of the run directory per domain folder, the contract types of that
    // domain only.
    private static async Task WriteDomainTables(FixReport report, string json, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(Path.GetFullPath(Path.Combine(json, "..")), "domains");
        Directory.CreateDirectory(folder);
        foreach (var (domain, text) in FixDomainTables.Files(report))
        {
            await File.WriteAllTextAsync(Path.Combine(folder, domain + ".txt"), text, cancellationToken).ConfigureAwait(false);
        }
    }
}
