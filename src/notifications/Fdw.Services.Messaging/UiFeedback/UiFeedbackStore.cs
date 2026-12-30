using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Messaging.Abstractions;
using Fdw.Services.Messaging.Logging;
using Microsoft.Extensions.Logging;
using CmdBuilders = Fdw.Commands.Data.Extensions;

namespace Fdw.Services.Messaging;

/// <summary>
/// Reads and writes the three msg tables of UI comments through the data gateway (FDW-2143). It decides nothing: who may do what, what a field may hold and
/// what a missing comment means are the service's.
/// </summary>
internal sealed class UiFeedbackStore
{
    // The row's own name, not a store choice: see MessageService's identical constant.
    private const string MessagingServiceName = "Messaging";
    private const string FeedbackContainer = "UiFeedback";
    private const string TagContainer = "UiFeedbackTag";
    private const string AnchorContainer = "UiFeedbackAnchor";
    private const string ScreenshotContainer = "UiFeedbackScreenshot";
    private const string AgreementContainer = "UiFeedbackAgreement";
    private const string CommentContainer = "UiFeedbackComment";

    private readonly ILogger<UiFeedbackService> _logger;
    private readonly IDataGatewayProvider _dataGateways;
    private readonly IMessagingConfigurationProvider _messaging;
    private readonly AlertStore _alerts;

    /// <summary>
    /// Initializes a new instance of the <see cref="UiFeedbackStore"/> class.
    /// </summary>
    /// <param name="logger">The logger a failure is written to.</param>
    /// <param name="dataGateways">Resolves the data gateway when a call is made.</param>
    /// <param name="messaging">Resolves where this deployment keeps its messaging data.</param>
    public UiFeedbackStore(ILogger<UiFeedbackService> logger, IDataGatewayProvider dataGateways, IMessagingConfigurationProvider messaging)
    {
        _logger = logger;
        _dataGateways = dataGateways;
        _messaging = messaging;
        _alerts = new AlertStore(logger.ForOwner<AlertStore>(), dataGateways, messaging);
    }

