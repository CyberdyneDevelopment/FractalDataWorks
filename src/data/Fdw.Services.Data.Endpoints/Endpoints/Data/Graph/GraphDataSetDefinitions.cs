using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Services.Data.Results;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Builds the parts of a Graph data set from what a create or update request states (FDW-5287): the fields out, the graph, and the intended sources,
/// each refused by its own coded result and none given a value the request left out.
/// </summary>
internal static class GraphDataSetDefinitions
{
    /// <summary>Checks the classifications and types the fields out state, by the rules every data set's fields follow.</summary>
    [ReturnsResultCodes(20003, 21002, 21004)]
    internal static Result ValidateFields(IEnumerable<int> classifications, IList<GraphFieldOutRequest>? fields, ILogger logger)
    {
        var classified = DataClassificationValidator.Validate(classifications, logger);
        if (classified.IsFailure || fields is null) return classified;

        return DataSetQueryHelper.ValidateFieldTypes([.. fields.Select(AsField)], logger);
    }

    /// <summary>Sets the fields out of a graph: the shared field rules (a new field states its nullability and whether it is filterable), then what feeds each.</summary>
    [ReturnsResultCodes(20017, 21035, 21430, 31431, 90002, 91010)]
    [ReturnsResultCodeRange(20046, 20047)]
    internal static Result Fields(
        IGraphDataSetConfiguration graph, IList<GraphFieldOutRequest> fields, DataSetRequestValues values, GraphDataSetStamp stamp, ILogger logger)
    {
        // A new field states whether callers may filter on it; the shared mapping reads it as stated, so a field that leaves it out is refused here.
        foreach (var field in fields)
        {
            var filterable = values.Required(field.IsFilterable, "field", field.Name, "isFilterable");
            if (!filterable.HasSucceeded(out _)) return filterable.PassUp();
        }

        var mapped = DataSetQueryHelper.MapFields([.. fields.Select(AsField)], graph.Fields, values, keepsUnsent: false);
        if (!mapped.HasSucceeded(out var mappedValue)) return mapped.PassUp();

        if (fields.FirstOrDefault(f => (f.FedByComponent is null) != (f.FedByField is null)) is { } half)
        {
            return Failure.From(DataServiceResultCodes.ByName("GraphDataSetFieldFedByIncomplete"), logger, ResultDetails.Create("field", half.Name, "dataSet", graph.Name));
        }

        // The shared type's setter replaces the stored fields out with a copy of each, so what a field keeps that the shared type has no member for is taken first.
        var keptNotes = graph.GraphFields.GroupBy(f => f.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Notes, StringComparer.Ordinal);
        graph.Fields = mappedValue!;
        foreach (var stored in graph.GraphFields)
        {
            var stated = fields.First(f => string.Equals(f.Name, stored.Name, StringComparison.Ordinal));
            stored.FedByComponent = stated.FedByComponent;
            stored.FedByField = stated.FedByField;
            var notes = Notes(graph.Name, stated, keptNotes.GetValueOrDefault(stored.Name), stamp, logger);
            if (!notes.HasSucceeded(out var notesValue)) return notes.PassUp();
            stored.Notes = notesValue!;
        }

        return Result.Succeeded();
    }

