using System;
using System.Threading;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// A slot role that gives the answers a test scripts, one per question, and then the last one again (FDW-8432). It counts the questions,
/// so a test can wait for a pass to have asked and can tell how many passes asked.
/// </summary>
internal sealed class ScriptedSlotRole : ISlotRole
{
    private readonly Result<bool>[] _answers;
    private readonly ISlotRole? _real;
    private int _asked;

    /// <summary>Initializes a new instance of the <see cref="ScriptedSlotRole"/> class.</summary>
    /// <param name="answers">The answers, in the order the passes get them; the last is given again after them.</param>
    public ScriptedSlotRole(params Result<bool>[] answers)
    {
        if (answers.Length == 0)
            throw new ArgumentException("A scripted role needs at least one answer.", nameof(answers));
        _answers = answers;
    }

    private ScriptedSlotRole(ISlotRole real)
    {
        _answers = [];
        _real = real;
    }

    /// <summary>The real role of a host that declares no slot file, asked through this one so a test can count the questions.</summary>
    /// <returns>The counting role.</returns>
    public static ScriptedSlotRole OfAHostWithNoSlotFile()
    {
        if (Environment.GetEnvironmentVariable(Fdw.Services.Data.Configuration.SlotFile.EnvironmentVariableName) is { } declared)
            throw new InvalidOperationException($"This test needs a process with no slot file, and APP_SLOT_FILE is '{declared}'.");
        var real = Fdw.Services.Data.Slots.SlotRole.Create(Microsoft.Extensions.Logging.Abstractions.NullLogger<ScriptedSlotRole>.Instance);
        return real.HasSucceeded(out var realValue) && realValue is { } role
            ? new ScriptedSlotRole(role)
            : throw new InvalidOperationException(string.Concat("The slot role of a host with no slot file could not be made: ", real.CurrentMessage));
    }

    /// <summary>A role that says live on every question, for tests about something other than the role.</summary>
    public static ScriptedSlotRole AlwaysLive() => new(Result<bool>.Succeeded(true));

    /// <inheritdoc />
    public string? SlotName => _real?.SlotName;

    /// <summary>Gets how many times the role has been asked.</summary>
    public int Asked => Volatile.Read(ref _asked);

    /// <inheritdoc />
    public Result<bool> BackgroundWorkMayRun()
    {
        var index = Interlocked.Increment(ref _asked) - 1;
        if (_real is not null)
            return _real.BackgroundWorkMayRun();
        return _answers[Math.Min(index, _answers.Length - 1)];
    }
}
