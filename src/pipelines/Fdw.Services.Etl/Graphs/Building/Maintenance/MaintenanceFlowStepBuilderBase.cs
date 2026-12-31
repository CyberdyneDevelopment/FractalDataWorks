using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Graphs.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Graphs.Building;

/// <summary>The base of the builders of the maintenance steps (FDW-10373): each makes one maintenance command from its component's settings.</summary>
/// <remarks>A save asks <see cref="Check"/>, which makes the same command a run makes, so a step that saves can be built.</remarks>
public abstract class MaintenanceFlowStepBuilderBase : FlowStepBuilderBase
{
    /// <summary>Initializes a new instance of the <see cref="MaintenanceFlowStepBuilderBase"/> class.</summary>
    /// <param name="name">The step kind this builder builds.</param>
    protected MaintenanceFlowStepBuilderBase(string name) : base(name)
    {
    }

    /// <inheritdoc />
    public override bool HasOutsideEffect => true;

    /// <summary>Finds what is wrong with the settings of a stored step together.</summary>
    /// <param name="component">The stored step, whose settings each agree with its kind.</param>
    /// <param name="logger">The logger the problem is written to.</param>
    /// <returns>The refusal of the settings; a success when nothing is wrong, or when a run supplies a setting, which is judged when that run builds the step.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result Check(PipelineComponentConfiguration component, ILogger<FlowBuildContext> logger)
    {
        if (component.SettingBindings.Count > 0)
        {
            return Result.Succeeded();
        }

        return Sound(component, component.BackupDestination, logger).WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<IFlowStep> Create(PipelineComponentConfiguration component, IReadOnlyList<IFlowStep> body, FlowBuildContext context)
    {
        if (component.DataStoreName is not { } dataStore)
        {
            return Missing(component, context);
        }

        if (context.EtlGateway is not { } gateway)
        {
            return Failure.From(GraphLog<FlowBuildContext>.RunDependencyMissing(context.Logger, context.PipelineName, "the ETL gateway"));
        }

        // Made once here so what is wrong is found before any step runs, and again when the step runs, from the variables and the time as they are then.
        var sound = Sound(component, component.BackupDestination, context.Logger);
        return !sound.IsSuccess
            ? sound.PassUp<IFlowStep>()
            : Result<IFlowStep>.Succeeded(new FlowMaintenance(
                component.Name, gateway, dataStore, variables => AtRun(component, variables, context.Logger), component.ResultVariable, context.Logger));
    }

    /// <summary>Makes the command.</summary>
    /// <param name="component">The stored step.</param>
    /// <param name="destination">The step's destination, with its variables replaced when the step runs.</param>
    /// <param name="timeout">The timeout of each statement.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The command, or what is wrong with the settings.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected abstract Result<IMaintenanceCommand> Make(
        PipelineComponentConfiguration component, string? destination, MaintenanceTimeout timeout, ILogger<FlowBuildContext> logger);

    /// <summary>Fails a step for a reason.</summary>
    /// <param name="component">The stored step.</param>
    /// <param name="reason">What is wrong, in words.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The failure.</returns>
    [ReturnsResultCodes(20954)]
    protected static Result<IMaintenanceCommand> Invalid(PipelineComponentConfiguration component, string reason, ILogger<FlowBuildContext> logger) =>
        Failure.From(GraphLog<FlowBuildContext>.StepInvalid(logger, component.Name, component.ComponentType, reason));

    /// <summary>Fails a step that lacks a setting its kind requires.</summary>
    /// <param name="component">The stored step.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The failure.</returns>
    [ReturnsResultCodes(20954)]
    protected static Result<IMaintenanceCommand> NotStated(PipelineComponentConfiguration component, ILogger<FlowBuildContext> logger) =>
        Invalid(component, "a setting its kind requires is not stated", logger);

    /// <summary>Reads a tuning value: the step's own, else the host's or the kind's default.</summary>
    /// <param name="component">The stored step.</param>
    /// <param name="stated">The step's own value.</param>
    /// <param name="field">The default's name.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The value, or the refusal when neither gives a whole number.</returns>
    [ReturnsResultCodes(61100)]
    protected static Result<int> Tuning(PipelineComponentConfiguration component, int? stated, string field, ILogger<FlowBuildContext> logger)
    {
        if (stated is { } own)
        {
            return Result<int>.Succeeded(own);
        }

        return ServiceTypeDefaults.TryResolve(ComponentTypes.ByName(component.ComponentType), field, out var carried) && carried is int declared
            ? Result<int>.Succeeded(declared)
            : Failure.From(FlowMaintenanceLog<FlowBuildContext>.DefaultNotDeclared(logger, component.Name, component.ComponentType, field));
    }

    /// <summary>Reads the tables a step lists, one on each line.</summary>
    /// <param name="component">The stored step.</param>
    /// <returns>The tables; empty when it lists none.</returns>
    protected static IReadOnlyList<MaintainedObject> TablesOf(PipelineComponentConfiguration component) =>
        component.MaintainedTables is not { } text
            ? []
            : [.. text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(ObjectOf)];

    /// <summary>Reads <c>schema.name</c>. Text with no dot has no path, which the command refuses.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The path and the name.</returns>
    protected static MaintainedObject ObjectOf(string text)
    {
        var dot = text.IndexOf('.', StringComparison.Ordinal);
        return dot < 0 ? new MaintainedObject(string.Empty, text.Trim()) : new MaintainedObject(text[..dot].Trim(), text[(dot + 1)..].Trim());
    }

    [ReturnsResultCodes(30370)]
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<IMaintenanceCommand> AtRun(PipelineComponentConfiguration component, FlowVariables variables, ILogger<FlowBuildContext> logger)
    {
        if (component.BackupDestination is not { } destination)
        {
            return Sound(component, null, logger);
        }

        try
        {
            return Sound(component, VariableText.Render(destination, variables), logger);
        }
        catch (InvalidOperationException exception)
        {
            return Failure.From(
                GraphLog<FlowBuildContext>.ComponentSettingVariableMissing(logger, exception, component.Name, "destination", destination, exception.Message));
        }
    }

    // The command with its timeout, refused when the command itself finds a problem.
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<IMaintenanceCommand> Sound(PipelineComponentConfiguration component, string? destination, ILogger<FlowBuildContext> logger)
    {
        var seconds = Tuning(component, component.TimeoutSeconds, MaintenanceComponentTypeBase.TimeoutSecondsDefault, logger);
        if (!seconds.HasSucceeded(out var secondsValue))
        {
            return seconds.PassUp<IMaintenanceCommand>();
        }

        var owner = component.TimeoutSeconds is null ? $"the default of {component.ComponentType} steps" : $"step '{component.Name}'";
        var made = Make(component, destination, new MaintenanceTimeout(TimeSpan.FromSeconds((double)secondsValue), owner), logger);
        if (!made.HasSucceeded(out var command) || command is null)
        {
            return made;
        }

        return command.FirstProblem() is { } problem ? Invalid(component, problem.Message, logger) : made;
    }
}
