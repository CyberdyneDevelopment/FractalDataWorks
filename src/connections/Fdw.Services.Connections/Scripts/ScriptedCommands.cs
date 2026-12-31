using System.Threading;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Scripts;

/// <summary>
/// Sends a scripted command to the connection's reading of it (FDW-1441), the same way for every SQL connection: the command is
/// judged first, then a Read goes to the connection's read, a Run to its run and a Stream to its stream.
/// </summary>
public static class ScriptedCommands
{
    /// <summary>Runs a scripted command by the reading its kind has.</summary>
    /// <typeparam name="T">What the command answers with.</typeparam>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="command">The scripted command.</param>
    /// <param name="read">Runs a Read and answers its rows.</param>
    /// <param name="run">Runs a Run and answers the rows it affected.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>The command's answer, or why it was refused or failed.</returns>
    /// <remarks>A connection routed here does not stream: a Stream command is refused with <c>StreamNotRouted</c>, which says to route it here with the stream delegate.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<T>> Route<T, TOwner>(
        IScriptedDataCommand<T> command,
        Func<IScriptReadCommand, Task<Result<IReadOnlyList<IDictionary<string, object?>>>>> read,
        Func<IScriptRunCommand, Task<Result<int>>> run,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        return Dispatch(command, read, run, null, logger, cancellationToken);
    }

    /// <summary>Runs a scripted command by the reading its kind has, for a connection that also streams a query's rows (FDW-4903).</summary>
    /// <typeparam name="T">What the command answers with.</typeparam>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="command">The scripted command.</param>
    /// <param name="read">Runs a Read and answers its rows.</param>
    /// <param name="run">Runs a Run and answers the rows it affected.</param>
    /// <param name="stream">Runs a Stream and answers the record source its rows are read from; the caller disposes it.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>The command's answer, or why it was refused or failed.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<T>> Route<T, TOwner>(
        IScriptedDataCommand<T> command,
        Func<IScriptReadCommand, Task<Result<IReadOnlyList<IDictionary<string, object?>>>>> read,
        Func<IScriptRunCommand, Task<Result<int>>> run,
        Func<IScriptStreamCommand, Task<Result<IRecordSource<DataRecord>>>> stream,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        return Dispatch(command, read, run, stream, logger, cancellationToken);
    }

    // Why a stream that may be none: the first Route is for a connection that does not stream, and a Stream sent to it is refused
    // below with its own message, which says what the connection must change.
    [ReturnsResultCodes(20001, 60010, 90001, 91010)]
    [ReturnsCodesOfArgument(nameof(read), nameof(run), nameof(stream))]
    private static async Task<Result<T>> Dispatch<T, TOwner>(
        IScriptedDataCommand<T> command,
        Func<IScriptReadCommand, Task<Result<IReadOnlyList<IDictionary<string, object?>>>>> read,
        Func<IScriptRunCommand, Task<Result<int>>> run,
        Func<IScriptStreamCommand, Task<Result<IRecordSource<DataRecord>>>>? stream,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Cancelled.From(ScriptedCommandsLog<TOwner>.Cancelled(logger, command.CommandType));
        }

        var problem = command.FirstProblem();
        if (problem is not null)
        {
            return Failure.From(ScriptedCommandsLog<TOwner>.Refused(logger, command.CommandType, problem.Message));
        }

        // Why only Read, Run and Stream: they are the commands of the family, and each has an answer a connection reads. A command
        // added to the family is refused here, by name, until the connections read its answer.
        if (command is IScriptStreamCommand streaming)
        {
            if (stream is null)
            {
                return Failure.From(ScriptedCommandsLog<TOwner>.StreamNotRouted(logger));
            }

            var source = await stream(streaming).ConfigureAwait(false);
            return source.HasSucceeded(out var sourceValue) && sourceValue is { } opened ? Result<T>.Succeeded((T)(object)opened) : source.PassUp<T>();
        }

        if (command is IScriptReadCommand reading)
        {
            var rows = await read(reading).ConfigureAwait(false);
            return rows.HasSucceeded(out var rowsValue) && rowsValue is { } answer ? Result<T>.Succeeded((T)(object)answer) : rows.PassUp<T>();
        }

        if (command is IScriptRunCommand running)
        {
            var affected = await run(running).ConfigureAwait(false);
            return affected.HasSucceeded(out var affectedValue) ? Result<T>.Succeeded((T)(object)affectedValue) : affected.PassUp<T>();
        }

        return Failure.From(ScriptedCommandsLog<TOwner>.NotRead(logger, command.CommandType));
    }
}
