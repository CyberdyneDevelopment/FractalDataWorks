using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fdw.Conventions;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Graphs.Tools;
using Fdw.Services.Etl.Transforms;
using Fdw.Services.Pipelines.Clients.Abstractions;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Reads a graph the API states into the stored configuration (FDW-1396).
/// </summary>
/// <remarks>
/// It reads settings by what the component catalogue says each setting is, so a kind the catalogue lists is readable with no
/// change here. It refuses what it cannot place: a kind that is not in the catalogue, a setting the kind does not list, or a
/// value of the wrong JSON type. It states nothing for a setting the request leaves out; whether a missing one is required is
/// the graph check's to say, so there is one place that says it.
/// </remarks>
public static class GraphPayloadReader
{
    /// <summary>Reads a graph that is to be saved, whose field mappings name no transformation.</summary>
    /// <param name="payload">What the API states.</param>
    /// <param name="id">The pipeline's durable id.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The stored configuration, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<GraphPipelineConfiguration> Read(GraphPayload payload, Guid id, ILogger logger) =>
        Read(payload, id, StageChains.None.Ids, logger);

    /// <summary>Reads a graph that is to be saved.</summary>
    /// <param name="payload">What the API states.</param>
    /// <param name="id">The pipeline's durable id.</param>
    /// <param name="transformationIds">The id of each transformation the field mappings of its tools name, by name (see <see cref="GraphChainLookup"/>).</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The stored configuration, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<GraphPipelineConfiguration> Read(GraphPayload payload, Guid id, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)
    {
        // One refusal that names every value a save requires and the request leaves out, as the check lists every problem (FDW-6521).
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(payload.Name))
        {
            missing.Add("name");
        }

        if (payload.IsEnabled is null)
        {
            missing.Add("isEnabled");
        }

        if (payload.LinkCapacity is null)
        {
            missing.Add("linkCapacity");
        }

        if (payload.MaxParallelRuns is null)
        {
            missing.Add("maxParallelRuns");
        }

        if (string.IsNullOrWhiteSpace(payload.OverflowBehavior))
        {
            missing.Add("overflowBehavior");
        }

        if (missing.Count > 0)
        {
            return GraphRefusal.Of<GraphPipelineConfiguration>($"the graph does not state {string.Join(", ", missing)}", logger);
        }

        var placed = Place(payload, id, null, transformationIds, logger);
        if (!placed.HasSucceeded(out var placedValue) || placedValue is null)
        {
            return placed;
        }

