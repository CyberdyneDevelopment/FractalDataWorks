using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SqlServer.Dac.Model;

namespace Fdw.Sql.Workspace;

/// <summary>
/// Default <see cref="ISqlWorkspace"/> implementation. Loads .sqlproj by
/// parsing the project XML for &lt;Build Include="*.sql"/&gt; entries, reads
/// each script, and feeds them all into a <see cref="TSqlModel"/>.
/// </summary>
public sealed class SqlWorkspace : ISqlWorkspace, IDisposable
{
    private readonly ILogger<SqlWorkspace> _logger;
    private readonly ConcurrentDictionary<string, string> _scripts = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _lastApplied = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Snapshot> _snapshots = new(StringComparer.Ordinal);
    private TSqlModel _model;
    private TSqlModel? _baseline;
    private Dictionary<string, string>? _baselineScripts;

    private SqlWorkspace(string projectPath, TSqlModel model, IDictionary<string, string> scripts, ILogger<SqlWorkspace>? logger)
    {
        ProjectPath = projectPath;
        _model = model;
        _logger = logger ?? NullLogger<SqlWorkspace>.Instance;
        foreach (var kv in scripts)
        {
            _scripts[kv.Key] = kv.Value;
            _lastApplied[kv.Key] = kv.Value;
        }
    }

    /// <inheritdoc/>
    public TSqlModel Model => _model;

    /// <inheritdoc/>
    public string ProjectPath { get; }

    /// <inheritdoc/>
    public IReadOnlyList<string> ScriptPaths => _scripts.Keys.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();

    /// <inheritdoc/>
    public TSqlModel? BaselineModel => _baseline;

    /// <inheritdoc/>
    public string? GetScriptText(string path) => _scripts.TryGetValue(path, out var s) ? s : null;

    /// <inheritdoc/>
    public void UpdateScript(string path, string newText)
    {
        _scripts[path] = newText;
        RebuildModel();
    }

