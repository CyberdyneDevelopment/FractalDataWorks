using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Workspace.Management.Logging;
using Fdw.Workspace.Roslyn.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Conventions;

namespace Fdw.Workspace.Management;

/// <summary>
/// File-based implementation of <see cref="IWorkspaceSessionStore"/> that persists
/// sessions as JSON files in a specified directory.
/// </summary>
public sealed class FileBasedSessionStore : IWorkspaceSessionStore
{
    private readonly string _sessionDirectory;
    private readonly ILogger<FileBasedSessionStore> _logger;
    private readonly JsonSerializerOptions _jsonOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="FileBasedSessionStore"/> class.
    /// </summary>
    /// <param name="sessionDirectory">
    /// The directory to store session files. If not specified, uses
    /// %LOCALAPPDATA%/Fdw/Sessions or ~/.local/share/Fdw/Sessions.
    /// </param>
    /// <param name="logger">Optional logger.</param>
    public FileBasedSessionStore(string? sessionDirectory = null, ILogger<FileBasedSessionStore>? logger = null)
    {
        _sessionDirectory = sessionDirectory ?? DefaultSessionDirectory;
        _logger = logger ?? NullLogger<FileBasedSessionStore>.Instance;
        _jsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        EnsureDirectoryExists();
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(71001, 71004)]
    public async Task<Result<bool>> Save(WorkspaceSession session, CancellationToken cancellationToken = default)
    {
        try
        {
            var filePath = GetSessionFilePath(session.Id);
            var json = JsonSerializer.Serialize(session, _jsonOptions);

#if NETSTANDARD2_0
            File.WriteAllText(filePath, json);
            await Task.CompletedTask;
#else
            await File.WriteAllTextAsync(filePath, json, cancellationToken).ConfigureAwait(false);
#endif

            WorkspaceManagementLog<FileBasedSessionStore>.SessionSavedToFile(_logger, session.Id, filePath);
            return Result<bool>.Succeeded(true);
        }
        catch (Exception ex)
        {
            return Failure.From(WorkspaceManagementLog<FileBasedSessionStore>.SessionSaveFailed(_logger, ex, session.Id));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(31003, 71002, 71003, 90003)]
    public async Task<Result<WorkspaceSession>> Load(Guid sessionId, CancellationToken cancellationToken = default)
    {
        try
        {
            var filePath = GetSessionFilePath(sessionId);

            if (!File.Exists(filePath))
                return Failure.From(
                    WorkspaceResultCodes.ByName("SessionNotFound"), _logger,
                    ResultDetails.Create("SessionId", sessionId));

#if NETSTANDARD2_0
            var json = File.ReadAllText(filePath);
            await Task.CompletedTask;
#else
            var json = await File.ReadAllTextAsync(filePath, cancellationToken).ConfigureAwait(false);
#endif

            var session = JsonSerializer.Deserialize<WorkspaceSession>(json, _jsonOptions);
            if (session is null)
                return Failure.From(WorkspaceResultCodes.ByName("SessionDeserializationFailed"), _logger);

            WorkspaceManagementLog<FileBasedSessionStore>.SessionLoadedFromFile(_logger, sessionId, filePath);
            return Result<WorkspaceSession>.Succeeded(session);
        }
        catch (Exception ex)
        {
            return Failure.From(WorkspaceManagementLog<FileBasedSessionStore>.SessionLoadFailed(_logger, ex, sessionId));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(71002, 71003)]
    public Task<Result<bool>> Delete(Guid sessionId, CancellationToken cancellationToken = default)
    {
        try
        {
            var filePath = GetSessionFilePath(sessionId);

            if (File.Exists(filePath))
            {
                File.Delete(filePath);
                WorkspaceManagementLog<FileBasedSessionStore>.SessionDeleted(_logger, sessionId);
            }

            return Task.FromResult(Result<bool>.Succeeded(true));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<bool>>(Failure.From(WorkspaceManagementLog<FileBasedSessionStore>.SessionDeleteFailed(_logger, ex, sessionId)));
        }
    }

    /// <inheritdoc/>
    public async Task<IEnumerable<SessionInfo>> List(CancellationToken cancellationToken = default)
    {
        var sessions = new List<SessionInfo>();

        if (!Directory.Exists(_sessionDirectory))
            return sessions;

        foreach (var filePath in Directory.GetFiles(_sessionDirectory, "*.session.json"))
        {
            try
            {
                var loadResult = await Load(
                    Guid.Parse(Path.GetFileNameWithoutExtension(filePath).Replace(".session", "", StringComparison.Ordinal)),
                    cancellationToken).ConfigureAwait(false);

                // The list is of the sessions that can be read; one that cannot is logged and left out.
                loadResult.LogAndEnd(_ => WorkspaceManagementLog<FileBasedSessionStore>.SessionLoadFromPathFailed(
                    _logger, new UnsuccessfulResultException(loadResult.WithoutValue()), filePath));

                if (loadResult.HasSucceeded(out var loadResultValue) && loadResultValue is not null)
                {
                    var session = loadResultValue;
                    sessions.Add(new SessionInfo
                    {
                        Id = session.Id,
                        OriginalWorkspaceId = session.WorkspaceId,
                        SolutionPath = session.SolutionPath,
                        Name = session.Name,
                        SavedAt = session.SavedAt,
                        SnapshotCount = session.Snapshots.Count,
                        HasBaseline = session.BaselineSnapshot is not null
                    });
                }
            }
            catch (Exception ex)
            {
                WorkspaceManagementLog<FileBasedSessionStore>.SessionLoadFromPathFailed(_logger, ex, filePath);
            }
        }

        return sessions.OrderByDescending(s => s.SavedAt);
    }

    /// <inheritdoc/>
    public Task<bool> Exists(Guid sessionId, CancellationToken cancellationToken = default)
    {
        var filePath = GetSessionFilePath(sessionId);
        return Task.FromResult(File.Exists(filePath));
    }

    private string GetSessionFilePath(Guid sessionId) =>
        Path.Combine(_sessionDirectory, $"{sessionId}.session.json");

    private void EnsureDirectoryExists()
    {
        if (!Directory.Exists(_sessionDirectory))
        {
            Directory.CreateDirectory(_sessionDirectory);
            WorkspaceManagementLog<FileBasedSessionStore>.SessionDirectoryCreated(_logger, _sessionDirectory);
        }
    }

    /// <summary>The session directory of a store that states none: the platform's local application data, or ~/.local/share on Linux and macOS.</summary>
    [PlatformDefault]
    public static string DefaultSessionDirectory => ComputeDefaultSessionDirectory();

    private static string ComputeDefaultSessionDirectory()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(localAppData))
        {
            // Fallback for Linux/macOS
            var home = Environment.GetEnvironmentVariable("HOME")
                ?? throw new InvalidOperationException("The session directory cannot be chosen: neither LocalApplicationData nor HOME is set. Pass the directory to FileBasedSessionStore.");
            return Path.Combine(home, ".local", "share", "Fdw", "Sessions");
        }

        return Path.Combine(localAppData, "Fdw", "Sessions");
    }
}
