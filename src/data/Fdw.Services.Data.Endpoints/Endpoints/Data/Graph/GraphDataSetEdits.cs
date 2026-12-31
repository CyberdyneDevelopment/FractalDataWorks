using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>The steps the routes that work on one note or one intended source of a Graph data set share (FDW-5452): load it whole, find the part, save it.</summary>
/// <remarks>
/// A part that does not exist is refused by its own coded result and never made: a field, a note and an intended source are each found by name or by stable id.
/// Saving is the update every other change to a data set takes, so a change is versioned like any other.
/// </remarks>
internal static class GraphDataSetEdits
{
    /// <summary>Loads a Graph data set whole; one that does not exist is not found, and one of another kind is refused with its own code.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<GraphDataSetConfiguration>> Load<TOwner>(IDataSetConfigurationProvider dataSets, string name, ILogger<TOwner> logger, CancellationToken ct)
    {
        var loaded = await dataSets.Get(name, ConfigurationLevels.WholeAggregate, ct).ConfigureAwait(false);
        if (!loaded.HasSucceeded(out var loadedValue)) return loaded.PassUp<GraphDataSetConfiguration>();
        if (loadedValue is null) return Failure.From(DataSetEndpointLog<TOwner>.DataSetNotFound(logger, name));

        return loadedValue is GraphDataSetConfiguration graph
            ? Result<GraphDataSetConfiguration>.Succeeded(graph)
            : Failure.From(DataServiceResultCodes.ByName("GraphDataSetNotGraph"), logger, ResultDetails.Create("dataSet", name, "implementation", loadedValue.Implementation));
    }

    /// <summary>Saves a Graph data set the way the update of every data set does.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> Save<TOwner>(IDataSetConfigurationProvider dataSets, GraphDataSetConfiguration graph, ILogger<TOwner> logger, CancellationToken ct)
    {
        DataSetEndpointLog<TOwner>.UpdatingDataSet(logger, graph.Name);
        var saved = await dataSets.Update(graph, "DataSet", graph.Implementation, graph.Name, ct).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            DataSetEndpointLog<TOwner>.DataSetUpdateFailed(logger, graph.Name, "Save failed");
            return saved;
        }