    /// <inheritdoc/>
    public string CreateSnapshot(string name, string description)
    {
        var id = Guid.NewGuid().ToString("N");
        _snapshots[id] = new Snapshot(id, name, description, DateTime.UtcNow, new Dictionary<string, string>(_scripts, StringComparer.OrdinalIgnoreCase));
        return id;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<TSqlModel> RestoreSnapshot(string snapshotId)
    {
        if (string.IsNullOrWhiteSpace(snapshotId))
            return Failure.From(SqlWorkspaceResultCodes.SnapshotIdRequired, _logger);
        if (!_snapshots.TryGetValue(snapshotId, out var snap))
            return Failure.From(SqlWorkspaceResultCodes.SnapshotNotFound, _logger, ResultDetails.Create("SnapshotId", snapshotId));
        _scripts.Clear();
        foreach (var kv in snap.Scripts) _scripts[kv.Key] = kv.Value;
        RebuildModel();
        return Result<TSqlModel>.Succeeded(_model);
    }

    /// <inheritdoc/>
    public void SetBaseline()
    {
        _baseline = _model;
        _baselineScripts = new Dictionary<string, string>(_scripts, StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc/>
    public int RevertToBaseline()
    {
        if (_baselineScripts is null) return 0;
        var changed = 0;
        _scripts.Clear();
        foreach (var kv in _baselineScripts)
        {
            _scripts[kv.Key] = kv.Value;
            changed++;
        }
        RebuildModel();
        return changed;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(70000, 79999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public async Task<Result<IReadOnlyList<string>>> ApplyChanges(CancellationToken cancellationToken = default)
    {
        var written = new List<string>();
        var failures = new List<Result>();
        foreach (var path in _scripts.Keys.ToList())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = _scripts[path];
            if (_lastApplied.TryGetValue(path, out var prev) && string.Equals(prev, current, StringComparison.Ordinal))
                continue;

            var fileResult = await WriteFile(path, current, _logger, cancellationToken).ConfigureAwait(false);
            if (fileResult.IsSuccess)
            {
                _lastApplied[path] = current;
                written.Add(path);
            }
            else if (fileResult.IsFailure)
            {
                failures.Add(fileResult);
            }
            else
            {
                return fileResult.PassUp<IReadOnlyList<string>>();
            }
        }
        if (failures.Count > 0)
        {
            return Failure.Combine(failures).Chain(SqlWorkspaceResultCodes.ApplyChangesFailed, _logger, ResultDetails.Create("WrittenCount", written.Count)
                    .With("ErrorCount", failures.Count)
                    .With("Errors", string.Join(" || ", failures.Select(failed => failed.CurrentMessage))));
        }
        return Result<IReadOnlyList<string>>.Succeeded(written);
    }

    [ReturnsResultCodes(70002)]
    private static async Task<Result> WriteFile(string path, string content, ILogger logger, CancellationToken cancellationToken)
    {
        try
        {
            await File.WriteAllTextAsync(path, content, cancellationToken).ConfigureAwait(false);
            return Result.Succeeded();
        }
        catch (IOException ex)
        {
            return Failure.From(SqlWorkspaceResultCodes.ApplyChangesFailed, logger, ResultDetails.Create("Path", path).With("Exception", ex.GetType().Name).With("ExceptionMessage", ex.Message));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Failure.From(SqlWorkspaceResultCodes.ApplyChangesFailed, logger, ResultDetails.Create("Path", path).With("Exception", ex.GetType().Name).With("ExceptionMessage", ex.Message));
        }
    }

    private void RebuildModel()
    {
        var newModel = new TSqlModel(SqlServerVersion.Sql160, new TSqlModelOptions());
        foreach (var kv in _scripts.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
        {
            newModel.AddObjects(kv.Value);
        }
        var old = _model;
        _model = newModel;
        old.Dispose();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _model.Dispose();
        _baseline?.Dispose();
    }

    /// <summary>Loads a .sqlproj into a workspace by parsing the project XML and reading every &lt;Build/&gt; include.</summary>
    [ReturnsResultCodeRange(30000, 39999)]
    [ReturnsResultCodeRange(70000, 79999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static async Task<Result<ISqlWorkspace>> Load(string sqlprojPath, ILogger<SqlWorkspace>? logger = null, CancellationToken cancellationToken = default)
    {
        var log = logger ?? NullLogger<SqlWorkspace>.Instance;
        if (!File.Exists(sqlprojPath))
            return Failure.From(SqlWorkspaceResultCodes.ProjectNotFound, log, ResultDetails.Create("Path", sqlprojPath));

        var projectDir = Path.GetDirectoryName(Path.GetFullPath(sqlprojPath))!;
        var doc = await Task.Run(() => XDocument.Load(sqlprojPath), cancellationToken).ConfigureAwait(false);
        var ns = (doc.Root ?? throw new InvalidOperationException($"{sqlprojPath} loaded with no root element.")).GetDefaultNamespace();

        var scriptPaths = new List<string>();
        foreach (var build in doc.Descendants(ns + "Build"))
        {
            var include = build.Attribute("Include")?.Value;
            if (string.IsNullOrWhiteSpace(include)) continue;
            var resolved = Path.GetFullPath(Path.Combine(projectDir, include.Replace('\\', Path.DirectorySeparatorChar)));
            if (File.Exists(resolved)) scriptPaths.Add(resolved);
        }
        // Fallback: enumerate every .sql under the project dir if the .sqlproj had no Build entries
        if (scriptPaths.Count == 0)
        {
            scriptPaths.AddRange(Directory.EnumerateFiles(projectDir, "*.sql", SearchOption.AllDirectories));
        }

        var model = new TSqlModel(SqlServerVersion.Sql160, new TSqlModelOptions());
        var scripts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var parseFailures = new List<Result>();
        foreach (var path in scriptPaths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            scripts[path] = text;
            var addResult = AddScriptToModel(model, text, path, log);
            if (addResult.IsFailure)
                parseFailures.Add(addResult);
            else if (!addResult.IsSuccess)
                return addResult.PassUp<ISqlWorkspace>();
        }

        var ws = new SqlWorkspace(Path.GetFullPath(sqlprojPath), model, scripts, logger);
        // Why a success with a code (FDW-8212): a script that fails to parse leaves the rest of the project usable, so the load succeeds and
        // says which scripts failed in its details; the 1.x form carried this as a plain-text message, which the union does not take.
        return parseFailures.Count > 0
            ? Result<ISqlWorkspace>.Succeeded(ws, SqlWorkspaceResultCodes.LoadedWithParseFailures,
                ResultDetails.Create("Loaded", scripts.Count, "Failed", parseFailures.Count, "Failures", string.Join(" || ", parseFailures.Select(failed => failed.CurrentMessage))))
            : Result<ISqlWorkspace>.Succeeded(ws);
    }

    [ReturnsResultCodes(70002)]
    private static Result AddScriptToModel(TSqlModel model, string text, string path, ILogger logger)
    {
        try
        {
            model.AddObjects(text);
            return Result.Succeeded();
        }
#pragma warning disable CA1031 // any parser exception is captured into the workspace result so callers can inspect it
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return Failure.From(SqlWorkspaceResultCodes.ApplyChangesFailed, logger, ResultDetails.Create("Path", path).With("Exception", ex.GetType().Name).With("ExceptionMessage", ex.Message));
        }
    }

    private sealed record Snapshot(string Id, string Name, string Description, DateTime CreatedAt, Dictionary<string, string> Scripts);
}
