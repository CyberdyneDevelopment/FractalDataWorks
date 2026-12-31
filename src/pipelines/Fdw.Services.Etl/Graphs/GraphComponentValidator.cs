using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Data.Transformations;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.AnswerRequests;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Etl.Execution.Answering;
using Fdw.Services.Etl.Transforms;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Graphs.Building;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Services.Notifications.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Conventions;

namespace Fdw.Services.Etl.Graphs;

/// <summary>
/// Judges the parameters, variables and components of a stored graph (FDW-1403, FDW-1549, FDW-2041): each component's own settings against the
/// <c>ComponentTypes</c> catalogue, how loops nest, and that every variable a component names is one the graph or an enclosing loop declares.
/// </summary>
/// <remarks>
/// It reports; it never repairs. A component with a problem of its own is noted in <c>broken</c> so what follows from it is not
/// reported a second time. The order things run in is the stage of each component (FDW-2040): one that sets a variable runs before
/// one that reads it only when its stage is lower.
/// </remarks>
public static class GraphComponentValidator
{
    /// <summary>The stage a component runs in when it names none: the first.</summary>
    [PlatformDefault]
    private const int UnstagedStage = 0;

    /// <summary>Lists what is wrong with the graph's variables and components.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="graph">The stored graph.</param>
    /// <param name="broken">Receives the names of the components that have a problem of their own.</param>
    /// <param name="logger">The logger a condition's refusal is written to.</param>
    /// <returns>The problems, each with its path.</returns>
    public static IReadOnlyList<GraphProblem> Problems<TOwner>(IGraphPipelineConfiguration graph, HashSet<string> broken, ILogger<TOwner> logger)
    {
        var problems = new List<GraphProblem>();
        problems.AddRange(ParameterProblems(graph));
        problems.AddRange(VariableProblems(graph));
        problems.AddRange(OutputProblems(graph, logger));
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var component in graph.Components)
        {
            if (!names.Add(component.Name))
            {
                problems.Add(new GraphProblem(["components", component.Name], $"graph pipeline '{graph.Name}' has more than one component named '{component.Name}'"));
                broken.Add(component.Name);
            }

            // Why the load options only when the settings are sound: a destination that misses a setting is reported for that first.
            var own = ComponentSettings.Problems(component);
            if (own.Count == 0)
            {
                own = DestinationOptions.Problems(component, logger);
            }

            if (own.Count == 0)
            {
                own = [.. MappingProblems(graph, component)];
            }

            if (own.Count > 0)
            {
                broken.Add(component.Name);
                problems.AddRange(own);
                continue;
            }

            var before = problems.Count;
            problems.AddRange(PlaceProblems(graph, component));
            problems.AddRange(KindProblems(graph, component, logger));
            if (problems.Count > before)
            {
                broken.Add(component.Name);
            }
        }