        DataSetEndpointLog<TOwner>.DataSetUpdated(logger, graph.Name);
        return saved;
    }

    /// <summary>Finds a field out by name.</summary>
    [ReturnsResultCodes(31430)]
    internal static Result<GraphDataSetFieldConfiguration> Field(GraphDataSetConfiguration graph, string field, ILogger logger)
        => graph.GraphFields.FirstOrDefault(f => string.Equals(f.Name, field, StringComparison.Ordinal)) is { } found
            ? Result<GraphDataSetFieldConfiguration>.Succeeded(found)
            : Failure.From(DataServiceResultCodes.ByName("GraphDataSetFieldNotFound"), logger, ResultDetails.Create("field", field, "dataSet", graph.Name));

    /// <summary>Finds a note of a field out by its stable id.</summary>
    [ReturnsResultCodes(31431)]
    internal static Result<GraphDataSetFieldNoteConfiguration> Note(GraphDataSetConfiguration graph, GraphDataSetFieldConfiguration field, Guid noteId, ILogger logger)
        => field.Notes.FirstOrDefault(n => n.Id == noteId) is { } found
            ? Result<GraphDataSetFieldNoteConfiguration>.Succeeded(found)
            : Failure.From(DataServiceResultCodes.ByName("GraphDataSetNoteNotFound"), logger, ResultDetails.Create("note", noteId.ToString("D"), "field", field.Name, "dataSet", graph.Name));

    /// <summary>Finds an intended source by its stable id.</summary>
    [ReturnsResultCodes(31432)]
    internal static Result<GraphDataSetIntentConfiguration> IntendedSource(GraphDataSetConfiguration graph, Guid sourceId, ILogger logger)
        => graph.Intents.FirstOrDefault(i => i.Id == sourceId) is { } found
            ? Result<GraphDataSetIntentConfiguration>.Succeeded(found)
            : Failure.From(DataServiceResultCodes.ByName("GraphDataSetIntendedSourceNotFound"), logger, ResultDetails.Create("source", sourceId.ToString("D"), "dataSet", graph.Name));

    /// <summary>Adds one note to a field out and answers it, with its stable id, author and time; the field's other notes are left as they are.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<GraphFieldNoteRequest>> AddNote<TOwner>(
        IDataSetConfigurationProvider dataSets, AddGraphFieldNoteRequest request, GraphDataSetStamp stamp, ILogger<TOwner> logger, CancellationToken ct)
    {
        var loaded = await Load(dataSets, request.Name, logger, ct).ConfigureAwait(false);
        if (!loaded.HasSucceeded(out var loadedValue)) return loaded.PassUp<GraphFieldNoteRequest>();

        var field = Field(loadedValue!, request.Field, logger);
        if (!field.HasSucceeded(out var fieldValue)) return field.PassUp<GraphFieldNoteRequest>();

        var author = stamp.Author(request.Name, logger);
        if (!author.HasSucceeded(out var authorValue)) return author.PassUp<GraphFieldNoteRequest>();

        var note = new GraphDataSetFieldNoteConfiguration
        {
            Id = Guid.CreateVersion7(), NoteKind = request.Kind, Body = request.Body, IsAnswered = false,
            Ordinal = fieldValue!.Notes.Count == 0 ? 0 : fieldValue.Notes.Max(n => n.Ordinal) + 1, AuthorUserId = authorValue, AuthoredAt = stamp.Now,
        };
        fieldValue.Notes.Add(note);

        var saved = await Save(dataSets, loadedValue!, logger, ct).ConfigureAwait(false);
        return !saved.IsSuccess ? saved.PassUp<GraphFieldNoteRequest>() : Result<GraphFieldNoteRequest>.Succeeded(GraphDataSetGraphPayloads.Note(note));
    }

    /// <summary>Marks one note answered and records who answered it and when; a kind that cannot be answered is refused, and a note already answered keeps its answer and nothing is saved.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<GraphFieldNoteRequest>> AnswerNote<TOwner>(
        IDataSetConfigurationProvider dataSets, GraphFieldNoteRouteRequest request, GraphDataSetStamp stamp, ILogger<TOwner> logger, CancellationToken ct)
    {
        var loaded = await Load(dataSets, request.Name, logger, ct).ConfigureAwait(false);
        if (!loaded.HasSucceeded(out var loadedValue)) return loaded.PassUp<GraphFieldNoteRequest>();

        var field = Field(loadedValue!, request.Field, logger);
        if (!field.HasSucceeded(out var fieldValue)) return field.PassUp<GraphFieldNoteRequest>();

        var found = Note(loadedValue!, fieldValue!, request.NoteId, logger);
        if (!found.HasSucceeded(out var foundValue)) return found.PassUp<GraphFieldNoteRequest>();

        var note = foundValue!;
        if (!GraphFieldNoteKinds.ByName(note.NoteKind).CanBeAnswered)
        {
            return Failure.From(DataServiceResultCodes.ByName("GraphDataSetNoteCannotBeAnswered"), logger, ResultDetails.Create("note", note.Id.ToString("D"), "field", request.Field, "dataSet", request.Name).With("kind", note.NoteKind));
        }

        if (note.IsAnswered) return Result<GraphFieldNoteRequest>.Succeeded(GraphDataSetGraphPayloads.Note(note));

        var answerer = stamp.Author(request.Name, logger);
        if (!answerer.HasSucceeded(out var answererValue)) return answerer.PassUp<GraphFieldNoteRequest>();

        note.IsAnswered = true;
        note.AnsweredByUserId = answererValue;
        note.AnsweredAt = stamp.Now;

        var saved = await Save(dataSets, loadedValue!, logger, ct).ConfigureAwait(false);
        return !saved.IsSuccess ? saved.PassUp<GraphFieldNoteRequest>() : Result<GraphFieldNoteRequest>.Succeeded(GraphDataSetGraphPayloads.Note(note));
    }

    /// <summary>Removes one note from a field out; the field's other notes are left as they are.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> RemoveNote<TOwner>(
        IDataSetConfigurationProvider dataSets, GraphFieldNoteRouteRequest request, ILogger<TOwner> logger, CancellationToken ct)
    {
        var loaded = await Load(dataSets, request.Name, logger, ct).ConfigureAwait(false);
        if (!loaded.HasSucceeded(out var loadedValue)) return loaded.PassUp();

        var field = Field(loadedValue!, request.Field, logger);
        if (!field.HasSucceeded(out var fieldValue)) return field.PassUp();

        var note = Note(loadedValue!, fieldValue!, request.NoteId, logger);
        if (!note.HasSucceeded(out var noteValue)) return note.PassUp();

        fieldValue!.Notes.Remove(noteValue!);
        return await Save(dataSets, loadedValue!, logger, ct).ConfigureAwait(false);
    }

    /// <summary>Adds one intended source to an abstract Graph data set and answers it, with its stable id, author and time; a repeat of one already stated is refused by name.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<GraphIntendedSourceRequest>> AddIntendedSource<TOwner>(
        IDataSetConfigurationProvider dataSets, AddGraphIntendedSourceRequest request, GraphDataSetStamp stamp, ILogger<TOwner> logger, CancellationToken ct)
    {
        var loaded = await Load(dataSets, request.Name, logger, ct).ConfigureAwait(false);
        if (!loaded.HasSucceeded(out var loadedValue)) return loaded.PassUp<GraphIntendedSourceRequest>();

        var graph = loadedValue!;
        if (graph.Components.Count > 0)
        {
            return Failure.From(DataServiceResultCodes.ByName("GraphDataSetIntentOnBoundGraph"), logger, ResultDetails.Create("dataSet", graph.Name));
        }

        var stated = new GraphIntendedSourceRequest { Kind = request.Kind, DataStore = request.DataStore, DataSet = request.DataSet, Note = request.Note };
        var ordinal = graph.Intents.Count == 0 ? 0 : graph.Intents.Max(i => i.Ordinal) + 1;
        var made = await GraphDataSetDefinitions.Intent(graph.Name, stated, ordinal, graph.Intents, dataSets, stamp, logger, ct).ConfigureAwait(false);
        if (!made.HasSucceeded(out var madeValue)) return made.PassUp<GraphIntendedSourceRequest>();

        var intent = madeValue!;
        if (graph.Intents.Any(i => Repeats(i, intent)))
        {
            return Failure.From(DataServiceResultCodes.ByName("GraphDataSetIntendedSourceDuplicate"), logger, ResultDetails.Create("dataSet", graph.Name, "kind", intent.IntentKind, "name", (GraphIntentKinds.ByName(intent.IntentKind).NamesDataStore ? intent.DataStoreName : intent.SourceDataSetName) ?? string.Empty));
        }

        graph.Intents.Add(intent);
        var saved = await Save(dataSets, graph, logger, ct).ConfigureAwait(false);
        return !saved.IsSuccess ? saved.PassUp<GraphIntendedSourceRequest>() : Result<GraphIntendedSourceRequest>.Succeeded(GraphDataSetGraphPayloads.IntendedSource(intent));
    }

    /// <summary>Removes one intended source; the data set's other intended sources are left as they are.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> RemoveIntendedSource<TOwner>(
        IDataSetConfigurationProvider dataSets, GraphIntendedSourceRouteRequest request, ILogger<TOwner> logger, CancellationToken ct)
    {
        var loaded = await Load(dataSets, request.Name, logger, ct).ConfigureAwait(false);
        if (!loaded.HasSucceeded(out var loadedValue)) return loaded.PassUp();

        var source = IntendedSource(loadedValue!, request.SourceId, logger);
        if (!source.HasSucceeded(out var sourceValue)) return source.PassUp();

        loadedValue!.Intents.Remove(sourceValue!);
        return await Save(dataSets, loadedValue!, logger, ct).ConfigureAwait(false);
    }

    // The same kind naming the same data store or the same data set: what the row's unique index keeps to one.
    private static bool Repeats(GraphDataSetIntentConfiguration stored, GraphDataSetIntentConfiguration made)
        => string.Equals(stored.IntentKind, made.IntentKind, StringComparison.Ordinal)
            && string.Equals(stored.DataStoreName, made.DataStoreName, StringComparison.OrdinalIgnoreCase)
            && stored.SourceDataSetId == made.SourceDataSetId;
}
