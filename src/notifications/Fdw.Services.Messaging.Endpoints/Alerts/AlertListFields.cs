using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Messaging.Endpoints.Models;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Messaging.Endpoints;

/// <summary>
/// Lets a list of things answer what each of them allows the caller as an alert of one kind (FDW-2431), so a screen that lists failed runs draws each
/// row's actions without asking <c>GET /alerts</c> again.
/// </summary>
/// <remarks>
/// <para>
/// The list is a JSON answer with an <c>items</c> array whose rows each carry an <c>id</c>. Each row's id is asked of the alert kind in the way
/// <c>GET /alerts?alert=kind:id</c> asks it, so the kind says which rows are alerts and which the caller may see. A row that is an alert gets an
/// <c>alert</c> property in the shape of an entry of that answer (<see cref="AlertResponse"/>); a row that is not one is left as it was.
/// </para>
/// <para>
/// An answer that is not such a list, or a row with no id, is a fault of whatever produced it: it fails, and nothing is passed on as though it had been asked.
/// </para>
/// </remarks>
public static class AlertListFields
{
    private const string ItemsProperty = "items";
    private const string IdProperty = "id";
    private const string AlertProperty = "alert";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>Adds the alert fields of one kind to the rows of a list.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="alerts">Answers what each alert allows the caller.</param>
    /// <param name="kind">The kind of alert the rows may be, such as <c>ScheduleFailure</c>.</param>
    /// <param name="listJson">The list as JSON: an object with an <c>items</c> array whose rows each carry an <c>id</c>.</param>
    /// <param name="logger">The logger a fault is written to.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The list with the alert fields added, or the failure of the question, such as a kind that does not exist.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<string>> Attach<TOwner>(
        IAlertActionService alerts, string kind, string listJson, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        MessagingEndpointLog<TOwner>.TraceAlertEndpoint(logger, "attach to a list");

        var read = Read(kind, listJson, logger);
        if (!read.HasSucceeded(out var readValue))
            return read.PassUp<string>();

        var list = readValue!;
        // Why the chunk is read from the service: the most alerts one question may name is the host's configuration (FDW-7059), and the service holds it.
        for (var start = 0; start < list.Rows.Count; start += alerts.Limits.MaxAlerts)
        {
            var attached = await AttachTo(alerts, kind, list.Rows.GetRange(start, Math.Min(alerts.Limits.MaxAlerts, list.Rows.Count - start)), cancellationToken).ConfigureAwait(false);
            if (!attached.IsSuccess)
                return attached.PassUp<string>();
        }

        return Result<string>.Succeeded(list.Body.ToJsonString());
    }

    // Reads the list: the object, and each row with the identifier it names. An answer that is not such a list, or a row with no identifier, is a fault.
    [ReturnsResultCodes(91034)]
    [ReturnsResultCodeRange(91020, 91021)]
    private static Result<ReadList> Read<TOwner>(string kind, string listJson, ILogger<TOwner> logger)
    {
        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(listJson);
        }
        catch (JsonException ex)
        {
            return Failure.From(MessagingEndpointLog<TOwner>.AlertListNotJson(logger, ex, kind));
        }

        if (parsed is not JsonObject body || body[ItemsProperty] is not JsonArray items)
            return Failure.From(MessagingEndpointLog<TOwner>.AlertListNotAList(logger, kind));

        var rows = new List<ListRow>();
        foreach (var item in items)
        {
            if (RowOf(item) is not { } row)
                return Failure.From(MessagingEndpointLog<TOwner>.AlertListRowWithoutId(logger, kind));

            rows.Add(row);
        }

        return Result<ReadList>.Succeeded(new ReadList(body, rows));
    }

    // The row an item is, or nothing when it is not an object with a GUID identifier.
    private static ListRow? RowOf(JsonNode? item)
    {
        if (item is not JsonObject value || value[IdProperty] is not JsonValue idValue || !idValue.TryGetValue<string>(out var text))
            return null;

        return Guid.TryParse(text, CultureInfo.InvariantCulture, out var id) ? new ListRow(value, id) : null;
    }

    // Asks the kind about up to a question's worth of rows, and puts each answer on its row.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> AttachTo(IAlertActionService alerts, string kind, List<ListRow> chunk, CancellationToken cancellationToken)
    {
        var listed = await alerts.List(chunk.ConvertAll(row => new AlertKey(kind, row.Id)), cancellationToken).ConfigureAwait(false);
        if (!listed.HasSucceeded(out var listedValue))
            return listed.PassUp();

        var byId = new Dictionary<Guid, AlertSummary>();
        foreach (var summary in listedValue!.Items)
        {
            byId[summary.Id] = summary;
        }

        foreach (var row in chunk)
        {
            if (byId.TryGetValue(row.Id, out var summary))
                row.Body[AlertProperty] = JsonSerializer.SerializeToNode(AlertResponse.Of(summary), Options);
        }

        return Result.Succeeded();
    }

    // A row of the list and the identifier it names.
    private sealed record ListRow(JsonObject Body, Guid Id);

    // The list's object and its rows.
    private sealed record ReadList(JsonObject Body, List<ListRow> Rows);
}