    /// <summary>Sets the components and links of a graph from the payload shapes a graph pipeline states.</summary>
    /// <remarks>
    /// The payload is read by the reader a graph pipeline uses, so a component's kind and settings mean what they mean there; its refusal of a
    /// setting or a kind that does not exist is the answer. A kind a data set graph refuses is refused by name, and then a setting a Graph component
    /// cannot hold is refused by name, never dropped.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result Body(
        IGraphDataSetConfiguration graph, IList<GraphComponentPayload> components, IList<GraphLinkPayload> links, ILogger logger)
    {
        // A kind a data set graph refuses is refused as that kind, whatever else the component states or leaves out.
        foreach (var component in components)
        {
            var kind = GraphDataSetRefusals.CheckKind(graph.Name, component.Name, component.Kind, logger);
            if (!kind.IsSuccess) return kind;
        }

        var problems = new List<GraphProblem>();
        var read = GraphPayloadReader.ReadDraft(new GraphPayload { Name = graph.Name, Components = components, Links = links }, Guid.CreateVersion7(), problems, logger);
        if (!read.HasSucceeded(out var readValue) || readValue is null) return read.PassUp();
        if (problems.Count > 0) return GraphRefusal.Of<bool>(problems[0].Reason, logger).WithoutValue();

        graph.Components = [.. readValue.Components.Select(GraphDataSetComponents.Read)];
        graph.Links = [.. readValue.Links.Select(link => new GraphDataSetLinkConfiguration
        {
            Id = link.Id, FromComponent = link.FromComponent, FromOutput = link.FromOutput, ToComponent = link.ToComponent, ToInput = link.ToInput,
        })];

        var refused = GraphDataSetRefusals.Check(graph, logger);
        if (!refused.IsSuccess) return refused;

        foreach (var component in readValue.Components)
        {
            if (GraphDataSetComponents.UnsupportedSettings(component) is [var setting, ..])
            {
                return Failure.From(DataServiceResultCodes.ByName("GraphDataSetSettingNotSupported"), logger, ResultDetails.Create("component", component.Name, "dataSet", graph.Name, "setting", setting));
            }
        }

        return Result.Succeeded();
    }

    /// <summary>Sets what the body of a create request states of a data set's fields out, graph and fields-out end, in the order saving runs them.</summary>
    /// <remarks>The first refusal is answered. It is the one place the create route and the check of the save-agreement build the data set from a body.</remarks>
    /// <param name="graph">The data set being built.</param>
    /// <param name="request">The body of the create request.</param>
    /// <param name="values">The request's values, for a member the kind declares a default for.</param>
    /// <param name="stamp">Who makes the change and when: the author of each new note.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success, or the first refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static Result Apply(GraphDataSetConfiguration graph, CreateGraphDataSetRequest request, DataSetRequestValues values, GraphDataSetStamp stamp, ILogger logger)
    {
        var steps = new Func<Result>[]
        {
            () => Fields(graph, request.FieldsOut, values, stamp, logger),
            () => Body(graph, request.Components, request.Links, logger),
            () => FieldsOut(graph, request.FieldsOutComponent, request.FieldsOutOutput, logger),
            () => Strategy(graph, request.FederationStrategy, logger),
        };
        foreach (var step in steps)
        {
            var done = step();
            if (!done.IsSuccess) return done;
        }

        return Result.Succeeded();
    }

    /// <summary>Sets the federation strategy the data set's reads across data stores run under (FDW-6970), when the request states one.</summary>
    /// <remarks>
    /// Left out keeps the stored one; empty takes it away, so the FDW-level default applies; a name must be a registered <c>FederationStrategies</c>
    /// member, as a Federated data set's must.
    /// </remarks>
    [ReturnsResultCodes(20003)]
    internal static Result Strategy(IGraphDataSetConfiguration graph, string? stated, ILogger logger)
    {
        if (stated is null)
        {
            return Result.Succeeded();
        }

        if (stated.Length == 0)
        {
            graph.FederationStrategy = null;
            return Result.Succeeded();
        }

        if (ReferenceEquals(FederationStrategies.ByName(stated), FederationStrategies.NotFound))
        {
            return Failure.From(DataSetsResultCodes.FederationStrategyInvalid, logger, ResultDetails.Create("name", graph.Name, "federationStrategy", stated));
        }

        graph.FederationStrategy = stated;
        return Result.Succeeded();
    }

    /// <summary>Sets which component and output carry the fields out, when the request states them, and checks every field out against it.</summary>
    /// <remarks>Both are stated or neither; one left out keeps the stored one. Every field that names a component names this one.</remarks>
    [ReturnsResultCodeRange(21076, 21077)]
    internal static Result FieldsOut(IGraphDataSetConfiguration graph, string? component, string? output, ILogger logger)
    {
        if ((component is null) != (output is null))
        {
            return Failure.From(DataServiceResultCodes.ByName("GraphDataSetFieldsOutIncomplete"), logger, ResultDetails.Create("dataSet", graph.Name));
        }

        if (component is not null)
        {
            graph.FieldsOutComponent = component;
            graph.FieldsOutOutput = output;
        }

        return graph.GraphFields.FirstOrDefault(f => f.FedByComponent is not null && !string.Equals(f.FedByComponent, graph.FieldsOutComponent, StringComparison.Ordinal)) is { } elsewhere
            ? Failure.From(DataServiceResultCodes.ByName("GraphDataSetFieldFedByElsewhere"), logger, ResultDetails.Create("field", elsewhere.Name, "dataSet", graph.Name, "fedBy", elsewhere.FedByComponent).With("fieldsOut", graph.FieldsOutComponent))
            : Result.Succeeded();
    }

    /// <summary>Sets the intended sources of an abstract graph; a graph that has components states none.</summary>
    /// <remarks>
    /// The list replaces the stored one. An item that carries the id of a stored intended source keeps its id, author and time; one that carries none is new, with an id
    /// the server mints; an id that matches no stored one is refused by name.
    /// </remarks>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> Intents<TOwner>(
        IGraphDataSetConfiguration graph, IList<GraphIntendedSourceRequest> intended, IDataSetConfigurationProvider dataSets, GraphDataSetStamp stamp, ILogger<TOwner> logger, CancellationToken ct)
    {
        if (graph.Components.Count > 0 && intended.Count > 0)
        {
            return Failure.From(DataServiceResultCodes.ByName("GraphDataSetIntentOnBoundGraph"), logger, ResultDetails.Create("dataSet", graph.Name));
        }

        var kept = graph.Intents;
        var made = new List<GraphDataSetIntentConfiguration>(intended.Count);
        foreach (var (source, ordinal) in intended.Select((source, ordinal) => (source, ordinal)))
        {
            var intent = await Intent(graph.Name, source, ordinal, kept, dataSets, stamp, logger, ct).ConfigureAwait(false);
            if (!intent.HasSucceeded(out var intentValue)) return intent.PassUp();

            made.Add(intentValue!);
        }

        graph.Intents = made;
        return Result.Succeeded();
    }

    /// <summary>Makes one intended source from what a request states, giving it the id, author and time of the stored one it names, or new ones.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<GraphDataSetIntentConfiguration>> Intent<TOwner>(
        string dataSet, GraphIntendedSourceRequest source, int ordinal, IList<GraphDataSetIntentConfiguration> kept, IDataSetConfigurationProvider dataSets,
        GraphDataSetStamp stamp, ILogger<TOwner> logger, CancellationToken ct)
    {
        var stored = StoredIntent(source, kept, stamp);
        if (source.Id is { } named && stored is null && stamp.Saves)
        {
            return Failure.From(DataServiceResultCodes.ByName("GraphDataSetIntendedSourceNotFound"), logger, ResultDetails.Create("source", named.ToString("D"), "dataSet", dataSet));
        }

        var written = Written(stored is null, stored?.AuthorUserId, stored?.AuthoredAt, dataSet, stamp, logger);
        if (!written.HasSucceeded(out var writtenValue)) return written.PassUp<GraphDataSetIntentConfiguration>();

        var intent = new GraphDataSetIntentConfiguration
        {
            Id = stored is null ? Guid.CreateVersion7() : stored.Id, IntentKind = source.Kind, DataStoreName = source.DataStore, SourceDataSetName = source.DataSet,
            Note = source.Note, Ordinal = ordinal, AuthorUserId = writtenValue.By, AuthoredAt = writtenValue.At,
        };

        if (!GraphIntentKinds.ByName(source.Kind).NamesDataSet || string.IsNullOrWhiteSpace(source.DataSet)) return Result<GraphDataSetIntentConfiguration>.Succeeded(intent);

        var found = await dataSets.Get(source.DataSet, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue)) return found.PassUp<GraphDataSetIntentConfiguration>();
        if (foundValue is null) return Failure.From(DataSetEndpointLog<TOwner>.DataSetNotFound(logger, source.DataSet));

        intent.SourceDataSetId = foundValue.Id;
        return Result<GraphDataSetIntentConfiguration>.Succeeded(intent);
    }

    // The stored intended source a request item names by id; none when it names none, and none for a check, which resolves no id.
    private static GraphDataSetIntentConfiguration? StoredIntent(GraphIntendedSourceRequest source, IList<GraphDataSetIntentConfiguration> kept, GraphDataSetStamp stamp)
        => source.Id is { } id && stamp.Saves ? kept.FirstOrDefault(intent => intent.Id == id) : null;

    // The notes a request sends replace the field's; one left out keeps the stored ones (none for a new field). The position is the order.
    [ReturnsResultCodes(21430, 31431, 91010)]
    private static Result<List<GraphDataSetFieldNoteConfiguration>> Notes(
        string dataSet, GraphFieldOutRequest stated, IList<GraphDataSetFieldNoteConfiguration>? kept, GraphDataSetStamp stamp, ILogger logger)
    {
        if (stated.Notes is not { } sent) return Result<List<GraphDataSetFieldNoteConfiguration>>.Succeeded([.. kept ?? []]);

        var made = new List<GraphDataSetFieldNoteConfiguration>(sent.Count);
        foreach (var (note, ordinal) in sent.Select((note, ordinal) => (note, ordinal)))
        {
            var one = Note(dataSet, stated.Name, note, ordinal, kept ?? [], stamp, logger);
            if (!one.HasSucceeded(out var oneValue)) return one.PassUp<List<GraphDataSetFieldNoteConfiguration>>();

            made.Add(oneValue!);
        }

        return Result<List<GraphDataSetFieldNoteConfiguration>>.Succeeded(made);
    }

    // A note that carries the id of a stored note keeps its id, author and time (and who answered it and when, until it is answered again or not at all); one that carries
    // none is new. An id that matches no stored note is refused, never made into a new note.
    [ReturnsResultCodes(21430, 31431, 91010)]
    private static Result<GraphDataSetFieldNoteConfiguration> Note(
        string dataSet, string field, GraphFieldNoteRequest note, int ordinal, IList<GraphDataSetFieldNoteConfiguration> kept, GraphDataSetStamp stamp, ILogger logger)
    {
        var stored = note.Id is { } id && stamp.Saves ? kept.FirstOrDefault(k => k.Id == id) : null;
        if (note.Id is { } named && stored is null && stamp.Saves)
        {
            return Failure.From(DataServiceResultCodes.ByName("GraphDataSetNoteNotFound"), logger, ResultDetails.Create("note", named.ToString("D"), "field", field, "dataSet", dataSet));
        }

        var written = Written(stored is null, stored?.AuthorUserId, stored?.AuthoredAt, dataSet, stamp, logger);
        if (!written.HasSucceeded(out var writtenValue)) return written.PassUp<GraphDataSetFieldNoteConfiguration>();

        // Answered now when it was not before; a note answered before keeps who answered it and when, and one that is not answered has neither.
        var answered = note.IsAnswered
            ? Written(stored is not { IsAnswered: true }, stored?.AnsweredByUserId, stored?.AnsweredAt, dataSet, stamp, logger)
            : Result<StampedBy>.Succeeded(new StampedBy(null, null));
        if (!answered.HasSucceeded(out var answeredValue)) return answered.PassUp<GraphDataSetFieldNoteConfiguration>();

        return Result<GraphDataSetFieldNoteConfiguration>.Succeeded(new GraphDataSetFieldNoteConfiguration
        {
            Id = stored is null ? Guid.CreateVersion7() : stored.Id, NoteKind = note.Kind, Body = note.Body, IsAnswered = note.IsAnswered, Ordinal = ordinal,
            AuthorUserId = writtenValue.By, AuthoredAt = writtenValue.At, AnsweredByUserId = answeredValue.By, AnsweredAt = answeredValue.At,
        });
    }

    // Who did a thing and when: what is stored when it was done before, and the caller and now when it is done now. A check stamps nothing.
    [ReturnsResultCodes(21430, 91010)]
    private static Result<StampedBy> Written(bool doneNow, Guid? storedBy, DateTimeOffset? storedAt, string dataSet, GraphDataSetStamp stamp, ILogger logger)
    {
        if (!doneNow) return Result<StampedBy>.Succeeded(new StampedBy(storedBy, storedAt));

        var author = stamp.Author(dataSet, logger);
        return !author.HasSucceeded(out var authorValue)
            ? author.PassUp<StampedBy>()
            : Result<StampedBy>.Succeeded(new StampedBy(authorValue, stamp.Saves ? stamp.Now : null));
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct StampedBy(Guid? By, DateTimeOffset? At);

    private static CreateDataSetFieldRequest AsField(GraphFieldOutRequest f) => new()
    {
        Name = f.Name, Description = f.Description, ClassificationId = f.ClassificationId, DatumTypeId = f.DatumTypeId, DataType = f.DataType,
        IsNullable = f.IsNullable, IsKey = f.IsKey, IsRequired = f.IsRequired, IsIndexed = f.IsIndexed, IsFilterable = f.IsFilterable, MaxLength = f.MaxLength,
        CalculationName = f.CalculationName, IsJoinKey = f.IsJoinKey, Role = f.Role, Ordinal = f.Ordinal,
    };
}