        // The type a save states, and the values that type requires, judged by the one method the draft and the update use too (FDW-6718).
        var judged = GraphPipelineTypeJudgment.Judge(placedValue, NullLogger<GraphPipelineConfiguration>.Instance);
        return judged.Count == 0
            ? placed
            : Failure.From(judged);
    }

    /// <summary>
    /// Reads a graph that is only being checked and judges the type it states as a save does (FDW-6718). A draft may leave the type out: then it is read as it was, and
    /// <paramref name="notes"/> receives a coded note that the requirements of the type were not judged, so an answer of "valid" cannot hide it.
    /// </summary>
    /// <param name="payload">What the API states.</param>
    /// <param name="id">The pipeline's durable id.</param>
    /// <param name="problems">Receives each thing the draft states that could not be read, and each thing wrong with the type it states.</param>
    /// <param name="notes">Receives the note that no type was stated, when none was.</param>
    /// <param name="logger">The logger the refusal writes its line to, when nothing of the draft can be placed.</param>
    /// <returns>The stored configuration, or the refusal when nothing of the draft can be placed.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<GraphPipelineConfiguration> ReadDraft(GraphPayload payload, Guid id, List<GraphProblem> problems, List<IGenericMessage> notes, ILogger logger) =>
        ReadDraft(payload, id, problems, notes, StageChains.None.Ids, logger);

    /// <summary>Reads a graph that is only being checked, resolving the transformations its field mappings name, and judges the type it states.</summary>
    /// <param name="payload">What the API states.</param>
    /// <param name="id">The pipeline's durable id.</param>
    /// <param name="problems">Receives each thing the draft states that could not be read, and each thing wrong with the type it states.</param>
    /// <param name="notes">Receives the note that no type was stated, when none was.</param>
    /// <param name="transformationIds">The id of each transformation the field mappings of its tools name, by name (see <see cref="GraphChainLookup"/>).</param>
    /// <param name="logger">The logger the refusal writes its line to, when nothing of the draft can be placed.</param>
    /// <returns>The stored configuration, or the refusal when nothing of the draft can be placed.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<GraphPipelineConfiguration> ReadDraft(
        GraphPayload payload, Guid id, List<GraphProblem> problems, List<IGenericMessage> notes, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)
    {
        var read = Place(payload, id, problems, transformationIds, logger);
        if (!read.HasSucceeded(out var readValue) || readValue is null)
        {
            return read;
        }

        if (string.IsNullOrWhiteSpace(payload.Implementation))
        {
            notes.Add(GraphImplementationLog<GraphPipelineConfiguration>.TypeRequirementsNotJudged(NullLogger<GraphPipelineConfiguration>.Instance));
            return read;
        }

        foreach (var message in GraphPipelineTypeJudgment.Judge(readValue, NullLogger<GraphPipelineConfiguration>.Instance))
        {
            problems.Add(new GraphProblem(["implementation"], message.Message));
        }

        return read;
    }

    /// <summary>
    /// Reads a graph that is only being checked. What a save requires and a check lists as a problem is left unstated, not filled
    /// in: a missing link capacity reads as zero, which the check reports, and the enabled flag, which the check does not judge,
    /// reads as off.
    /// </summary>
    /// <remarks>
    /// Why a draft collects what it cannot read instead of refusing the first thing: a person fills a pipeline in a setting at a time,
    /// and a half-finished setting (a sort field row with no field) must not hide the fields every other port can still show. What
    /// cannot be read is listed as a problem at its place and left out of the draft. A save still refuses the first such thing.
    /// </remarks>
    /// <param name="payload">What the API states.</param>
    /// <param name="id">The pipeline's durable id.</param>
    /// <param name="problems">Receives each thing the draft states that could not be read, with where it is.</param>
    /// <param name="logger">The logger the refusal writes its line to, when nothing of the draft can be placed.</param>
    /// <returns>The stored configuration, or the refusal when nothing of the draft can be placed.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<GraphPipelineConfiguration> ReadDraft(GraphPayload payload, Guid id, List<GraphProblem> problems, ILogger logger) =>
        ReadDraft(payload, id, problems, StageChains.None.Ids, logger);

    /// <summary>Reads a graph that is only being checked, resolving the transformations its field mappings name.</summary>
    /// <param name="payload">What the API states.</param>
    /// <param name="id">The pipeline's durable id.</param>
    /// <param name="problems">Receives each thing the draft states that could not be read, with where it is.</param>
    /// <param name="transformationIds">The id of each transformation the field mappings of its tools name, by name (see <see cref="GraphChainLookup"/>).</param>
    /// <param name="logger">The logger the refusal writes its line to, when nothing of the draft can be placed.</param>
    /// <returns>The stored configuration, or the refusal when nothing of the draft can be placed.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<GraphPipelineConfiguration> ReadDraft(
        GraphPayload payload, Guid id, List<GraphProblem> problems, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)
    {
        return Place(payload, id, problems, transformationIds, logger);
    }

    [ConventionOverride(MaxCyclomaticComplexity = 21)]
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<GraphPipelineConfiguration> Place(
        GraphPayload payload, Guid id, List<GraphProblem>? problems, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)
    {
        var named = !string.IsNullOrWhiteSpace(payload.Name);
        if (!named && problems is null)
        {
            return GraphRefusal.Of<GraphPipelineConfiguration>("the graph has no name", logger);
        }

        if (!named)
        {
            problems?.Add(new GraphProblem(["name"], "the graph has no name"));
        }

        var graph = new GraphPipelineConfiguration
        {
            Id = id,
            Name = named ? payload.Name : string.Empty,
            Implementation = payload.Implementation ?? string.Empty,
            ClaimKeyTemplate = payload.ClaimKeyTemplate,
            HalfDoneRule = payload.HalfDoneRule,
            MaxRunSeconds = payload.MaxRunSeconds,
            MaxSteps = payload.MaxSteps,
            IsEnabled = payload.IsEnabled == true,
            Description = payload.Description,
            LinkCapacity = payload.LinkCapacity is { } capacity ? capacity : 0,
            RequireApprovalToRun = payload.RequireApprovalToRun,
            MaxParallelRuns = payload.MaxParallelRuns is { } parallel ? parallel : 0,
            OverflowBehavior = payload.OverflowBehavior is { } overflow ? overflow : string.Empty,
            DelayedStartSeconds = payload.DelayedStartSeconds,
            DelayedStartTimeOfDay = payload.DelayedStartTimeOfDay,
            DelayedStartTimeZoneId = payload.DelayedStartTimeZoneId,
            IsTemplate = payload.IsTemplate,
            TemplateName = payload.TemplateName,
            TemplateVersion = payload.TemplateVersion,
        };

        foreach (var variable in payload.Variables)
        {
            graph.Variables.Add(new PipelineVariableConfiguration { Name = variable.Name, DataType = variable.DataType, ValueText = variable.Value });
        }

        foreach (var output in payload.Outputs)
        {
            graph.Outputs.Add(new PipelineOutputConfiguration { Name = output.Name, VariableName = output.VariableName, DataType = output.DataType });
        }

        foreach (var parameter in payload.Parameters)
        {
            graph.Parameters.Add(new PipelineParameterConfiguration
            {
                Name = parameter.Name, ParameterType = parameter.DataType, IsRequired = parameter.IsRequired, IsReadOnly = parameter.IsReadOnly,
                IsList = parameter.IsList, ShowsValue = parameter.ShowsValue, DefaultText = parameter.DefaultValue, Description = parameter.Description,
            });
        }

        // The order the components run in is the stage each states, so the place in the list means nothing.
        foreach (var component in payload.Components)
        {
            var read = ReadComponent(component, problems, transformationIds, logger);
            if (!read.HasSucceeded(out var readValue) || readValue is null)
            {
                return read.PassUp<GraphPipelineConfiguration>();
            }

            graph.Components.Add(readValue);
        }

        foreach (var link in payload.Links)
        {
            graph.Links.Add(new PipelineLinkConfiguration
            {
                FromComponent = link.From.Component,
                FromOutput = link.From.Node,
                ToComponent = link.To.Component,
                ToInput = link.To.Node,
            });
        }

        foreach (var dropped in payload.Dropped)
        {
            graph.DroppedOutputs.Add(new PipelineDroppedOutputConfiguration { ComponentName = dropped.Component, OutputName = dropped.Node });
        }

        for (var position = 0; position < payload.IntendedFlows.Count; position++)
        {
            graph.IntendedFlows.Add(IntendedFlow(payload.IntendedFlows[position], position));
        }

        return Result<GraphPipelineConfiguration>.Succeeded(graph);
    }

    // An id the payload states is kept, so a flow that is stated again is the same flow; one that states none is a new flow.
    internal static PipelineIntendedFlowConfiguration IntendedFlow(GraphIntendedFlowPayload flow, int position) => new()
    {
        Id = flow.Id is { } stated && stated != Guid.Empty ? stated : Guid.CreateVersion7(),
        Direction = flow.Direction,
        TargetKind = flow.TargetKind,
        DataSetName = flow.DataSet,
        DataStoreName = flow.DataStore,
        PathName = flow.Path,
        ContainerName = flow.Container,
        Note = flow.Note,
        Ordinal = position,
    };

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result<PipelineComponentConfiguration> ReadComponent(
        GraphComponentPayload payload, List<GraphProblem>? problems, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)
    {
        var kind = ComponentTypes.ByName(payload.Kind);
        if (ReferenceEquals(kind, ComponentTypes.NotFound))
        {
            return GraphRefusal.Of<PipelineComponentConfiguration>(
                $"component '{payload.Name}' is of kind '{payload.Kind}', which is not a component kind", logger);
        }

        var component = new PipelineComponentConfiguration
        {
            Name = payload.Name,
            ComponentType = kind.Name,
            ParentComponent = payload.Parent,
            LayoutX = payload.Layout?.X,
            LayoutY = payload.Layout?.Y,
        };

        var toolMembers = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, raw) in payload.Settings)
        {
            var read = ReadNamedSetting(payload.Name, kind, component, toolMembers, (name, raw), problems, transformationIds, logger);
            if (!read.IsSuccess)
            {
                return read.PassUp<PipelineComponentConfiguration>();
            }
        }

        var staged = ReadStage(payload.Name, kind, component, toolMembers, problems, transformationIds, logger);
        return !staged.IsSuccess
            ? staged.PassUp<PipelineComponentConfiguration>()
            : Result<PipelineComponentConfiguration>.Succeeded(component);
    }

    // One setting of a component. A setting that cannot be read is a refusal of the save; in a draft it is a problem listed and the
    // read goes on, so the rest of the component is still described.
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result ReadNamedSetting(
        string componentName,
        IComponentType kind,
        PipelineComponentConfiguration component,
        Dictionary<string, JsonElement> toolMembers,
        (string Name, object? Value) stated,
        List<GraphProblem>? problems,
        IReadOnlyDictionary<string, Guid> transformationIds,
        ILogger logger)
    {
        var value = SettingValueShapes.Of(stated.Value).ToElement(stated.Value, JsonOptions);
        var setting = kind.Settings.FirstOrDefault(s => string.Equals(s.Name, stated.Name, StringComparison.OrdinalIgnoreCase));
        if (setting is null)
        {
            var notTaken = $"component '{componentName}' of kind '{kind.Name}' states the setting '{stated.Name}', which the kind does not take";
            return Noted(problems, () => GraphRefusal.Of<bool>(notTaken, logger).WithoutValue(), ["components", componentName, "settings", stated.Name], notTaken);
        }

        var absent = value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined;

        // A tool's stage members are not stored one by one: they make up the one stage the tool holds, read after the settings.
        if (kind is StageToolComponentTypeBase tool && tool.MemberNames.Contains(setting.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (!absent)
            {
                var bound = BoundStageList(component, setting, value);
                toolMembers[setting.Name] = bound.HasValue ? bound.Value : value;
            }

            return Result.Succeeded();
        }

        var read = absent ? Result.Succeeded() : ReadSetting(kind, component, setting, value, transformationIds, logger);
        return !read.IsFailure
            ? read
            : Noted(
                problems,
                () => GraphRefusal.From<bool>(read, logger).WithoutValue(),
                ["components", componentName, "settings", setting.Name],
                PipelineProblems.ReasonOf(read.CurrentMessage, "reading the setting"));
    }

    // A stage member that is a list a run supplies (FDW-1745): { "parameter": "Name" } is kept as a binding on the component, and the stage is
    // read with a one-item placeholder in its place so the kind's own checks pass; the placeholder is cleared from the stage once it is read.
    private static JsonElement? BoundStageList(PipelineComponentConfiguration component, StageMember setting, JsonElement value)
    {
        if (!SettingBindingRules.IsStageListKind(setting.Kind) || GraphSettingValue.ParameterOf(value) is not { } parameter)
        {
            return null;
        }

        component.SettingBindings.Add(new PipelineComponentSettingBindingConfiguration { SettingName = setting.Name, ParameterName = parameter });
        return StageListPlaceholder(setting.Kind);
    }

    // What a stage kind's own checks accept in place of the list: a key column for a Distinct, a field and a direction for a Sort.
    private static JsonElement StageListPlaceholder(string settingKind) =>
        string.Equals(settingKind, "SortFieldList", StringComparison.Ordinal)
            ? JsonSerializer.SerializeToElement(new[] { new { field = PlaceholderColumn, direction = "Ascending" } }, JsonOptions)
            : JsonSerializer.SerializeToElement(new { keyColumns = new[] { PlaceholderColumn } }, JsonOptions);

    // Empties the stage lists whose columns come from a parameter, so the stored stage holds none of the placeholder.
    private static void ClearBoundStageLists(PipelineComponentConfiguration component, StageToolComponentTypeBase tool, PipelineTransformConfiguration stage)
    {
        foreach (var binding in component.SettingBindings)
        {
            if (SettingBindingRules.ListSetting(tool, binding.SettingName) is not { } list || !SettingBindingRules.IsStageListKind(list.Kind))
            {
                continue;
            }

            if (string.Equals(list.Kind, "SortFieldList", StringComparison.Ordinal))
            {
                stage.SortFields = [];
            }
            else
            {
                stage.GroupByFields = [];
            }
        }
    }

    // The one stage a tool holds, read from the members the tool states.
    [ReturnsResultCodes(20003, 91010)]
    private static Result ReadStage(
        string componentName,
        IComponentType kind,
        PipelineComponentConfiguration component,
        Dictionary<string, JsonElement> toolMembers,
        List<GraphProblem>? problems,
        IReadOnlyDictionary<string, Guid> transformationIds,
        ILogger logger)
    {
        if (kind is not StageToolComponentTypeBase stageTool || toolMembers.Count == 0)
        {
            return Result.Succeeded();
        }

        var staged = ReadToolStage(component, stageTool, toolMembers, transformationIds, logger);
        // Why the path holds the setting only when the tool states one member: a refused stage is refused as a whole, and the one
        // member stated is the one it is about.
        return staged.IsFailure ? NotedStage(problems, staged, ToolPath(componentName, toolMembers), logger) : staged;
    }

    [ReturnsResultCodes(20003, 91010)]
    [ReturnsCodesOfArgument(nameof(refused))]
    private static Result NotedStage(List<GraphProblem>? problems, Result refused, string[] path, ILogger logger) =>
        Noted(problems, () => GraphRefusal.From<bool>(refused, logger).WithoutValue(), path, PipelineProblems.ReasonOf(refused.CurrentMessage, "reading the stage"));

    // A save is refused at the first problem. A draft lists it and goes on. The refusal is made only for a save: it writes a log line, and a draft
    // that lists a half-filled setting is not a failed request, so it must leave no error line for each setting it lists.
    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(refusal))]
    private static Result Noted(List<GraphProblem>? problems, Func<Result> refusal, string[] path, string reason)
    {
        if (problems is null)
        {
            return refusal();
        }

        problems.Add(new GraphProblem(path, reason));
        return Result.Succeeded();
    }

    private static string[] ToolPath(string component, Dictionary<string, JsonElement> members) =>
        members.Count == 1 ? ["components", component, "settings", members.Keys.First()] : ["components", component, "settings"];

    // Why a declared setting is read before the list settings: a setting a component type from another package declares holds one value, which no column holds (FDW-6133).
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result ReadSetting(
        IComponentType kind, PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger) =>
        ComponentSettingBindings.IsDeclared(kind, setting)
            ? ReadDeclared(component, setting.Name, value, logger)
            : ReadByKind(component, setting, value, transformationIds, logger);

    // A kind of setting that has a reader of its own is read by it; any other kind holds a single value.
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result ReadByKind(
        PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger) =>
        ReferenceEquals(SettingReaders.ByKind(setting.Kind), SettingReaders.NotFound)
            ? ReadScalar(component, setting.Name, value, logger)
            : SettingReaders.ByKind(setting.Kind).Read(component, setting, value, transformationIds, logger);

    [ReturnsResultCodes(20003)]
    private static Result ReadScalar(PipelineComponentConfiguration component, string name, JsonElement value, ILogger logger)
    {
        var binding = ComponentSettingBindings.Find(name);
        if (binding is null)
        {
            return Refused(component, name, "has no place to be stored", logger);
        }

        if (GraphSettingValue.ParameterOf(value) is { } parameter)
        {
            component.SettingBindings.Add(new PipelineComponentSettingBindingConfiguration { SettingName = binding.Name, ParameterName = parameter });
            return Result.Succeeded();
        }

        var typed = GraphSettingValue.Read(binding.Kind, value);
        if (typed is null)
        {
            return Refused(component, name, $"must be {GraphSettingValue.Article(binding.Kind)}, or {{ \"parameter\": \"Name\" }} to take it from a run parameter", logger);
        }

        binding.Set(component, typed);
        return Result.Succeeded();
    }

    // A declared setting (FDW-6133): its value as invariant text. What the text must read as, and whether it may name variables as {{Name}}, is judged against
    // the component type with the rest of the graph.
    [ReturnsResultCodes(20003)]
    private static Result ReadDeclared(PipelineComponentConfiguration component, string name, JsonElement value, ILogger logger)
    {
        if (GraphSettingValue.InvariantText(value) is not { } text)
        {
            return Refused(component, name, "must be a single value; a setting read when the step runs may name variables in its text as {{Name}}", logger);
        }

        component.DeclaredSettings.Add(new PipelineComponentSettingConfiguration { SettingName = name, ValueText = text });
        return Result.Succeeded();
    }

    // The values an Execute pipeline, Execute SQL or Set variable component gives its parameters: a list of a name and a value as text.
    [ReturnsResultCodes(20003)]
    internal static Result ReadParameters(PipelineComponentConfiguration component, string name, JsonElement value, ILogger logger)
    {
        var parameters = value.ValueKind == JsonValueKind.Array
            ? JsonSerializer.Deserialize<List<GraphComponentParameterPayload>>(value.GetRawText(), JsonOptions)
            : null;
        if (parameters is null)
        {
            return Refused(component, name, "must be a list of parameters, each with a name and a value", logger);
        }

        foreach (var parameter in parameters)
        {
            component.Parameters.Add(new PipelineComponentParameterConfiguration { ParameterName = parameter.Name, ValueText = parameter.Value });
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodes(20003)]
    internal static Result ReadColumns(PipelineComponentConfiguration component, string name, JsonElement value, ILogger logger)
    {
        if (GraphSettingValue.ParameterOf(value) is { } parameter)
        {
            component.SettingBindings.Add(new PipelineComponentSettingBindingConfiguration { SettingName = name, ParameterName = parameter });
            return Result.Succeeded();
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            return Refused(component, name, "must be a list of column names, or { \"parameter\": \"Name\" } to take the list from a list run parameter", logger);
        }

        var ordinal = 0;
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not { Length: > 0 } column || string.IsNullOrWhiteSpace(column))
            {
                return Refused(component, name, "must be a list of column names", logger);
            }

            component.Columns.Add(new PipelineComponentColumnConfiguration
            {
                SettingName = name, Ordinal = ordinal++, ColumnName = column,
            });
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodes(20003)]
    internal static Result ReadSplitOutputs(PipelineComponentConfiguration component, string name, JsonElement value, ILogger logger)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            return Refused(component, name, "must be a list of outputs, each with a name and a filter", logger);
        }

        var outputs = JsonSerializer.Deserialize<List<GraphSplitOutputPayload>>(value.GetRawText(), JsonOptions);
        if (outputs is null)
        {
            return Refused(component, name, "must be a list of outputs, each with a name and a filter", logger);
        }

        for (var ordinal = 0; ordinal < outputs.Count; ordinal++)
        {
            component.SplitOutputs.Add(new PipelineComponentSplitOutputConfiguration
            {
                Ordinal = ordinal, OutputName = outputs[ordinal].Name, FilterExpression = outputs[ordinal].Filter,
            });
        }

        return Result.Succeeded();
    }

    // The value sources are stated as the load step states them (a target column and its source), so a destination takes what the load
    // step took. A column with no source is refused here, naming the column.
    [ReturnsResultCodes(20003)]
    internal static Result ReadValueSources(PipelineComponentConfiguration component, string name, JsonElement value, ILogger logger)
    {
        const string shape = "must be a list of target columns, each with the source of its value";
        if (value.ValueKind != JsonValueKind.Array)
        {
            return Refused(component, name, shape, logger);
        }

        var sources = JsonSerializer.Deserialize<List<PipelineLoadColumnSource>>(value.GetRawText(), JsonOptions);
        if (sources is null)
        {
            return Refused(component, name, shape, logger);
        }

        for (var ordinal = 0; ordinal < sources.Count; ordinal++)
        {
            var entry = sources[ordinal];
            if (entry?.Source is not { } source)
            {
                return Refused(component, name, $"gives the column '{entry?.Column}' no source for its value", logger);
            }

            component.ValueSources.Add(ValueSourceOf(ordinal, entry.Column, source));
        }

        return Result.Succeeded();
    }

    private static PipelineComponentValueSourceConfiguration ValueSourceOf(int ordinal, string column, PipelineLoadValueSource source) =>
        new()
        {
            Ordinal = ordinal,
            ColumnName = column,
            SourceKind = source.Kind,
            SequenceName = source.SequenceName,
            SequenceSchema = source.Schema,
            SequenceDatabase = source.Database,
            ConstantValue = source.Value,
            ConstantDataType = source.ValueType,
            OrderColumns =
            [
                .. source.OrderBy.Select((orderColumn, order) => new PipelineComponentValueSourceColumnConfiguration { Ordinal = order, ColumnName = orderColumn }),
            ],
        };

    // A tool holds one stage of the kind it is. The stage is stated as a stage of a pipeline is (a name, an operation type, the members
    // that kind takes) and is mapped by the one mapper a pipeline's stages go through, as a stage of a pipeline of type Graph, so a
    // kind that does not run on a graph is refused there with the message every refused stage gets.
    [ReturnsResultCodes(20003)]
    private static Result ReadToolStage(
        PipelineComponentConfiguration component, StageToolComponentTypeBase tool, Dictionary<string, JsonElement> members, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)
    {
        // Why isEnabled is stated here: a tool on the canvas runs, and the way to stop it is to take it off. That is what a tool is in
        // the graph model, not a default standing in for a choice: a graph has no disabled tool, so the console has no switch to send
        // (FDW-3931; fdw-collections-guard on FDW-3823). A stage outside a graph states its own isEnabled or is refused.
        var stated = new JsonObject
        {
            ["name"] = component.Name,
            ["operationType"] = tool.StageKind,
            ["isEnabled"] = true,
        };
        foreach (var (name, value) in members)
        {
            stated[name] = JsonNode.Parse(value.GetRawText());
        }

        var request = stated.Deserialize<CreatePipelineTransformRequest>(JsonOptions);
        if (request is null)
        {
            return Refused(component, tool.StageKind, "is not a stage this kind can read", logger);
        }

        var mapped = PipelineTransformConfigurationMapper.Map([request], NullLogger<GraphPipelineConfiguration>.Instance, transformationIds);
        if (!mapped.HasSucceeded(out var mappedValue) || mappedValue is null)
        {
            return RefusedStage(component, tool.StageKind, mapped, logger);
        }

        foreach (var stage in mappedValue)
        {
            ClearBoundStageLists(component, tool, stage);
            component.Stages.Add(stage);
        }

        return Result.Succeeded();
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    // The one column a bound stage list is read with, so the stage kind's own checks pass; it is cleared from the stage and never stored.
    private const string PlaceholderColumn = "bound-by-parameter";

    [ReturnsResultCodes(20003)]
    private static Result Refused(PipelineComponentConfiguration component, string setting, string reason, ILogger logger) =>
        GraphRefusal.Of<bool>($"component '{component.Name}' setting '{setting}' {reason}", logger).WithoutValue();

    // The mapper's own reason, without the stage name its message starts with.
    [ReturnsResultCodes(20003)]
    private static Result RefusedStage(PipelineComponentConfiguration component, string setting, Result<List<PipelineTransformConfiguration>> mapped, ILogger logger) =>
        Refused(
            component,
            setting,
            PipelineProblems.ReasonOf(mapped.Details?.GetValue<string>("Reason") is { Length: > 0 } reason ? reason : mapped.CurrentMessage, "reading the stage"),
            logger);
}
