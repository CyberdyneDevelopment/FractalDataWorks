using System;
using System.IO;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Slots;

/// <summary>
/// The role of this copy of an A/B slot app, read from the role file the slot file names (FDW-5846).
/// </summary>
/// <remarks>
/// The slot file (<see cref="SlotFile"/>) is read once, at <see cref="Create"/>, for the path of the role file; the role file is read on
/// every call to <see cref="BackgroundWorkMayRun"/>, because a swap rewrites it under a running copy. A host with no
/// <c>APP_SLOT_FILE</c> is not on a slot and its work is not gated. A host that is on a slot and whose slot file cannot be read or states
/// no <c>role_file</c> does not get a gate at all, so it does not start: nothing says it is live.
/// </remarks>
public sealed class SlotRole : ISlotRole
{
    /// <summary>The key of the slot file that holds the path of the role file.</summary>
    public const string RoleFileKey = "role_file";

    /// <summary>What the role file says when this copy is live.</summary>
    public const string Live = "live";

    /// <summary>What the role file says when this copy is standby.</summary>
    public const string Standby = "standby";

    /// <summary>The key of the slot file that holds the slot's own name (FDW-6519).</summary>
    public const string SlotKey = "slot";

    private readonly string? _roleFile;
    private readonly ILogger<SlotRole> _logger;

    private SlotRole(string? roleFile, string? slotName, ILogger<SlotRole> logger)
    {
        _roleFile = roleFile;
        SlotName = slotName;
        _logger = logger;
    }

    /// <inheritdoc />
    public string? SlotName { get; }

    /// <summary>Builds the gate for the host this process is.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="logger">The logger.</param>
    /// <returns>The gate, or why a host that is on a slot cannot have one.</returns>
    [ReturnsResultCodes(61116, 91010)]
    [ReturnsResultCodeRange(61110, 61112)]
    public static Result<ISlotRole> Create<TOwner>(ILogger<TOwner> logger)
    {
        if (SlotFile.DeclaredPath() is not { } declared)
        {
            SlotRoleLog<TOwner>.GateNotOnSlot(logger);
            return Result<ISlotRole>.Succeeded(new SlotRole(null, null, logger.ForOwner<SlotRole>()));
        }

        var read = SlotFile.Read(declared, logger);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } file)
            return read.PassUp<ISlotRole>();

        if (!file.Values.TryGetValue(RoleFileKey, out var roleFile))
            return Failure.From(SlotRoleLog<TOwner>.RoleFileNotStated(logger, file.FilePath));

        SlotRoleLog<TOwner>.GateOnSlot(logger, roleFile);
        return Result<ISlotRole>.Succeeded(new SlotRole(roleFile, file.Values.TryGetValue(SlotKey, out var slot) ? slot : null, logger.ForOwner<SlotRole>()));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(61117, 61118)]
    public Result<bool> BackgroundWorkMayRun()
    {
        if (_roleFile is null)
            return Result<bool>.Succeeded(true);

        string content;
        try
        {
            content = File.ReadAllText(_roleFile).Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Failure.From(SlotRoleLog<SlotRole>.RoleFileUnreadable(_logger, _roleFile, ex.Message));
        }

        SlotRoleLog<SlotRole>.RoleRead(_logger, _roleFile, content);

        if (string.Equals(content, Live, StringComparison.Ordinal))
            return Result<bool>.Succeeded(true);

        return string.Equals(content, Standby, StringComparison.Ordinal)
            ? Result<bool>.Succeeded(false)
            : Failure.From(SlotRoleLog<SlotRole>.RoleFileSaysUnknown(_logger, _roleFile, content));
    }
}
