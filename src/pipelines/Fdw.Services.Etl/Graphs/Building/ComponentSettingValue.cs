using System;
using Fdw.Data.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Graphs.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Graphs.Building;

/// <summary>
/// The value of one declared setting of a stored component, as its builder gets it (FDW-6133): the stored text already read as the setting's data type,
/// or, for a setting read when the step runs, text that names variables as <c>{{Name}}</c>, rendered by <see cref="VariableText"/> from the variables as
/// the step finds them and then read as the data type. The counterpart of a column setting read with <see cref="ScalarSetting"/>.
/// </summary>
public sealed class ComponentSettingValue
{
    private readonly Func<FlowVariables, ILogger, Result<object>> _read;

    internal ComponentSettingValue(string name, object stated)
    {
        Name = name;
        _read = (_, _) => Result<object>.Succeeded(stated);
    }

    internal ComponentSettingValue(string component, string name, IDataType type, string text)
    {
        Name = name;
        ReadsWhenStepRuns = true;
        _read = (variables, logger) => Rendered(variables, logger.ForOwner<ComponentSettingValue>(), component, name, type, text);
    }

    /// <summary>Gets the setting's name, as the component type declares it.</summary>
    public string Name { get; }

    /// <summary>Gets a value indicating whether the value names variables and is read when the step runs.</summary>
    public bool ReadsWhenStepRuns { get; }

    /// <summary>Reads the value as its data type: the stored one, or the stored text rendered from the variables the step can see.</summary>
    /// <param name="variables">The variables the step can see when it runs.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The value, or ComponentSettingVariableMissing or ComponentSettingRenderedUnreadable.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<object> Read(FlowVariables variables, ILogger logger) => _read(variables, logger);

    // Why the exception is caught: VariableText throws for a variable not in scope or a parameter the run left blank, and every step that renders text turns it into a coded failure.
    [ReturnsResultCodes(20371, 30370)]
    private static Result<object> Rendered(FlowVariables variables, ILogger<ComponentSettingValue> logger, string component, string name, IDataType type, string text)
    {
        object? value;
        try
        {
            value = VariableText.Typed(text)(variables);
        }
        catch (InvalidOperationException exception)
        {
            return Failure.From(GraphLog<ComponentSettingValue>.ComponentSettingVariableMissing(logger, exception, component, name, text, exception.Message));
        }

        return type.Reads(value, out var converted)
            ? Result<object>.Succeeded(converted)
            : Failure.From(GraphLog<ComponentSettingValue>.ComponentSettingRenderedUnreadable(logger, component, name, text, type.Name));
    }
}