    // Why resolved here rather than injected: the gateway is scoped and the service is not, so holding one would be a captive dependency.
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.HostServices);

    /// <summary>Reads one comment's row.</summary>
    /// <param name="id">The comment's identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The row, or success with no value when there is none.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<UiFeedbackRow?>> FindRow(Guid id, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp<UiFeedbackRow?>();

        var command = Query.From<UiFeedbackRow>(locationValue.DataStoreName, locationValue.PathName, FeedbackContainer)
            .Where(row => row.Id).Equal(id)
            .Build();

        var rows = await Gateway.Execute<IEnumerable<UiFeedbackRow>>(command, cancellationToken).ConfigureAwait(false);
        return rows.HasSucceeded(out var rowsValue)
            ? (rowsValue?.FirstOrDefault()) is { } found ? Result<UiFeedbackRow?>.Succeeded(found) : Result<UiFeedbackRow?>.NoValue()
            : Failed<UiFeedbackRow?>(rows.PassUp(), "read");
    }

    /// <summary>Reads the comments that match a filter, newest first.</summary>
    /// <param name="filter">The conditions to narrow by.</param>
    /// <param name="skip">The number of rows to skip.</param>
    /// <param name="take">The number of rows to take.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The rows.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<UiFeedbackRow>>> FindRows(UiFeedbackFilter filter, int skip, int take, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp<IReadOnlyList<UiFeedbackRow>>();

        var command = Narrow(Query.From<UiFeedbackRow>(locationValue.DataStoreName, locationValue.PathName, FeedbackContainer), filter)
            .OrderByDescending(row => row.CreatedAt)
            .OrderBy(row => row.Id)
            .Paging(skip, take)
            .Build();

        var rows = await Gateway.Execute<IEnumerable<UiFeedbackRow>>(command, cancellationToken).ConfigureAwait(false);
        return rows.HasSucceeded(out var rowsValue) && rowsValue is { } found
            ? Result<IReadOnlyList<UiFeedbackRow>>.Succeeded(found.ToList())
            : Failed<IReadOnlyList<UiFeedbackRow>>(rows.PassUp(), "list");
    }

    /// <summary>Reads the tags of some comments.</summary>
    /// <param name="ids">The comments' identifiers; not more than the store takes in one condition.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The tags of each comment; a comment with none has no entry.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ILookup<Guid, string>>> FindTags(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return Result<ILookup<Guid, string>>.Succeeded(Enumerable.Empty<UiFeedbackTagRow>().ToLookup(row => row.FeedbackId, row => row.Tag));

        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp<ILookup<Guid, string>>();

        var command = Query.From<UiFeedbackTagRow>(locationValue.DataStoreName, locationValue.PathName, TagContainer)
            .Where(row => row.FeedbackId).In(ids)
            .Build();

        var rows = await Gateway.Execute<IEnumerable<UiFeedbackTagRow>>(command, cancellationToken).ConfigureAwait(false);
        return rows.HasSucceeded(out var rowsValue) && rowsValue is { } found
            ? Result<ILookup<Guid, string>>.Succeeded(found.ToLookup(row => row.FeedbackId, row => row.Tag))
            : Failed<ILookup<Guid, string>>(rows.PassUp(), "read the tags of");
    }

    /// <summary>Reads the components of some comments, each comment's in the order they were given.</summary>
    /// <param name="ids">The comments' identifiers; not more than the store takes in one condition.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The components' JSON texts of each comment, ordered by their position; a comment with none has no entry.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ILookup<Guid, string>>> FindAnchors(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return Result<ILookup<Guid, string>>.Succeeded(Enumerable.Empty<UiFeedbackAnchorRow>().ToLookup(row => row.FeedbackId, row => row.Anchor));

        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp<ILookup<Guid, string>>();

        var command = Query.From<UiFeedbackAnchorRow>(locationValue.DataStoreName, locationValue.PathName, AnchorContainer)
            .Where(row => row.FeedbackId).In(ids)
            .Build();

        var rows = await Gateway.Execute<IEnumerable<UiFeedbackAnchorRow>>(command, cancellationToken).ConfigureAwait(false);

        // Why ordered here and not trusted to the query: the order is the reviewer's, and a lookup keeps the order its rows arrive in.
        return rows.HasSucceeded(out var rowsValue) && rowsValue is { } found
            ? Result<ILookup<Guid, string>>.Succeeded(found.OrderBy(row => row.Ordinal).ToLookup(row => row.FeedbackId, row => row.Anchor))
            : Failed<ILookup<Guid, string>>(rows.PassUp(), "read the components of");
    }

    /// <summary>Reads the agreements with some comments.</summary>
    /// <param name="ids">The comments' identifiers; not more than the store takes in one condition.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The agreements, so that each comment can say how many people agree and whether a given person does.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<UiFeedbackAgreements>> FindAgreements(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return Result<UiFeedbackAgreements>.Succeeded(new UiFeedbackAgreements(Enumerable.Empty<UiFeedbackAgreementRow>().ToLookup(row => row.FeedbackId)));

        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp<UiFeedbackAgreements>();

        var command = Query.From<UiFeedbackAgreementRow>(locationValue.DataStoreName, locationValue.PathName, AgreementContainer)
            .Where(row => row.FeedbackId).In(ids)
            .Build();

        var rows = await Gateway.Execute<IEnumerable<UiFeedbackAgreementRow>>(command, cancellationToken).ConfigureAwait(false);
        return rows.HasSucceeded(out var rowsValue) && rowsValue is { } found
            ? Result<UiFeedbackAgreements>.Succeeded(new UiFeedbackAgreements(found.ToLookup(row => row.FeedbackId)))
            : Failed<UiFeedbackAgreements>(rows.PassUp(), "read the agreements with");
    }

    /// <summary>Counts the comments on some notes.</summary>
    /// <param name="ids">The notes' identifiers; not more than the store takes in one condition.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The comments' marks, one for each comment, so each note can say how many it has.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<UiFeedbackCommentCounts>> FindCommentCounts(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return Result<UiFeedbackCommentCounts>.Succeeded(UiFeedbackCommentCounts.None);

        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp<UiFeedbackCommentCounts>();

        var command = Query.From<UiFeedbackCommentMarkRow>(locationValue.DataStoreName, locationValue.PathName, CommentContainer)
            .Where(row => row.FeedbackId).In(ids)
            .Build();

        var rows = await Gateway.Execute<IEnumerable<UiFeedbackCommentMarkRow>>(command, cancellationToken).ConfigureAwait(false);
        return rows.HasSucceeded(out var rowsValue) && rowsValue is { } found
            ? Result<UiFeedbackCommentCounts>.Succeeded(new UiFeedbackCommentCounts(found.ToLookup(row => row.FeedbackId)))
            : Failed<UiFeedbackCommentCounts>(rows.PassUp(), "count the comments on");
    }

    /// <summary>Reads the comments on a note, oldest first.</summary>
    /// <param name="feedbackId">The note.</param>
    /// <param name="skip">The number of comments to skip.</param>
    /// <param name="take">The number of comments to take.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The comments.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<UiFeedbackCommentRow>>> FindComments(Guid feedbackId, int skip, int take, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp<IReadOnlyList<UiFeedbackCommentRow>>();

        var command = Query.From<UiFeedbackCommentRow>(locationValue.DataStoreName, locationValue.PathName, CommentContainer)
            .Where(row => row.FeedbackId).Equal(feedbackId)
            .OrderBy(row => row.CreatedAt)
            .OrderBy(row => row.Id)
            .Paging(skip, take)
            .Build();

        var rows = await Gateway.Execute<IEnumerable<UiFeedbackCommentRow>>(command, cancellationToken).ConfigureAwait(false);
        return rows.HasSucceeded(out var rowsValue) && rowsValue is { } found
            ? Result<IReadOnlyList<UiFeedbackCommentRow>>.Succeeded(found.ToList())
            : Failed<IReadOnlyList<UiFeedbackCommentRow>>(rows.PassUp(), "list the comments on");
    }

    /// <summary>Keeps a comment on a note.</summary>
    /// <param name="row">The comment.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the row was written.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> AddComment(UiFeedbackCommentRow row, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp();

        return await Execute(
            CmdBuilders.Insert.Into<UiFeedbackCommentRow>(CommentContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName).Value(row),
            "comment on", row.FeedbackId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Keeps a person's agreement with a comment.</summary>
    /// <param name="row">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the row was written.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> AddAgreement(UiFeedbackAgreementRow row, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp();

        return await Execute(
            CmdBuilders.Insert.Into<UiFeedbackAgreementRow>(AgreementContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName).Value(row),
            "agree with", row.FeedbackId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Removes a person's agreement with a comment.</summary>
    /// <param name="feedbackId">The comment.</param>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when no agreement of theirs remains, whether or not there was one.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveAgreement(Guid feedbackId, Guid userId, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp();

        return await Execute(
            CmdBuilders.Delete.From(AgreementContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName)
                .Where(nameof(UiFeedbackAgreementRow.FeedbackId), feedbackId)
                .Where(nameof(UiFeedbackAgreementRow.UserId), userId)
                .Build(),
            "take back the agreement with", feedbackId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the picture kept with a comment.</summary>
    /// <param name="id">The comment's identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The picture row, or success with no value when none is kept.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<UiFeedbackScreenshotRow?>> FindPicture(Guid id, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp<UiFeedbackScreenshotRow?>();

        var command = Query.From<UiFeedbackScreenshotRow>(locationValue.DataStoreName, locationValue.PathName, ScreenshotContainer)
            .Where(row => row.FeedbackId).Equal(id)
            .Build();

        var rows = await Gateway.Execute<IEnumerable<UiFeedbackScreenshotRow>>(command, cancellationToken).ConfigureAwait(false);
        return rows.HasSucceeded(out var rowsValue)
            ? (rowsValue?.FirstOrDefault()) is { } found ? Result<UiFeedbackScreenshotRow?>.Succeeded(found) : Result<UiFeedbackScreenshotRow?>.NoValue()
            : Failed<UiFeedbackScreenshotRow?>(rows.PassUp(), "read the picture of");
    }

    /// <summary>
    /// Keeps a comment with its tags and picture. When a later row cannot be written the earlier ones are removed again, so a comment is never kept half made.
    /// </summary>
    /// <param name="row">The comment.</param>
    /// <param name="tags">Its tags.</param>
    /// <param name="anchors">The components it is about, in order.</param>
    /// <param name="picture">Its picture, or <see langword="null"/> when it has none.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when every row was written.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Add(
        UiFeedbackRow row, IReadOnlyList<UiFeedbackTagRow> tags, IReadOnlyList<UiFeedbackAnchorRow> anchors, UiFeedbackScreenshotRow? picture, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp();

        var saved = await Execute(CmdBuilders.Insert.Into<UiFeedbackRow>(FeedbackContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName).Value(row), "save", row.Id, cancellationToken)
            .ConfigureAwait(false);
        if (!saved.IsSuccess)
            return saved;

        foreach (var tag in tags)
        {
            var tagged = await Execute(CmdBuilders.Insert.Into<UiFeedbackTagRow>(TagContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName).Value(tag), "save a tag of", row.Id, cancellationToken)
                .ConfigureAwait(false);
            if (!tagged.IsSuccess)
                return await Undo(row.Id, tagged, cancellationToken).ConfigureAwait(false);
        }

        foreach (var anchor in anchors)
        {
            var anchored = await Execute(CmdBuilders.Insert.Into<UiFeedbackAnchorRow>(AnchorContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName).Value(anchor), "save a component of", row.Id, cancellationToken)
                .ConfigureAwait(false);
            if (!anchored.IsSuccess)
                return await Undo(row.Id, anchored, cancellationToken).ConfigureAwait(false);
        }

        if (picture is null)
            return Result.Succeeded();

        var pictured = await Execute(CmdBuilders.Insert.Into<UiFeedbackScreenshotRow>(ScreenshotContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName).Value(picture), "save the picture of", row.Id, cancellationToken)
            .ConfigureAwait(false);
        return pictured.IsSuccess ? pictured : await Undo(row.Id, pictured, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes a new note.</summary>
    /// <param name="id">The comment's identifier.</param>
    /// <param name="update">The new note and when it changed.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success with the number of rows changed.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<int>> UpdateBody(Guid id, UiFeedbackBodyUpdate update, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp<int>();

        var changed = await Gateway.Execute<int>(
            CmdBuilders.Update.In<UiFeedbackBodyUpdate>(FeedbackContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName)
                .Where(nameof(UiFeedbackRow.Id), id)
                .Value(update),
            cancellationToken).ConfigureAwait(false);
        return changed.HasSucceeded(out _) ? changed : Failed<int>(changed.PassUp(), "change the note of");
    }

    /// <summary>Moves a comment from one state to the other.</summary>
    /// <param name="id">The comment's identifier.</param>
    /// <param name="stateNow">The state the comment must still be in; a comment already moved by someone else is not changed.</param>
    /// <param name="update">The new state and who resolved the comment.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success with the number of rows changed: 0 when the comment is no longer in the state it was read in.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<int>> UpdateState(Guid id, string stateNow, UiFeedbackStateUpdate update, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp<int>();

        var changed = await Gateway.Execute<int>(
            CmdBuilders.Update.In<UiFeedbackStateUpdate>(FeedbackContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName)
                .Where(nameof(UiFeedbackRow.Id), id)
                .Where(nameof(UiFeedbackRow.State), stateNow)
                .Value(update),
            cancellationToken).ConfigureAwait(false);
        return changed.HasSucceeded(out _) ? changed : Failed<int>(changed.PassUp(), "change the state of");
    }

    /// <summary>Deletes a comment with its tags and picture.</summary>
    /// <param name="id">The comment's identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when every row is gone.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Remove(Guid id, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp();

        // Why the children first: what was done to the comment as an alert (msg.AlertAction, msg.AlertEveryoneAction), msg.UiFeedbackAnchor, msg.UiFeedbackComment, msg.UiFeedbackAgreement, msg.UiFeedbackTag and msg.UiFeedbackScreenshot reference the comment and carry no cascade.
        var anchors = await Execute(DeleteCall(AnchorContainer, nameof(UiFeedbackAnchorRow.FeedbackId), id, locationValue), "delete the components of", id, cancellationToken).ConfigureAwait(false);
        if (!anchors.IsSuccess)
            return anchors;

        var comments = await Execute(DeleteCall(CommentContainer, nameof(UiFeedbackCommentRow.FeedbackId), id, locationValue), "delete the comments on", id, cancellationToken).ConfigureAwait(false);
        if (!comments.IsSuccess)
            return comments;

        var agreements = await Execute(DeleteCall(AgreementContainer, nameof(UiFeedbackAgreementRow.FeedbackId), id, locationValue), "delete the agreements with", id, cancellationToken).ConfigureAwait(false);
        if (!agreements.IsSuccess)
            return agreements;

        var alerts = await _alerts.RemoveAllFor(UiFeedbackAlert.Kind, id, cancellationToken).ConfigureAwait(false);
        if (!alerts.IsSuccess)
            return alerts;

        var tags = await Execute(DeleteCall(TagContainer, nameof(UiFeedbackTagRow.FeedbackId), id, locationValue), "delete the tags of", id, cancellationToken).ConfigureAwait(false);
        if (!tags.IsSuccess)
            return tags;

        var picture = await Execute(DeleteCall(ScreenshotContainer, nameof(UiFeedbackScreenshotRow.FeedbackId), id, locationValue), "delete the picture of", id, cancellationToken).ConfigureAwait(false);
        return picture.IsSuccess
            ? await Execute(DeleteCall(FeedbackContainer, nameof(UiFeedbackRow.Id), id, locationValue), "delete", id, cancellationToken).ConfigureAwait(false)
            : picture;
    }

    private static DataGatewayCall DeleteCall(string container, string column, Guid id, (string DataStoreName, string PathName) location)
        => CmdBuilders.Delete.From(container).DataStore(location.DataStoreName).Path(location.PathName).Where(column, id).Build();

    private static QueryCommandBuilder<UiFeedbackRow> Narrow(QueryCommandBuilder<UiFeedbackRow> builder, UiFeedbackFilter filter)
    {
        if (filter.TenantId is { } tenantId)
            builder = builder.Where(row => row.TenantId).Equal(tenantId);

        if (filter.ExcludedTenantId is { } excluded)
            builder = builder.Where(row => row.TenantId).NotEqual(excluded);

        if (filter.State is not null)
            builder = builder.Where(row => row.State).Equal(filter.State);

        if (filter.Route is not null)
            builder = builder.Where(row => row.Route).Equal(filter.Route);

        if (filter.Urgency is not null)
            builder = builder.Where(row => row.Urgency).Equal(filter.Urgency);

        if (filter.Urgencies is { } urgencies)
            builder = builder.Where(row => row.Urgency).In(urgencies);

        return filter.AuthorUserId is { } authorUserId ? builder.Where(row => row.AuthorUserId).Equal(authorUserId) : builder;
    }

    // Removes a half-saved comment again and answers the step that failed. A cancelled step still removes it, on CancellationToken.None: a
    // compensation is not the caller's to cancel (FDW-7830). The cancel then passes up whole, unless the removal failed: then the caller is told
    // the comment is half made, with the failed removal as the cause (FDW-7885).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsCodesOfArgument(nameof(cause))]
    private async Task<Result> Undo(Guid id, Result cause, CancellationToken cancellationToken)
    {
        var cancelled = cause.IsCancelled;
        if (cancelled)
            MessagingLog<UiFeedbackService>.UiFeedbackSaveCancelled(_logger, id);

        var removed = await Remove(id, cancelled ? CancellationToken.None : cancellationToken).ConfigureAwait(false);
        if (removed.IsSuccess)
            return cause;

        if (cancelled)
            return removed.Caused(MessagingLog<UiFeedbackService>.UiFeedbackNotUndone(_logger, id, removed.CurrentMessage));

        MessagingLog<UiFeedbackService>.UiFeedbackStoreFailed(_logger, "undo a half-saved comment", removed.CurrentMessage);
        return cause;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Execute(DataGatewayCall command, string action, Guid id, CancellationToken cancellationToken)
    {
        var result = await Gateway.Execute<int>(command, cancellationToken).ConfigureAwait(false);
        return result.HasSucceeded(out _) ? Result.Succeeded() : FailedWrite(result.PassUp(), action, id);
    }

    // Why the status is asked first: a cancel made from its code alone carries no message, and it must pass up as the cancel, never be rebuilt as a
    // failure of the store (FDW-7831, r322).
    [ReturnsResultCodes(71004)]
    [ReturnsCodesOfArgument(nameof(result))]
    private Result FailedWrite(Result result, string action, Guid id)
        => IsCancel(result) || result.Messages.Count > 0
            ? result
            : Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackStoreFailed(_logger, $"{action} comment {id:D}", "the command failed"));

    // Why a cancel exactly and not "not a failure": the reads hand these helpers a success that brought no value too, and that is the store's
    // failure, never a success (FDW-7926).
    private static bool IsCancel(Result result) => result.IsCancelled;

    [ReturnsResultCodes(71004, 91010)]
    [ReturnsCodesOfArgument(nameof(result))]
    private Result<T> Failed<T>(Result result, string action)
        => IsCancel(result) || result.Messages.Count > 0
            ? result.PassUp<T>()
            : Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackStoreFailed(_logger, $"{action} comments", "the command failed"));

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(string DataStoreName, string PathName)>> Location(CancellationToken cancellationToken)
    {
        // Record-only: dispatch uses the messaging data store and path, not the description; it needs no DescriptionLanguage (FDW-10803). The level and caller are unchanged.
        var messaging = await _messaging.Get(MessagingServiceName, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!messaging.HasSucceeded(out var messagingValue))
            return messaging.PassUp<(string, string)>();

        if (messagingValue is null)
            return Failure.From(MessagingLog<UiFeedbackService>.LocationNotConfigured(_logger, $"no Messaging row named '{MessagingServiceName}' exists"));

        return string.IsNullOrWhiteSpace(messagingValue.DataStoreName) || string.IsNullOrWhiteSpace(messagingValue.PathName)
            ? Failure.From(MessagingLog<UiFeedbackService>.LocationNotConfigured(_logger, "DataStoreName or PathName is unset on the Messaging row"))
            : Result<(string, string)>.Succeeded((messagingValue.DataStoreName, messagingValue.PathName));
    }
}
