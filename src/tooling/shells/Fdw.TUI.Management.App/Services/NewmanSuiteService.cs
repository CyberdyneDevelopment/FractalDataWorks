using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.TUI.Management.Services;

/// <summary>
/// Drives the generated Newman suite on disk.
/// </summary>
/// <remarks>
/// The suite ships beside the API it covers, not beside this tool, because it is generated
/// from that API's OpenAPI document and versions with it. This service therefore locates it
/// rather than owning it: FDW_NEWMAN_DIR names it outright, and the fallback is the
/// conventional path next to a sibling reference-api checkout.
///
/// Nothing here invents a value. A missing directory, a missing collection and a missing
/// credential are three different failures and each says which it is, because "it did not
/// work" costs an operator the same hour every time.
/// </remarks>
public sealed class NewmanSuiteService : INewmanSuiteService
{
    private readonly ILogger<NewmanSuiteService> logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="NewmanSuiteService"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public NewmanSuiteService(ILogger<NewmanSuiteService>? logger)
    {
        this.logger = logger ?? NullLogger<NewmanSuiteService>.Instance;
    }

    private static string SuiteDirectory
    {
        get
        {
            var declared = Environment.GetEnvironmentVariable("FDW_NEWMAN_DIR");
            if (!string.IsNullOrWhiteSpace(declared))
            {
                return declared;
            }

            // The conventional location: a reference-api checkout beside the workspace root.
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, "projects", "cyberdynedevelopment", "reference-api", "public", "newman");
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodes(30001, 60001, 90001)]
    public Task<Result<IReadOnlyList<NewmanFolder>>> GetFolders(CancellationToken cancellationToken = default)
    {
        var dir = SuiteDirectory;
        NewmanSuiteLog<NewmanSuiteService>.SuiteDirectoryResolved(logger, dir);

        if (!Directory.Exists(dir))
        {
            return Task.FromResult<Result<IReadOnlyList<NewmanFolder>>>(Failure.From(NewmanSuiteLog<NewmanSuiteService>.SuiteDirectoryMissing(logger, dir)));
        }

        var collection = Path.Combine(dir, "collection.json");
        if (!File.Exists(collection))
        {
            return Task.FromResult<Result<IReadOnlyList<NewmanFolder>>>(Failure.From(NewmanSuiteLog<NewmanSuiteService>.CollectionMissing(logger, collection)));
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(collection));
            var folders = new List<NewmanFolder>();
            if (doc.RootElement.TryGetProperty("item", out var items))
            {
                foreach (var folder in items.EnumerateArray())
                {
                    var name = folder.TryGetProperty("name", out var n) ? n.GetString() : null;
                    var count = folder.TryGetProperty("item", out var inner) ? inner.GetArrayLength() : 0;
                    if (!string.IsNullOrEmpty(name))
                    {
                        folders.Add(new NewmanFolder(name, count));
                    }
                }
            }

            var total = 0;
            foreach (var f in folders)
            {
                total += f.RequestCount;
            }

            NewmanSuiteLog<NewmanSuiteService>.CollectionRead(logger, folders.Count, total);
            return Task.FromResult(Result<IReadOnlyList<NewmanFolder>>.Succeeded(folders));
        }
        catch (JsonException ex)
        {
            return Task.FromResult<Result<IReadOnlyList<NewmanFolder>>>(Failure.From(NewmanSuiteLog<NewmanSuiteService>.CollectionUnreadable(logger, collection, ex.Message)));
        }
        catch (IOException ex)
        {
            return Task.FromResult<Result<IReadOnlyList<NewmanFolder>>>(Failure.From(NewmanSuiteLog<NewmanSuiteService>.CollectionUnreadable(logger, collection, ex.Message)));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodes(90002)]
    [ReturnsResultCodeRange(60001, 60002)]
    public async Task<Result<NewmanRun>> Run(string? folder, CancellationToken cancellationToken = default)
    {
        var dir = SuiteDirectory;
        if (!Directory.Exists(dir))
        {
            return Failure.From(NewmanSuiteLog<NewmanSuiteService>.SuiteDirectoryMissing(logger, dir));
        }

        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FDW_TEST_PASSWORD")))
        {
            return Failure.From(NewmanSuiteLog<NewmanSuiteService>.TestPasswordMissing(logger));
        }

        NewmanSuiteLog<NewmanSuiteService>.RunStarting(logger, folder ?? ScreenPlaceholders.WholeSuite);

        var args = folder is null ? string.Empty : $" --folder {Quote(folder)}";
        var started = Stopwatch.GetTimestamp();
        var exit = await Shell(dir, $"./run.sh{args}", cancellationToken).ConfigureAwait(false);
        var elapsed = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;

        var record = Path.Combine(dir, "last-run.json");
        if (!File.Exists(record))
        {
            return Failure.From(NewmanSuiteLog<NewmanSuiteService>.RunFailed(logger, $"the runner exited {exit} and wrote no run record"));
        }

        try
        {
            using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(record, cancellationToken).ConfigureAwait(false));
            var run = doc.RootElement.GetProperty("run");
            var stats = run.GetProperty("stats");
            var requests = stats.GetProperty("requests").GetProperty("total").GetInt32();
            var assertions = stats.GetProperty("assertions").GetProperty("total").GetInt32();
            var failed = stats.GetProperty("assertions").GetProperty("failed").GetInt32();

            NewmanSuiteLog<NewmanSuiteService>.RunFinished(logger, requests, assertions, failed, elapsed);
            return Result<NewmanRun>.Succeeded(new NewmanRun(requests, assertions, failed, elapsed, folder));
        }
        catch (JsonException ex)
        {
            return Failure.From(NewmanSuiteLog<NewmanSuiteService>.RunFailed(logger, ex.Message));
        }
        catch (KeyNotFoundException ex)
        {
            return Failure.From(NewmanSuiteLog<NewmanSuiteService>.RunFailed(logger, ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodes(30002, 90001)]
    public Task<Result<IReadOnlyList<NewmanFailure>>> GetLastFailures(CancellationToken cancellationToken = default)
    {
        var record = Path.Combine(SuiteDirectory, "last-run.json");
        if (!File.Exists(record))
        {
            return Task.FromResult<Result<IReadOnlyList<NewmanFailure>>>(Failure.From(NewmanSuiteLog<NewmanSuiteService>.NoRunRecord(logger, record)));
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(record));
            var failures = new List<NewmanFailure>();
            if (doc.RootElement.GetProperty("run").TryGetProperty("failures", out var list))
            {
                foreach (var f in list.EnumerateArray())
                {
                    var source = f.TryGetProperty("source", out var s) && s.TryGetProperty("name", out var sn)
                        ? sn.GetString() ?? ScreenPlaceholders.UnnamedRequest
                        : "(unnamed request)";
                    var error = f.GetProperty("error");
                    var assertion = error.TryGetProperty("test", out var t) ? t.GetString() ?? string.Empty : string.Empty;
                    var detail = error.TryGetProperty("message", out var m) ? m.GetString() ?? string.Empty : string.Empty;
                    failures.Add(new NewmanFailure(source, assertion, detail));
                }
            }

            return Task.FromResult(Result<IReadOnlyList<NewmanFailure>>.Succeeded(failures));
        }
        catch (JsonException ex)
        {
            return Task.FromResult<Result<IReadOnlyList<NewmanFailure>>>(Failure.From(NewmanSuiteLog<NewmanSuiteService>.CollectionUnreadable(logger, record, ex.Message)));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodes(30001, 60001, 90001, 90003, 91010)]
    public async Task<Result<NewmanRefresh>> Refresh(CancellationToken cancellationToken = default)
    {
        var dir = SuiteDirectory;
        if (!Directory.Exists(dir))
        {
            return Failure.From(NewmanSuiteLog<NewmanSuiteService>.SuiteDirectoryMissing(logger, dir));
        }

        NewmanSuiteLog<NewmanSuiteService>.RefreshStarting(logger);

        var pull = await Shell(dir, "./refresh-spec.sh", cancellationToken).ConfigureAwait(false);
        if (pull != 0)
        {
            return Failure.From(NewmanSuiteLog<NewmanSuiteService>.RefreshFailed(logger, $"pulling the OpenAPI document exited {pull.ToString(CultureInfo.InvariantCulture)}"));
        }

        var generate = await Shell(dir, "python3 generate-collection.py", cancellationToken).ConfigureAwait(false);
        if (generate != 0)
        {
            return Failure.From(NewmanSuiteLog<NewmanSuiteService>.RefreshFailed(logger, $"generating the collection exited {generate.ToString(CultureInfo.InvariantCulture)}"));
        }

        var paths = 0;
        var operations = 0;
        var spec = Path.Combine(dir, "spec.json");
        if (File.Exists(spec))
        {
            using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(spec, cancellationToken).ConfigureAwait(false));
            if (doc.RootElement.TryGetProperty("paths", out var p))
            {
                foreach (var path in p.EnumerateObject())
                {
                    paths++;
                    foreach (var verb in path.Value.EnumerateObject())
                    {
                        if (IsMethod(verb.Name))
                        {
                            operations++;
                        }
                    }
                }
            }
        }

        // A folder list that cannot be read fails the refresh; it is never counted as no requests (FDW-8872).
        var folders = await GetFolders(cancellationToken).ConfigureAwait(false);
        if (!folders.HasSucceeded(out var foldersValue))
            return folders.PassUp<NewmanRefresh>();

        var requests = 0;
        if (foldersValue is not null)
        {
            foreach (var f in foldersValue)
            {
                requests += f.RequestCount;
            }
        }

        NewmanSuiteLog<NewmanSuiteService>.RefreshFinished(logger, paths, operations, requests);
        return Result<NewmanRefresh>.Succeeded(new NewmanRefresh(paths, operations, requests));
    }

    private static bool IsMethod(string name) =>
        string.Equals(name, "get", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "post", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "put", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "patch", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "delete", StringComparison.OrdinalIgnoreCase);

    private static string Quote(string value) => "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    /// <summary>Runs a command in the suite directory, streaming its output to this terminal.</summary>
    /// <remarks>
    /// Output is inherited rather than captured: the operator asked to run a test suite and
    /// watching it run is the point. The structured outcome comes from the run record.
    /// </remarks>
    private static async Task<int> Shell(string workingDirectory, string command, CancellationToken cancellationToken)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "/bin/bash",
                ArgumentList = { "-lc", command },
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
            },
        };

        process.Start();
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        return process.ExitCode;
    }
}
