using Fdw.Results;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Fdw.Commands.Data.Abstractions.Logging;
using Fdw.Messages;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>
/// The base of the scripted command family (FDW-1435): the text and the named parameters every scripted command carries.
/// </summary>
public abstract class ScriptedDataCommandBase : IScriptedDataCommand
{
    // Why a Regex instance and not a generated one: this project targets netstandard2.0, which has no source-generated regex.
    private static readonly Regex ParameterName = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.None, TimeSpan.FromSeconds(1));

    /// <summary>Initializes a new instance for the Empty sentinel of <c>ScriptedDataCommands</c>: a command with no text.</summary>
    protected ScriptedDataCommandBase()
        : this("NotFound", string.Empty, [])
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ScriptedDataCommandBase"/> class.</summary>
    /// <param name="commandType">The command's name in <c>ScriptedDataCommands</c>.</param>
    /// <param name="text">The text to run.</param>
    /// <param name="parameters">The values of the script's named parameters.</param>
    protected ScriptedDataCommandBase(string commandType, string text, IReadOnlyList<ScriptParameter> parameters)
    {
        Text = text;
        Parameters = parameters;
        CommandId = Guid.NewGuid();
        CreatedAt = DateTime.UtcNow;
        CommandType = commandType;

        ScriptedDataCommandBaseLog<ScriptedDataCommandBase>.CommandCreated(NullLogger<ScriptedDataCommandBase>.Instance, CommandId, CommandType);
    }

    /// <inheritdoc />
    public Guid CommandId { get; }

    /// <inheritdoc />
    public DateTime CreatedAt { get; }

    /// <inheritdoc />
    public string CommandType { get; }

    /// <inheritdoc />
    public string Category => "Scripted";

    /// <inheritdoc />
    public string Text { get; }

    /// <inheritdoc />
    public IReadOnlyList<ScriptParameter> Parameters { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public virtual IGenericMessage? FirstProblem()
    {
        if (string.IsNullOrWhiteSpace(Text))
        {
            return Problem("the script has no text");
        }

        var unsafeName = Parameters.FirstOrDefault(parameter => !ParameterName.IsMatch(parameter.Name));
        if (unsafeName is not null)
        {
            return Problem($"'{unsafeName.Name}' is not a parameter name (a letter or underscore, then letters, digits and underscores)");
        }

        var twice = Parameters.GroupBy(parameter => parameter.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1);
        return twice is null ? null : Problem($"the parameter '{twice.Key}' is given twice");
    }

    /// <summary>Answers <paramref name="reason"/> as the command's problem message.</summary>
    /// <param name="reason">What is wrong with the command, in words.</param>
    /// <returns>The message.</returns>
    [ReturnsResultCodes(61003)]
    protected static IGenericMessage Problem(string reason)
        => ScriptedDataCommandBaseLog<ScriptedDataCommandBase>.CommandUnsound(NullLogger<ScriptedDataCommandBase>.Instance, reason);
}

/// <summary>A scripted command that answers with a stated type.</summary>
/// <typeparam name="TResult">What the command answers with.</typeparam>
public abstract class ScriptedDataCommandBase<TResult> : ScriptedDataCommandBase, IScriptedDataCommand<TResult>
{
    /// <summary>Initializes a new instance of the <see cref="ScriptedDataCommandBase{TResult}"/> class.</summary>
    /// <param name="commandType">The command's name in <c>ScriptedDataCommands</c>.</param>
    /// <param name="text">The text to run.</param>
    /// <param name="parameters">The values of the script's named parameters.</param>
    protected ScriptedDataCommandBase(string commandType, string text, IReadOnlyList<ScriptParameter> parameters)
        : base(commandType, text, parameters)
    {
    }
}