        problems.AddRange(UnboundSourceParameterProblems(graph));
        problems.AddRange(ScriptTokenProblems(graph));
        problems.AddRange(SettingBindingRules.Problems(graph));
        return problems;
    }

    // The mappings on a component's inputs (FDW-2013): each names an input the component has and something is linked to; a union all maps every
    // input or none; and a mapping a run supplies as a list can only be for a component with one input, since the list names no input.
    private static IEnumerable<GraphProblem> MappingProblems(IGraphPipelineConfiguration graph, PipelineComponentConfiguration component)
    {
        var rows = component.Fields
            .Where(field => string.Equals(field.SettingName, ComponentTypeBase.MappingsSetting, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var inputs = ComponentShapes.Of(component, [.. graph.Links], graph.Components).Inputs;
        var path = new[] { "components", component.Name, "settings", ComponentTypeBase.MappingsSetting };
        if (ParameterSettings.IsBound(component, ComponentTypeBase.MappingsSetting) && inputs.Count != 1)
        {
            yield return new GraphProblem(path, $"component '{component.Name}' takes its mappings from a run parameter, which names no input, but it has {inputs.Count} inputs");
        }

        var mapped = rows.Select(row => row.InputName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var name in mapped.Where(name => name is null || !inputs.Contains(name, StringComparer.OrdinalIgnoreCase)))
        {
            yield return new GraphProblem(path, $"component '{component.Name}' maps the input '{name}', which it does not have or nothing is linked to");
        }

        var unmapped = inputs.Where(input => !mapped.Contains(input, StringComparer.OrdinalIgnoreCase)).ToList();
        if (mapped.Count > 0 && unmapped.Count > 0 && string.Equals(component.ComponentType, "UnionAll", StringComparison.OrdinalIgnoreCase))
        {
            yield return new GraphProblem(path, $"union all '{component.Name}' maps every input or none, but {string.Join(", ", unmapped.Select(input => $"'{input}'"))} is not mapped");
        }
    }

    // A source or destination may name what it reads or writes as a run parameter (FDW-1689), or as a variable the pipeline declares (FDW-1942);
    // so may a value of a SQL source's script parameters. The name must be a declared parameter, or a declared variable that no component changes: the
    // settings are read when the run starts, so a variable a component sets would be rendered with its starting value and the component ignored. The
    // exception is a setting that is read when its stage starts (FDW-1958, the physical path and name of a source): it may also name a variable
    // that a component of a lower stage sets.
    private static IEnumerable<GraphProblem> UnboundSourceParameterProblems(IGraphPipelineConfiguration graph)
    {
        var declared = new HashSet<string>(graph.Parameters.Select(parameter => parameter.Name), StringComparer.OrdinalIgnoreCase);
        var assigned = Building.GraphScope.AssignedVariables(graph);
        var fixedVariables = new HashSet<string>(
            graph.Variables.Select(variable => variable.Name).Where(name => !assigned.Contains(name)), StringComparer.OrdinalIgnoreCase);
        foreach (var component in graph.Components)
        {
            var texts = ParameterSettings.Of(component).Select(found => (found.Setting, found.Text, Late: false))
                .Concat(ParameterSettings.LateOf(component).Select(found => (found.Setting, found.Text, Late: true)))
                .Concat(component.Fields
                    .Where(field => string.Equals(field.SettingName, Building.ScriptParameters.Setting, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(field.ConstantText))
                    .Select(field => (Setting: Building.ScriptParameters.Setting, Text: field.ConstantText!, Late: false)))
                .Concat(ParameterSettings.MappingConstants(component).Select(field => (Setting: ComponentTypeBase.MappingsSetting, Text: field.ConstantText!, Late: true)));
            foreach (var (setting, text, late) in texts)
            {
                foreach (var name in VariableText.Names(text).Where(name => !declared.Contains(name) && !fixedVariables.Contains(name) && !(late && RunFacts.IsFact(name))))
                {
                    var isVariable = assigned.Contains(name) && graph.Variables.Any(variable => string.Equals(variable.Name, name, StringComparison.OrdinalIgnoreCase));
                    if (late && isVariable && SetBefore(graph, name, component))
                    {
                        continue;
                    }

                    yield return new GraphProblem(["components", component.Name, "settings", setting], SourceParameterReason(component.Name, setting, name, isVariable, late));
                }
            }
        }
    }

    // A SQL source's script may name $(Name) (FDW-1970): the name is a declared parameter or variable, and a variable a component sets is set by a component
    // of a lower stage than the source's own, because the script is rendered when the source's stage starts.
    private static IEnumerable<GraphProblem> ScriptTokenProblems(IGraphPipelineConfiguration graph)
    {
        var parameters = new HashSet<string>(graph.Parameters.Select(parameter => parameter.Name).Concat(RunFacts.Names), StringComparer.OrdinalIgnoreCase);
        var variables = new HashSet<string>(graph.Variables.Select(variable => variable.Name), StringComparer.OrdinalIgnoreCase);
        var assigned = Building.GraphScope.AssignedVariables(graph);
        foreach (var component in graph.Components.Where(component => ScriptTokens.Holds(component.ScriptText) && !IsAction(component)))
        {
            foreach (var name in ScriptTokens.Names(component.ScriptText!).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var path = new[] { "components", component.Name, "settings", "script" };
                if (!parameters.Contains(name) && !variables.Contains(name))
                {
                    yield return new GraphProblem(path, $"component '{component.Name}' names $({name}) in its script, but the pipeline declares no parameter or variable '{name}'");
                }
                else if (!parameters.Contains(name) && assigned.Contains(name) && !SetBefore(graph, name, component))
                {
                    yield return new GraphProblem(path, $"component '{component.Name}' names $({name}) in its script, but no component of a lower stage sets '{name}', so it would have only its starting value; give the component that sets '{name}' a lower stage than this one");
                }
            }
        }
    }

    private static string SourceParameterReason(string component, string setting, string name, bool isAssignedVariable, bool late) =>
        SourceParameterProblems.Of(isAssignedVariable, late).Reason(component, setting, name);

    private static bool IsAction(PipelineComponentConfiguration component) => ComponentTypes.ByName(component.ComponentType).IsAction;

    // Whether a component that runs before the given one sets the variable: it names it as the variable it sets or the one that keeps its result.
    private static bool SetBefore(IGraphPipelineConfiguration graph, string variable, PipelineComponentConfiguration reader) =>
        graph.Components.Any(other => !ReferenceEquals(other, reader)
            && (string.Equals(other.VariableName, variable, StringComparison.OrdinalIgnoreCase) || string.Equals(other.ResultVariable, variable, StringComparison.OrdinalIgnoreCase))
            && RunsBefore(graph, other, reader));

    /// <summary>Whether the first component has finished by the time the second starts: in the first place where their chains of loops differ, the first's stage is lower.</summary>
    /// <param name="graph">The stored graph.</param>
    /// <param name="first">The component that must have finished.</param>
    /// <param name="second">The component that starts after it.</param>
    /// <returns><see langword="true"/> when the first's stage is lower; a component inside a loop is never before the loop's own settings, nor after them.</returns>
    internal static bool RunsBefore(IGraphPipelineConfiguration graph, PipelineComponentConfiguration first, PipelineComponentConfiguration second)
    {
        var a = Chain(graph, first);
        var b = Chain(graph, second);
        for (var index = 0; index < Math.Min(a.Count, b.Count); index++)
        {
            if (ReferenceEquals(a[index], b[index]))
            {
                continue;
            }

            return (a[index].Stage ?? UnstagedStage) < (b[index].Stage ?? UnstagedStage);
        }

        return false;
    }

    // The loops that hold the component, outermost first, then the component itself.
    private static List<PipelineComponentConfiguration> Chain(IGraphPipelineConfiguration graph, PipelineComponentConfiguration component)
    {
        var chain = new List<PipelineComponentConfiguration> { component };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { component.Name };
        var current = component;
        while (current.ParentComponent is { } parentName && seen.Add(parentName))
        {
            var parent = graph.Components.FirstOrDefault(candidate => string.Equals(candidate.Name, parentName, StringComparison.OrdinalIgnoreCase));
            if (parent is null)
            {
                break;
            }

            chain.Insert(0, parent);
            current = parent;
        }

        return chain;
    }

    // A parameter has a name of its own among the parameters and the variables, a data type, and is not a name a run reserves.
    private static IEnumerable<GraphProblem> ParameterProblems(IGraphPipelineConfiguration graph)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var parameter in graph.Parameters)
        {
            string[] path = ["parameters", parameter.Name];
            if (string.IsNullOrWhiteSpace(parameter.Name))
            {
                yield return new GraphProblem(["parameters"], $"graph pipeline '{graph.Name}' declares a parameter with no name");
            }
            else if (!names.Add(parameter.Name))
            {
                yield return new GraphProblem(path, $"graph pipeline '{graph.Name}' declares the parameter '{parameter.Name}' more than once");
            }
            else if (graph.Variables.Any(variable => string.Equals(variable.Name, parameter.Name, StringComparison.OrdinalIgnoreCase)))
            {
                yield return new GraphProblem(path, $"'{parameter.Name}' is declared as both a parameter and a variable of graph pipeline '{graph.Name}'");
            }
            else if (RunFacts.IsFact(parameter.Name))
            {
                yield return new GraphProblem(path, $"'{parameter.Name}' is a name a run reserves, so a parameter cannot take it");
            }

            if (!GraphValues.TryRead(parameter.ParameterType, null, out _))
            {
                yield return new GraphProblem(path, $"parameter '{parameter.Name}' is declared as '{parameter.ParameterType}', which is not a data type");
            }

            foreach (var defaultProblem in DefaultProblems(parameter))
            {
                yield return defaultProblem;
            }
        }
    }

    // A parameter's default (FDW-1975) is the designer's text of the parameter's own type. A required parameter is always given, so it has none,
    // and a list has none yet.
    private static IEnumerable<GraphProblem> DefaultProblems(PipelineParameterConfiguration parameter)
    {
        if (parameter.DefaultText is not { } text)
        {
            yield break;
        }

        string[] path = ["parameters", parameter.Name, "defaultValue"];
        if (parameter.IsRequired)
        {
            yield return new GraphProblem(path, $"parameter '{parameter.Name}' is required and declares a default; a required parameter is always given, so make it optional or drop the default");
        }
        else if (parameter.IsList)
        {
            yield return new GraphProblem(path, $"parameter '{parameter.Name}' is a list and declares a default; a default is not supported for a list");
        }
        else if (!GraphValues.TryRead(parameter.ParameterType, text, out _))
        {
            yield return new GraphProblem(path, $"the default of parameter '{parameter.Name}' is not a value of the type '{parameter.ParameterType}'");
        }
    }

    // The outputs the graph gives back (FDW-6136): each is named once, is kept in a variable the graph declares and has the type of that variable, which is a data type. Nothing is read from the variable's type:
    // the output states its own, so a variable whose type changes later is a problem here and not a surprise in the run that reads it.
    private static IEnumerable<GraphProblem> OutputProblems<TOwner>(IGraphPipelineConfiguration graph, ILogger<TOwner> logger)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var output in graph.Outputs)
        {
            var variable = graph.Variables.FirstOrDefault(declared => string.Equals(declared.Name, output.VariableName, StringComparison.OrdinalIgnoreCase));
            if (!names.Add(output.Name))
            {
                yield return new GraphProblem(["outputs", output.Name], PipelineOutputLog<TOwner>.OutputNameDuplicate(logger, graph.Name, output.Name).Message);
            }
            else if (variable is null)
            {
                yield return new GraphProblem(["outputs", output.Name, "variable"], PipelineOutputLog<TOwner>.OutputVariableUnknown(logger, graph.Name, output.Name, output.VariableName).Message);
            }
            else if (ReferenceEquals(DataTypes.ByName(output.DataType), DataTypes.NotFound) || !string.Equals(variable.DataType, output.DataType, StringComparison.OrdinalIgnoreCase))
            {
                yield return new GraphProblem(["outputs", output.Name, "dataType"], PipelineOutputLog<TOwner>.OutputTypeMismatch(logger, graph.Name, output.Name, output.DataType, variable.Name, variable.DataType).Message);
            }
        }
    }

    private static IEnumerable<GraphProblem> VariableProblems(IGraphPipelineConfiguration graph)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var variable in graph.Variables)
        {
            if (!names.Add(variable.Name))
            {
                yield return new GraphProblem(["variables", variable.Name], $"graph pipeline '{graph.Name}' declares the variable '{variable.Name}' more than once");
            }
            else if (RunFacts.IsFact(variable.Name))
            {
                yield return new GraphProblem(["variables", variable.Name], $"'{variable.Name}' is a name a run reserves for a fact about the run, so a variable cannot take it");
            }
            else if (!GraphValues.TryRead(variable.DataType, variable.ValueText, out _))
            {
                yield return new GraphProblem(
                    ["variables", variable.Name],
                    $"variable '{variable.Name}' is declared as '{variable.DataType}', which is not a data type or cannot read the value '{variable.ValueText}'");
            }
        }
    }

    // Where the component sits: its parent exists and is a loop, the parents do not loop back, a component with a parent is not a loop's
    // body that holds nothing, and a loop has components in its body.
    private static IEnumerable<GraphProblem> PlaceProblems(IGraphPipelineConfiguration graph, PipelineComponentConfiguration component) =>
        ParentProblems(graph, component).Concat(HoldingProblems(graph, component));

    private static IEnumerable<GraphProblem> ParentProblems(IGraphPipelineConfiguration graph, PipelineComponentConfiguration component)
    {
        if (component.ParentComponent is not { } parentName)
        {
            yield break;
        }

        string[] path = ["components", component.Name, "parent"];
        var parent = graph.Components.FirstOrDefault(c => string.Equals(c.Name, parentName, StringComparison.OrdinalIgnoreCase));
        if (parent is null)
        {
            yield return new GraphProblem(path, $"component '{component.Name}' is in the body of '{parentName}', which is not a component of the graph");
        }
        else if (!ComponentTypes.ByName(parent.ComponentType).HoldsComponents)
        {
            yield return new GraphProblem(path, $"component '{component.Name}' is in the body of '{parentName}', which is a {parent.ComponentType} component and has no body");
        }
        else if (LoopsBack(graph, component))
        {
            yield return new GraphProblem(path, $"component '{component.Name}' is inside itself: its parents lead back to it");
        }
    }

    private static IEnumerable<GraphProblem> HoldingProblems(IGraphPipelineConfiguration graph, PipelineComponentConfiguration component)
    {
        var kind = ComponentTypes.ByName(component.ComponentType);
        if (kind.HoldsComponents && !graph.Components.Any(child => string.Equals(child.ParentComponent, component.Name, StringComparison.OrdinalIgnoreCase)))
        {
            yield return new GraphProblem(["components", component.Name], $"component '{component.Name}' of kind '{kind.Name}' has no components in its body");
        }
    }

    private static bool LoopsBack(IGraphPipelineConfiguration graph, PipelineComponentConfiguration component)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { component.Name };
        var current = component;
        while (current.ParentComponent is { } parentName)
        {
            if (!seen.Add(parentName))
            {
                return true;
            }

            var parent = graph.Components.FirstOrDefault(c => string.Equals(c.Name, parentName, StringComparison.OrdinalIgnoreCase));
            if (parent is null)
            {
                return false;
            }

            current = parent;
        }

        return false;
    }

    // What a kind's settings mean together, judged with the variables the component can see.
    private static IEnumerable<GraphProblem> KindProblems<TOwner>(IGraphPipelineConfiguration graph, PipelineComponentConfiguration component, ILogger<TOwner> logger)
    {
        var scope = VariablesInScope(graph, component);
        string[] settings = ["components", component.Name, "settings"];
        GraphProblem Problem(string setting, string reason) => new([.. settings, setting], reason);

        return LoopProblems(component, scope, logger, Problem)
            .Concat(SetVariableProblems(component, scope, Problem))
            .Concat(ExecuteProblems(component, scope, logger, Problem))
            .Concat(SendProblems(component, logger, Problem))
            .Concat(AskProblems(component, logger, Problem))
            .Concat(ReservedNameProblems(component, logger))
            .Concat(ExecuteSqlProblems(component, scope, Problem))
            .Concat(MaintenanceProblems(component, scope, logger, Problem))
            .Concat(ReadDataOptionsProblems(component, scope, Problem))
            .Concat(NotifyProblems(component, Problem))
            .Concat(ReadOnlyTargetProblems(graph, component, Problem))
            .Concat(BatchSizeProblems(component, Problem))
            .Concat(TargetKindProblems(component, scope, Problem));
    }

    private static IEnumerable<GraphProblem> LoopProblems<TOwner>(
        PipelineComponentConfiguration component, VariableScope scope, ILogger<TOwner> logger, Func<string, string, GraphProblem> problem)
    {
        if (component.ComponentType.Equals("ForLoop", StringComparison.OrdinalIgnoreCase) && component.StepValue == 0)
        {
            yield return problem("step", $"for loop '{component.Name}' steps by zero, which never reaches its end");
        }

        if (component.ComponentType.Equals("ForEach", StringComparison.OrdinalIgnoreCase) && !IsBound(component, "list") && (component.ListVariable is null || !scope.Contains(component.ListVariable)))
        {
            yield return problem("list", $"for each '{component.Name}' reads its list from '{component.ListVariable}', which is not a variable in scope");
        }

        // Why the while loop and the condition are judged here too (FDW-6134): they state a condition in the same words as a do while, and the loops keep the same stated most.
        var kind = ComponentTypes.ByName(component.ComponentType);
        if (kind is not (DoWhileComponentType or WhileComponentType or ConditionComponentType))
        {
            yield break;
        }

        if (kind is not ConditionComponentType && component.MaxIterations < 1)
        {
            yield return problem("maximum", $"{kind.Name} '{component.Name}' may run its components at most {component.MaxIterations} times, which is not at least one");
        }

        if (component.ConditionExpression is { } condition && FlowCondition.FromExpression(condition, logger) is { IsFailure: true } unreadable)
        {
            yield return problem("condition", $"{kind.Name} '{component.Name}' has a condition that cannot be read: {unreadable.CurrentMessage}");
        }
    }

    // No component changes a parameter the graph declared read-only: not a set variable component, and not a component that keeps its result in one.
    // What a container source states about the kind of thing it reads (FDW-3089), and what a destination states about what it writes (FDW-3193); any other component states none of it.
    private static IEnumerable<GraphProblem> TargetKindProblems(PipelineComponentConfiguration component, VariableScope scope, Func<string, string, GraphProblem> problem)
    {
        if (component.ComponentType.Equals("ContainerSource", StringComparison.OrdinalIgnoreCase))
        {
            return TargetKindRules.Problems(component).Select(found => problem(found.Field, found.Message)).Concat(FilesListProblems(component, scope, problem));
        }

        if (component.ComponentType.Equals("ContainerDestination", StringComparison.OrdinalIgnoreCase)
            || component.ComponentType.Equals("DataSetDestination", StringComparison.OrdinalIgnoreCase))
        {
            return TargetKindRules.WriteProblems(component).Select(found => problem(found.Field, found.Message));
        }

        return component.TargetKind is null && component.FilesList is null && component.SplitField is null
            ? []
            : [problem("targetKind", $"component '{component.Name}' is not a container source or a destination, so it states no targetKind, filesList or splitField")];
    }

    // The list of files a container source reads is a run parameter or a variable of the graph, or the variable of a for each that holds the source (FDW-3194).
    // A list the run names is judged when the run starts.
    private static IEnumerable<GraphProblem> FilesListProblems(PipelineComponentConfiguration component, VariableScope scope, Func<string, string, GraphProblem> problem)
    {
        if (component.FilesList is { } list && !IsBound(component, "filesList") && !scope.Contains(list))
        {
            yield return problem("filesList", $"container source '{component.Name}' reads its list of files from '{list}', which is not a run parameter or a variable in scope");
        }
    }

    // A for each that takes items in batches takes at least one a round (FDW-3086). A size the run names is judged when the run starts.
    private static IEnumerable<GraphProblem> BatchSizeProblems(PipelineComponentConfiguration component, Func<string, string, GraphProblem> problem)
    {
        if (component.ComponentType.Equals("ForEach", StringComparison.OrdinalIgnoreCase) && !IsBound(component, "batchSize") && component.BatchSize < 1)
        {
            yield return problem("batchSize", $"for each '{component.Name}' takes {component.BatchSize} items a round, which is not at least one");
        }
    }

    private static IEnumerable<GraphProblem> ReadOnlyTargetProblems(
        IGraphPipelineConfiguration graph, PipelineComponentConfiguration component, Func<string, string, GraphProblem> problem)
    {
        bool IsReadOnly(string? name) =>
            name is not null && graph.Parameters.Any(parameter => parameter.IsReadOnly && string.Equals(parameter.Name, name, StringComparison.OrdinalIgnoreCase));

        if (component.ComponentType.Equals("SetVariable", StringComparison.OrdinalIgnoreCase) && IsReadOnly(component.VariableName))
        {
            yield return problem("variable", $"Set variable '{component.Name}' sets '{component.VariableName}', which is a read-only parameter");
        }

        var keepsResult = component.ComponentType.Equals("ExecutePipeline", StringComparison.OrdinalIgnoreCase) || component.ComponentType.Equals("ExecuteSql", StringComparison.OrdinalIgnoreCase)
            || component.ComponentType.Equals("ReadDataOptions", StringComparison.OrdinalIgnoreCase);
        if (keepsResult && IsReadOnly(component.ResultVariable))
        {
            yield return problem("resultVariable", $"'{component.Name}' keeps its result in '{component.ResultVariable}', which is a read-only parameter");
        }
    }

    private static IEnumerable<GraphProblem> SetVariableProblems(
        PipelineComponentConfiguration component, VariableScope scope, Func<string, string, GraphProblem> problem)
    {
        if (!component.ComponentType.Equals("SetVariable", StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        if (!IsBound(component, "variable") && (component.VariableName is null || !scope.Contains(component.VariableName)))
        {
            yield return problem("variable", $"Set variable '{component.Name}' sets '{component.VariableName}', which is not a variable in scope");
        }

        // Why a Set variable with a transformation is judged apart (FDW-1957, FDW-2042): its value is the input of the calculation, so it must be
        // given and may name only variables in scope; its type is the transformation's, so a stated one has no meaning.
        if (component.TransformationName is { } transformation)
        {
            foreach (var calculationProblem in CalculationProblems(component, transformation, scope, problem))
            {
                yield return calculationProblem;
            }

            yield break;
        }

        if (component.ConstantType is null)
        {
            yield return problem("valueType", $"Set variable '{component.Name}' gives no data type for its value, and names no transformation to give one");
        }
        else if (!GraphValues.TryRead(component.ConstantType, component.ConstantText, out _))
        {
            yield return problem("value", $"Set variable '{component.Name}' gives '{component.ConstantText}' as a value of the type '{component.ConstantType}', which cannot read it");
        }

        if (component.Parameters.Count > 0)
        {
            yield return problem("parameters", $"Set variable '{component.Name}' gives transformation parameters and names no transformation");
        }
    }

    private static IEnumerable<GraphProblem> CalculationProblems(
        PipelineComponentConfiguration component, string transformation, VariableScope scope, Func<string, string, GraphProblem> problem)
    {
        if (component.ConstantType is not null)
        {
            yield return problem("valueType", $"Set variable '{component.Name}' applies '{transformation}', which gives the type of the value; a data type is not given with it");
        }

        if (component.ConstantText is null)
        {
            yield return problem("value", $"Set variable '{component.Name}' applies '{transformation}' and gives no value to apply it to");
        }

        foreach (var name in VariableText.Names(component.ConstantText ?? string.Empty).Where(reference => !scope.Contains(reference)))
        {
            yield return problem("value", $"Set variable '{component.Name}' reads '{name}', which is not a variable in scope");
        }

        foreach (var transformationProblem in TransformationProblems(component, transformation, problem))
        {
            yield return transformationProblem;
        }

        foreach (var parameterProblem in ParameterProblems(component, scope, problem))
        {
            yield return parameterProblem;
        }
    }

    private static IEnumerable<GraphProblem> TransformationProblems(
        PipelineComponentConfiguration component, string transformation, Func<string, string, GraphProblem> problem)
    {
        if (TransformationTypes.ByName(transformation) is not FieldTransformationBase transformer)
        {
            yield return problem("transformation", $"Set variable '{component.Name}' applies '{transformation}', which is not a registered field transformation");
            yield break;
        }

        foreach (var required in transformer.ExpectedParameters.Where(definition => definition.IsRequired))
        {
            if (!component.Parameters.Any(parameter => string.Equals(parameter.ParameterName, required.Name, StringComparison.Ordinal)))
            {
                yield return problem("parameters", $"Set variable '{component.Name}' applies '{transformation}' without its required parameter '{required.Name}'");
            }
        }
    }

    // A Send component's payload (FDW-6138): its type is one of NotificationPayloadTypes, its fields are the type's and every field the type requires is stated.
    private static IEnumerable<GraphProblem> SendProblems<TOwner>(PipelineComponentConfiguration component, ILogger<TOwner> logger, Func<string, string, GraphProblem> problem)
    {
        if (!component.ComponentType.Equals("Send", StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        var type = DecisionTests.StatedText(component, SendComponentType.PayloadTypeSetting);
        if (type is null)
        {
            if (component.Parameters.Count > 0)
            {
                yield return problem(SendComponentType.FieldsSetting, FlowLog<TOwner>.NotificationFieldsNeedAType(logger, component.Name).Message);
            }

            yield break;
        }

        var found = NotificationPayloadTypes.ByName(type);
        if (ReferenceEquals(found, NotificationPayloadTypes.NotFound))
        {
            yield return problem(SendComponentType.PayloadTypeSetting, FlowLog<TOwner>.NotificationPayloadTypeUnknown(logger, component.Name, type).Message);
            yield break;
        }

        foreach (var parameter in component.Parameters.Where(parameter => !found.Fields.Any(field => string.Equals(field.Name, parameter.ParameterName, StringComparison.Ordinal))))
        {
            yield return problem(SendComponentType.FieldsSetting, FlowLog<TOwner>.NotificationPayloadFieldUnknown(logger, component.Name, parameter.ParameterName, found.Name).Message);
        }

        foreach (var field in found.Fields.Where(field => field.IsRequired && !component.Parameters.Any(parameter => string.Equals(parameter.ParameterName, field.Name, StringComparison.Ordinal))))
        {
            yield return problem(SendComponentType.FieldsSetting, FlowLog<TOwner>.NotificationPayloadFieldMissing(logger, component.Name, field.Name, found.Name).Message);
        }
    }

    // The claim of an answered step (FDW-6142) is made under a component name that starts with AnswerRequests.ClaimNamePrefix, in the claims of the asking run's chain: a component of any graph named so
    // could have its own claim taken for it, so the name is refused.
    private static IEnumerable<GraphProblem> ReservedNameProblems<TOwner>(PipelineComponentConfiguration component, ILogger<TOwner> logger)
    {
        if (component.Name.StartsWith(AnswerRequests.ClaimNamePrefix, StringComparison.OrdinalIgnoreCase))
        {
            yield return new GraphProblem(["components", component.Name], AnswerRequestLog<TOwner>.ComponentNameReserved(logger, component.Name, AnswerRequests.ClaimNamePrefix).Message);
        }
    }

    // An Ask component's request (FDW-6142): its kind is one of the answer request kinds, a choice states options and a question states none, and no argument is named like the parameter the answer goes to.
    private static IEnumerable<GraphProblem> AskProblems<TOwner>(PipelineComponentConfiguration component, ILogger<TOwner> logger, Func<string, string, GraphProblem> problem)
    {
        if (!component.ComponentType.Equals("Ask", StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        if (DecisionTests.StatedText(component, AskComponentType.KindSetting) is { } kind)
        {
            var found = AnswerRequestKinds.ByName(kind);
            if (ReferenceEquals(found, AnswerRequestKinds.NotFound))
            {
                yield return problem(AskComponentType.KindSetting, AnswerRequestLog<TOwner>.KindUnknown(logger, component.Name, kind).Message);
            }
            else
            {
                var options = DecisionTests.StatedText(component, AskComponentType.OptionsSetting) is { } listed ? AskComponentType.OptionsOf(listed).Count : 0;
                if (found.AnswerMustBeAnOption && options == 0)
                {
                    yield return problem(AskComponentType.OptionsSetting, AnswerRequestLog<TOwner>.ChoiceNeedsOptions(logger, component.Name).Message);
                }

                if (!found.AnswerMustBeAnOption && options > 0)
                {
                    yield return problem(AskComponentType.OptionsSetting, AnswerRequestLog<TOwner>.QuestionTakesNoOptions(logger, component.Name).Message);
                }
            }
        }

        var answerParameter = DecisionTests.StatedText(component, AskComponentType.AnswerParameterSetting);
        foreach (var parameter in component.Parameters.Where(parameter => answerParameter is not null && string.Equals(parameter.ParameterName, answerParameter, StringComparison.OrdinalIgnoreCase)))
        {
            yield return problem(AskComponentType.ArgumentsSetting, AnswerRequestLog<TOwner>.ArgumentNamedLikeTheAnswer(logger, component.Name, parameter.ParameterName).Message);
        }
    }

    // What the problems of an Execute pipeline step call the pipeline it starts: the one its author stated, or the one a variable names.
    private static string TargetText(PipelineComponentConfiguration component)
        => component.TargetPipeline is { Length: > 0 } stated
            ? $"'{stated}'"
            : $"the pipeline the variable '{DecisionTests.StatedText(component, ExecutePipelineComponentType.TargetVariableSetting)}' names";

    // The pipeline is stated once: by its author or by a variable, and a variable names one of a list the component states.
    private static IEnumerable<GraphProblem> TargetProblems<TOwner>(PipelineComponentConfiguration component, ILogger<TOwner> logger, Func<string, string, GraphProblem> problem)
    {
        var variable = DecisionTests.StatedText(component, ExecutePipelineComponentType.TargetVariableSetting);
        if ((component.TargetPipeline is { Length: > 0 }) == (variable is not null))
        {
            yield return problem("pipeline", FlowLog<TOwner>.ExecutePipelineTargetAmbiguous(logger, component.Name, variable is null ? "neither" : "both").Message);
        }
        else if (variable is not null && DecisionTests.StatedText(component, ExecutePipelineComponentType.TargetsSetting) is null)
        {
            yield return problem(ExecutePipelineComponentType.TargetsSetting, FlowLog<TOwner>.ExecutePipelineTargetsMissing(logger, component.Name).Message);
        }
    }

    // The outputs of the started pipeline an Execute pipeline step reads into variables (FDW-6136): each line is an output name and a variable, the variable is one in scope, and the step waits for the pipeline.
    // The output's own type is the started pipeline's to state; it is checked against the variable's when the step runs.
    private static IEnumerable<GraphProblem> ExecuteOutputProblems<TOwner>(
        PipelineComponentConfiguration component, VariableScope scope, ILogger<TOwner> logger, Func<string, string, GraphProblem> problem)
    {
        if (DecisionTests.StatedText(component, ExecutePipelineComponentType.OutputsSetting) is not { } mapped)
        {
            yield break;
        }

        if (!ExecutePipelineComponentType.TryReadOutputs(mapped, out var map))
        {
            yield return problem(ExecutePipelineComponentType.OutputsSetting, PipelineOutputLog<TOwner>.OutputMapMalformed(logger, component.Name, mapped).Message);
            yield break;
        }

        if (map.Count > 0 && component.AwaitCompletion is not true)
        {
            yield return problem(ExecutePipelineComponentType.OutputsSetting, PipelineOutputLog<TOwner>.OutputsNeedAwait(logger, component.Name).Message);
        }

        foreach (var pair in map.Where(pair => !scope.Contains(pair.Value)))
        {
            yield return problem(ExecutePipelineComponentType.OutputsSetting, $"execute pipeline '{component.Name}' keeps the output '{pair.Key}' in '{pair.Value}', which is not a variable in scope");
        }
    }

    // The run point an Execute pipeline step starts at is one the platform has, and one that fires on failure sits at the top of the pipeline.
    private static IEnumerable<GraphProblem> ExecuteRunPointProblems(PipelineComponentConfiguration component, Func<string, string, GraphProblem> problem)
    {
        if (component.RunPoint is { } runPoint)
        {
            var point = RunPoints.ByName(runPoint);
            if (ReferenceEquals(point, RunPoints.NotFound))
            {
                yield return problem("runPoint", $"execute pipeline '{component.Name}' starts at '{runPoint}', which is not a run point");
            }
            else if (point.FiresOnFailure && component.ParentComponent is not null)
            {
                yield return problem("runPoint", $"execute pipeline '{component.Name}' starts on failure but sits inside '{component.ParentComponent}'; a component that starts on failure sits at the top of the pipeline");
            }
        }
    }

    private static IEnumerable<GraphProblem> ExecuteProblems<TOwner>(
        PipelineComponentConfiguration component, VariableScope scope, ILogger<TOwner> logger, Func<string, string, GraphProblem> problem)
    {
        if (!component.ComponentType.Equals("ExecutePipeline", StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        // The pipeline is stated once, by its author or by a variable (FDW-6135), and a variable names one of a list the component states.
        var target = TargetText(component);
        foreach (var targetProblem in TargetProblems(component, logger, problem))
        {
            yield return targetProblem;
        }

        if (component.AwaitCompletion is true && component.FailOnChildFailure is null)
        {
            yield return problem("failOnChildFailure", $"execute pipeline '{component.Name}' waits for {target} but does not state whether it fails when that pipeline fails");
        }

        if (component.AwaitCompletion is false && (component.ResultVariable is not null || component.FailOnChildFailure is not null))
        {
            yield return problem("awaitCompletion", $"execute pipeline '{component.Name}' does not wait for {target}, so it has no result to keep or to fail on");
        }

        if (component.ResultVariable is { } result && !scope.Contains(result))
        {
            yield return problem("resultVariable", $"execute pipeline '{component.Name}' keeps its result in '{result}', which is not a variable in scope");
        }

        foreach (var outputProblem in ExecuteOutputProblems(component, scope, logger, problem))
        {
            yield return outputProblem;
        }

        foreach (var runPointProblem in ExecuteRunPointProblems(component, problem))
        {
            yield return runPointProblem;
        }

        foreach (var parameterProblem in ParameterProblems(component, scope, problem))
        {
            yield return parameterProblem;
        }
    }

    // Execute SQL: the variable that keeps the rows affected is one in scope, and the parameters are given once and name only
    // variables in scope.
    // A maintenance step (FDW-10373): the variables it reads and sets are in scope, and its settings make a command that finds no problem in them.
    private static IEnumerable<GraphProblem> MaintenanceProblems(
        PipelineComponentConfiguration component, VariableScope scope, ILogger logger, Func<string, string, GraphProblem> problem)
    {
        if (FlowStepBuilders.ByName(component.ComponentType) is not MaintenanceFlowStepBuilderBase builder)
        {
            yield break;
        }

        if (component.ResultVariable is { } result && !scope.Contains(result))
        {
            yield return problem("resultVariable", $"'{component.Name}' keeps the number of rows it deleted in '{result}', which is not a variable in scope");
        }

        foreach (var name in VariableText.Names(component.BackupDestination ?? string.Empty).Where(name => !scope.Contains(name)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            yield return problem("destination", $"'{component.Name}' reads '{name}' in its destination, which is not a parameter or variable in scope");
        }

        var settings = builder.Check(component, logger.ForOwner<FlowBuildContext>());
        if (!settings.IsSuccess)
        {
            yield return Refused(component, settings);
        }
    }

    private static GraphProblem Refused(PipelineComponentConfiguration component, Result refusal) => new(["components", component.Name], refusal.Messages[0].Message);

    private static IEnumerable<GraphProblem> ExecuteSqlProblems(
        PipelineComponentConfiguration component, VariableScope scope, Func<string, string, GraphProblem> problem)
    {
        if (!component.ComponentType.Equals("ExecuteSql", StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        if (component.ResultVariable is { } result && !scope.Contains(result))
        {
            yield return problem("resultVariable", $"execute SQL '{component.Name}' keeps the rows it affected in '{result}', which is not a variable in scope");
        }

        foreach (var name in ScriptTokens.Names(component.ScriptText ?? string.Empty).Where(token => !scope.Contains(token)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            yield return problem("script", $"execute SQL '{component.Name}' names $({name}) in its script, which is not a parameter or variable in scope");
        }

        foreach (var parameterProblem in ParameterProblems(component, scope, problem))
        {
            yield return parameterProblem;
        }
    }

    // Read data options (FDW-5347, FDW-6344): the variable that keeps the list is one in scope, and the most rows it may read is at least one.
    private static IEnumerable<GraphProblem> ReadDataOptionsProblems(
        PipelineComponentConfiguration component, VariableScope scope, Func<string, string, GraphProblem> problem)
    {
        if (!component.ComponentType.Equals("ReadDataOptions", StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        if (component.ResultVariable is { } result && !scope.Contains(result))
        {
            yield return problem("resultVariable", $"read data options '{component.Name}' keeps its list in '{result}', which is not a variable in scope");
        }

        if (component.MaxRows < 1)
        {
            yield return problem("maxRows", $"read data options '{component.Name}' may read at most {component.MaxRows} rule value rows, which is not at least one");
        }
    }

    // Notify: the run point is one the platform has, a component that fires on failure sits at the top of the pipeline (the pipeline
    // fires it when the run ends in failure, and it reaches only the components it holds directly), and the message names only variables
    // a run has.
    private static IEnumerable<GraphProblem> NotifyProblems(PipelineComponentConfiguration component, Func<string, string, GraphProblem> problem)
    {
        if (!component.ComponentType.Equals("Notify", StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        if (component.RunPoint is { } runPoint)
        {
            var point = RunPoints.ByName(runPoint);
            if (ReferenceEquals(point, RunPoints.NotFound))
            {
                yield return problem("runPoint", $"notify '{component.Name}' fires at '{runPoint}', which is not a run point");
            }
            else if (point.FiresOnFailure && component.ParentComponent is not null)
            {
                yield return problem("runPoint", $"notify '{component.Name}' fires on failure but sits inside '{component.ParentComponent}'; a component that fires on failure sits at the top of the pipeline");
            }
        }

        if (component.NotificationMessage is { } message && NotifyTemplate.Unknown(message) is { Count: > 0 } unknown)
        {
            yield return problem("message", $"notify '{component.Name}' has a message that uses unknown variables [{string.Join(", ", unknown)}]; a run has [{NotifyTemplate.Reserved}]");
        }
    }

    private static IEnumerable<GraphProblem> ParameterProblems(
        PipelineComponentConfiguration component, VariableScope scope, Func<string, string, GraphProblem> problem)
    {
        var parameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var parameter in component.Parameters)
        {
            if (!parameters.Add(parameter.ParameterName))
            {
                yield return problem("parameters", $"component '{component.Name}' gives the parameter '{parameter.ParameterName}' twice");
            }

            foreach (var name in VariableText.Names(parameter.ValueText).Where(reference => !scope.Contains(reference)))
            {
                yield return problem("parameters", $"the parameter '{parameter.ParameterName}' of '{component.Name}' names the variable '{name}', which is not in scope");
            }
        }
    }

    // The graph's variables and parameters and the counters or elements of every loop that holds the component.
    private static VariableScope VariablesInScope(IGraphPipelineConfiguration graph, PipelineComponentConfiguration component)
    {
        var scope = new VariableScope();
        foreach (var name in graph.Variables.Select(variable => variable.Name).Concat(graph.Parameters.Select(parameter => parameter.Name)).Concat(RunFacts.Names))
        {
            scope.Add(name);
        }

        // Why the run's facts only for Execute pipeline with a run point: it is the one component whose parameter values may name them (FDW-2043).
        if (component.ComponentType.Equals("ExecutePipeline", StringComparison.OrdinalIgnoreCase) && component.RunPoint is not null)
        {
            foreach (var fact in NotifyVariables.All())
            {
                scope.Add(fact.Name);
            }
        }

        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { component.Name };
        var current = component;
        while (current.ParentComponent is { } parentName && visited.Add(parentName))
        {
            var parent = graph.Components.FirstOrDefault(c => string.Equals(c.Name, parentName, StringComparison.OrdinalIgnoreCase));
            if (parent is null)
            {
                break;
            }

            var isLoop = parent.ComponentType.Equals("ForLoop", StringComparison.OrdinalIgnoreCase) || parent.ComponentType.Equals("ForEach", StringComparison.OrdinalIgnoreCase);
            if (isLoop && parent.VariableName is { } loopVariable)
            {
                scope.Add(loopVariable);
            }
            else if (isLoop && IsBound(parent, "variable"))
            {
                // Why open: the loop's variable is chosen by the run, so what is in scope inside it is known only when the run starts.
                scope.IsOpen = true;
            }

            current = parent;
        }

        return scope;
    }

    // Whether a component's setting takes its value from a run parameter; the checks that need the value wait for the run.
    private static bool IsBound(PipelineComponentConfiguration component, string setting) =>
        component.SettingBindings.Any(binding => string.Equals(binding.SettingName, setting, StringComparison.OrdinalIgnoreCase));

    /// <summary>Lists what a kind's settings mean together, judged with the component's real names: the check a run makes after it has put the values of its parameters on the component.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="graph">The stored graph.</param>
    /// <param name="component">The component as the run builds it, with its bound settings given their values.</param>
    /// <param name="logger">The logger a condition's refusal is written to.</param>
    /// <returns>The problems, each with its path.</returns>
    public static IReadOnlyList<GraphProblem> ComponentProblems<TOwner>(IGraphPipelineConfiguration graph, PipelineComponentConfiguration component, ILogger<TOwner> logger)
    {
        return [.. KindProblems(graph, component, logger)];
    }
}
