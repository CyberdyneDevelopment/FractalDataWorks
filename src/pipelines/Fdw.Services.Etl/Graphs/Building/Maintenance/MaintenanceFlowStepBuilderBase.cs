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
/// <remarks>A save asks <see cref="FirstProblem"/>, which makes the same command a run makes, so a step that saves can be built.</remarks>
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
    /// <returns>The first problem; null when there is none, or when a run supplies a setting, which is judged when that run builds the step.</returns>
    public IGenericMessage? FirstProblem(PipelineComponentConfiguration component, ILogger logger)
    {
        if (component.SettingBindings.Count > 0)
        {
            return null;
        }

        var made = Sound(component, component.BackupDestination, logger);
        return made.IsFailure ? made.Messages[0] : null;
    }

    /// <inheritdoc />
    public override IGenericResult<IFlowStep> Create(PipelineComponentConfiguration component, IReadOnlyList<IFlowStep> body, FlowBuildContext context)
    {
        if (component.DataStoreName is not { } dataStore)
        {
            return Missing(component, context);
        }

        if (context.EtlGateway is not { } gateway)
        {
            return GenericResult<IFlowStep>.Failure(GraphLog.RunDependencyMissing(context.Logger, context.PipelineName, "the ETL gateway"));
        }

        // Made once here so what is wrong is found before any step runs, and again when the step runs, from the variables and the time as they are then.
        var sound = Sound(component, component.BackupDestination, context.Logger);
        return sound.IsFailure
            ? sound.ToNewResult<IFlowStep>()
            : GenericResult<IFlowStep>.Success(new FlowMaintenance(
                component.Name, gateway, dataStore, variables => AtRun(component, variables, context.Logger), component.ResultVariable, context.Logger));
    }

    /// <summary>Makes the command.</summary>
    /// <param name="component">The stored step.</param>
    /// <param name="destination">The step's destination, with its variables replaced when the step runs.</param>
    /// <param name="timeout">The timeout of each statement.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The command, or what is wrong with the settings.</returns>
    protected abstract IGenericResult<IMaintenanceCommand> Make(
        PipelineComponentConfiguration component, string? destination, MaintenanceTimeout timeout, ILogger logger);

    /// <summary>Fails a step for a reason.</summary>
    /// <param name="component">The stored step.</param>
    /// <param name="reason">What is wrong, in words.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The failure.</returns>
    protected static IGenericResult<IMaintenanceCommand> Invalid(PipelineComponentConfiguration component, string reason, ILogger logger) =>
        GenericResult<IMaintenanceCommand>.Failure(GraphLog.StepInvalid(logger, component.Name, component.ComponentType, reason));

    /// <summary>Fails a step that lacks a setting its kind requires.</summary>
    /// <param name="component">The stored step.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The failure.</returns>
    protected static IGenericResult<IMaintenanceCommand> NotStated(PipelineComponentConfiguration component, ILogger logger) =>
        Invalid(component, "a setting its kind requires is not stated", logger);

    /// <summary>Reads a tuning value: the step's own, else the host's or the kind's default.</summary>
    /// <param name="component">The stored step.</param>
    /// <param name="stated">The step's own value.</param>
    /// <param name="field">The default's name.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The value, or the refusal when neither gives a whole number.</returns>
    protected static IGenericResult<int> Tuning(PipelineComponentConfiguration component, int? stated, string field, ILogger logger)
    {
        if (stated is { } own)
        {
            return GenericResult<int>.Success(own);
        }

        return ServiceTypeDefaults.TryResolve(ComponentTypes.ByName(component.ComponentType), field, out var carried) && carried is int declared
            ? GenericResult<int>.Success(declared)
            : GenericResult<int>.Failure(FlowMaintenanceLog.DefaultNotDeclared(logger, component.Name, component.ComponentType, field));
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

    private IGenericResult<IMaintenanceCommand> AtRun(PipelineComponentConfiguration component, FlowVariables variables, ILogger logger)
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
            return GenericResult<IMaintenanceCommand>.Failure(
                GraphLog.ComponentSettingVariableMissing(logger, exception, component.Name, "destination", destination, exception.Message));
        }
    }

    // The command with its timeout, refused when the command itself finds a problem.
    private IGenericResult<IMaintenanceCommand> Sound(PipelineComponentConfiguration component, string? destination, ILogger logger)
    {
        var seconds = Tuning(component, component.TimeoutSeconds, MaintenanceComponentTypeBase.TimeoutSecondsDefault, logger);
        if (seconds.IsFailure)
        {
            return seconds.ToNewResult<IMaintenanceCommand>();
        }

        var owner = component.TimeoutSeconds is null ? $"the default of {component.ComponentType} steps" : $"step '{component.Name}'";
        var made = Make(component, destination, new MaintenanceTimeout(TimeSpan.FromSeconds((double)seconds.Value), owner), logger);
        if (made.IsFailure || made.Value is not { } command)
        {
            return made;
        }

        return command.FirstProblem() is { } problem ? Invalid(component, problem.Message, logger) : made;
    }
}
