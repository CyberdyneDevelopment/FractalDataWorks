using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Messaging.Abstractions;
using Fdw.Services.Messaging.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Messaging;

/// <summary>
/// Default implementation of <see cref="IUiFeedbackService"/>: UI comments kept in the msg tables of the Messaging store (FDW-2143).
/// </summary>
/// <remarks>
/// The caller is the authentication context's: the author and tenant of a comment are theirs, never stated by the request, and a read reaches the tenants
/// <see cref="IExecutionTenantScopes.ToReachRows"/> says (the system sees every tenant's comments, the platform every tenant's but the system
/// tenant's unless a server setting admits it, anyone else their own tenant's). A comment out of reach is answered as not found.
/// </remarks>
public sealed class UiFeedbackService : IUiFeedbackService, IAlertSource
{
    // Why a window: a tag filter and an urgency order cannot be put to the store, so they look at the newest comments that match the other conditions.
    private const int WindowSize = 1000;

    // The permission that makes a person a reader of comments, and the type of the message that tells them.
    private const string ReadPermission = "ui-feedback:read";
    private const string WritePermission = "ui-feedback:write";
    private const string AlertType = "UiFeedback";

    private readonly ILogger<UiFeedbackService> _logger;
    private readonly UiFeedbackStore _store;
    private readonly AlertStore _alerts;
    private readonly UiFeedbackAnswerers _answerers;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly IExecutionTenantScopes _scopes;
    private readonly IPermissionHolders _holders;
    private readonly IMessageService _messages;
    private readonly IUserNames _userNames;

    /// <summary>
    /// Initializes a new instance of the <see cref="UiFeedbackService"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="dataGateways">Resolves the data gateway when a call is made.</param>
    /// <param name="messaging">Resolves where this deployment keeps its messaging data.</param>
    /// <param name="authContext">Supplies the caller, whose identity and tenant every comment carries and whose reach scopes every read.</param>
    /// <param name="scopes">Says which tenants' comments the caller reaches.</param>
    /// <param name="userNames">Reads the caller's user name from their account, for the rows that record who acted (FDW-2199).</param>
    /// <param name="holders">Says who holds the permission to read comments, the people a new comment is told to.</param>
    /// <param name="messages">Tells each of them, and marks an alert read when it is acknowledged.</param>
    /// <param name="limits">The limits a comment is held to, as the messaging option's registration built them from the declared defaults and the host's
    /// configuration (FDW-7058).</param>
    /// <param name="settings">The host's settings, which say who answers the questions left on each screen
    /// (<see cref="SettingDefinitions.UiFeedbackQuestionAnswerers"/>); <see langword="null"/> in a host that registers none.</param>
    public UiFeedbackService(
        ILogger<UiFeedbackService> logger,
        IDataGatewayProvider dataGateways,
        IMessagingConfigurationProvider messaging,
        IAuthenticationContextAccessor authContext,
        IExecutionTenantScopes scopes,
        IUserNames userNames,
        IPermissionHolders holders,
        IMessageService messages,
        UiFeedbackLimits limits,
        Lazy<IEffectiveSettingsProvider>? settings = null)
    {
        _logger = logger ?? NullLogger<UiFeedbackService>.Instance;
        _store = new UiFeedbackStore(_logger, dataGateways, messaging);
        _alerts = new AlertStore(_logger.ForOwner<AlertStore>(), dataGateways, messaging);
        _answerers = new UiFeedbackAnswerers(_logger, settings);
        _authContext = authContext;
        _scopes = scopes;
        _userNames = userNames;
        _holders = holders;
        _messages = messages;
        Limits = limits;
    }

    /// <inheritdoc />
    public UiFeedbackLimits Limits { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<UiFeedbackPayload>> Create(CreateUiFeedbackRequest request, CancellationToken cancellationToken = default)
    {
        MessagingLog<UiFeedbackService>.TraceUiFeedbackEntry(_logger, "Create");

        try
        {
            var caller = await Caller("save", cancellationToken).ConfigureAwait(false);
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp<UiFeedbackPayload>();

            if (UiFeedbackChecks.Problem(_logger, request, Limits) is { } problem)
                return Failure.From(problem);

            // Why the route asks only for a signed-in person: anyone may ask a question, so the right to leave any other comment is asked here, where the
            // tags are known. A question is a comment whose every tag asks for an answer, and there is at least one.
            var tags = UiFeedbackMapping.TagNames(request);
            var question = IsQuestion(tags);
            if (!callerValue.Writes && !(question && tags.All(tag => UiFeedbackTags.ByName(tag).AsksForAnAnswer)))
                return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackOnlyQuestions(_logger, callerValue.UserId.ToString("D"), WritePermission));

            // No screenshot is a None; only a screenshot that was sent can be refused. Why the guard reads the result's own states (FDW-8864, r741 FDW075):
            // Decode answers a success or a failure only, so this is the same test, written so the cancel rules can see that no cancel goes on.
            var picture = request.Screenshot is null ? Result<UiFeedbackPicture>.NoValue() : UiFeedbackPictures.Decode(_logger, request.Screenshot, Limits.MaxPictureBytes);
            if (picture.IsFailure || picture.IsCancelled)
                return picture.PassUp<UiFeedbackPayload>();

            var author = await _userNames.Get(callerValue.UserId, cancellationToken).ConfigureAwait(false);
            if (!author.HasSucceeded(out var authorValue))
                return author.PassUp<UiFeedbackPayload>();

            var row = UiFeedbackMapping.NewRow(callerValue, authorValue!, request, request.Screenshot is not null);
            var saved = await _store.Add(
                row,
                tags.Select(tag => new UiFeedbackTagRow { FeedbackId = row.Id, Tag = tag }).ToList(),
                UiFeedbackMapping.AnchorRows(row.Id, request),
                picture.HasSucceeded(out var decoded) && decoded is not null
                    ? new UiFeedbackScreenshotRow { FeedbackId = row.Id, ContentType = decoded.ContentType, Picture = decoded.Content }
                    : null,
                cancellationToken).ConfigureAwait(false);
            if (!saved.IsSuccess)
                return saved.PassUp<UiFeedbackPayload>();

            MessagingLog<UiFeedbackService>.UiFeedbackSaved(_logger, row.Id.ToString("D"), row.AuthorName, row.Route, row.Urgency);

            // Why the comment is answered as saved whatever happens next: it is kept, and a reader who could not be told is a failure to report beside it, not a
            // reason to lose it.
            var untold = await Tell(row, question, callerValue.OrganizationId, cancellationToken).ConfigureAwait(false);
            return Result<UiFeedbackPayload>.Succeeded(UiFeedbackMapping.ToPayload(row, tags, request.AnchorsJson!, callerValue.UserId, false, new UiFeedbackAgreements(Enumerable.Empty<UiFeedbackAgreementRow>().ToLookup(agreement => agreement.FeedbackId)), UiFeedbackCommentCounts.None), [.. untold]);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(_logger, "save", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<UiFeedbackPayload>>> List(UiFeedbackQuery query, CancellationToken cancellationToken = default)
    {
        MessagingLog<UiFeedbackService>.TraceUiFeedbackEntry(_logger, "List");

        try
        {
            var caller = await Caller("list", cancellationToken).ConfigureAwait(false);
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp<IReadOnlyList<UiFeedbackPayload>>();

            var request = ListRequestFor(callerValue, query);
            if (!request.HasSucceeded(out var requestValue))
                return request.PassUp<IReadOnlyList<UiFeedbackPayload>>();

            // A caller that reaches no tenant is asked nothing of the store: the filter has no term that says "no tenant".
            if (callerValue.Scope.ReachesNothing)
                return Result<IReadOnlyList<UiFeedbackPayload>>.Succeeded([]);

            var visible = await VisibleRows(callerValue, query, requestValue, cancellationToken).ConfigureAwait(false);
            if (!visible.HasSucceeded(out var visibleValue))
                return visible.PassUp<IReadOnlyList<UiFeedbackPayload>>();

            var (rows, tags, windowed) = visibleValue;
            var ids = rows.Select(row => row.Id).ToList();

            var anchors = await _store.FindAnchors(ids, cancellationToken).ConfigureAwait(false);
            if (!anchors.HasSucceeded(out var anchorsValue))
                return anchors.PassUp<IReadOnlyList<UiFeedbackPayload>>();

            var acknowledged = await _alerts.FindAlertsActedOn(UiFeedbackAlert.Kind, ids, callerValue.UserId, UiFeedbackAlert.AcknowledgeAction, cancellationToken).ConfigureAwait(false);
            if (!acknowledged.HasSucceeded(out var acknowledgedValue))
                return acknowledged.PassUp<IReadOnlyList<UiFeedbackPayload>>();

            var agreements = await _store.FindAgreements(ids, cancellationToken).ConfigureAwait(false);
            if (!agreements.HasSucceeded(out var agreementsValue))
                return agreements.PassUp<IReadOnlyList<UiFeedbackPayload>>();

            var comments = await _store.FindCommentCounts(ids, cancellationToken).ConfigureAwait(false);
            return comments.HasSucceeded(out var commentsValue)
                ? Page(callerValue, requestValue, windowed, rows, tags, anchorsValue!, acknowledgedValue!, agreementsValue!, commentsValue!)
                : comments.PassUp<IReadOnlyList<UiFeedbackPayload>>();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(_logger, "list", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<UiFeedbackPayload>> Get(Guid id, CancellationToken cancellationToken = default)
    {
        MessagingLog<UiFeedbackService>.TraceUiFeedbackEntry(_logger, "Get");

        try
        {
            var caller = await Caller("read", cancellationToken).ConfigureAwait(false);
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp<UiFeedbackPayload>();

            var row = await Reachable(callerValue, id, cancellationToken).ConfigureAwait(false);
            return row.HasSucceeded(out var rowValue)
                ? await Describe(callerValue, rowValue!, cancellationToken).ConfigureAwait(false)
                : row.PassUp<UiFeedbackPayload>();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(_logger, "read", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<UiFeedbackPicture>> GetPicture(Guid id, CancellationToken cancellationToken = default)
    {
        MessagingLog<UiFeedbackService>.TraceUiFeedbackEntry(_logger, "GetPicture");

        try
        {
            var caller = await Caller("read the picture of", cancellationToken).ConfigureAwait(false);
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp<UiFeedbackPicture>();

            var row = await Reachable(callerValue, id, cancellationToken).ConfigureAwait(false);
            if (!row.HasSucceeded(out var rowValue))
                return row.PassUp<UiFeedbackPicture>();

            if (!rowValue!.HasScreenshot)
                return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackNotFound(_logger, id.ToString("D")));

            var picture = await _store.FindPicture(id, cancellationToken).ConfigureAwait(false);
            if (!picture.HasSucceeded(out var pictureValue))
                return picture.PassUp<UiFeedbackPicture>();

            // Why a failure and not "not found": the comment says it has a picture and none is stored, which is damaged data and not a missing comment.
            return pictureValue is { } kept
                ? Result<UiFeedbackPicture>.Succeeded(new UiFeedbackPicture { ContentType = kept.ContentType, Content = kept.Picture })
                : Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(_logger, "read the picture of", $"comment {id:D} says it has a picture and none is stored"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(_logger, "read the picture of", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<UiFeedbackPayload>> Edit(Guid id, string? body, CancellationToken cancellationToken = default)
    {
        MessagingLog<UiFeedbackService>.TraceUiFeedbackEntry(_logger, "Edit");

        try
        {
            var caller = await Caller("edit", cancellationToken).ConfigureAwait(false);
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp<UiFeedbackPayload>();

            if (UiFeedbackChecks.BodyProblem(_logger, body, Limits) is { } problem)
                return Failure.From(problem);

            var row = await Own(callerValue, id, "edit", cancellationToken).ConfigureAwait(false);
            if (!row.HasSucceeded(out var rowValue))
                return row.PassUp<UiFeedbackPayload>();

            var update = new UiFeedbackBodyUpdate { Body = body!, UpdatedAt = DateTimeOffset.UtcNow };
            var changed = await _store.UpdateBody(id, update, cancellationToken).ConfigureAwait(false);
            if (!changed.HasSucceeded(out var changedValue))
                return changed.PassUp<UiFeedbackPayload>();

            if (changedValue == 0)
                return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackNotFound(_logger, id.ToString("D")));

            rowValue!.Body = update.Body;
            rowValue!.UpdatedAt = update.UpdatedAt;
            MessagingLog<UiFeedbackService>.UiFeedbackChanged(_logger, id.ToString("D"), "edited", callerValue.UserId.ToString("D"));
            return await Describe(callerValue, rowValue!, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(_logger, "edit", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Delete(Guid id, CancellationToken cancellationToken = default)
    {
        MessagingLog<UiFeedbackService>.TraceUiFeedbackEntry(_logger, "Delete");

        try
        {
            var caller = await Caller("delete", cancellationToken).ConfigureAwait(false);
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp();

            var row = await Own(callerValue, id, "delete", cancellationToken).ConfigureAwait(false);
            if (!row.HasSucceeded(out _))
                return row.PassUp();

            var removed = await _store.Remove(id, cancellationToken).ConfigureAwait(false);
            if (removed.IsSuccess)
                MessagingLog<UiFeedbackService>.UiFeedbackChanged(_logger, id.ToString("D"), "deleted", callerValue.UserId.ToString("D"));

            return removed;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(_logger, "delete", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<UiFeedbackCommentPayload>> AddComment(Guid id, string? body, CancellationToken cancellationToken = default)
    {
        MessagingLog<UiFeedbackService>.TraceUiFeedbackEntry(_logger, "AddComment");

        try
        {
            var caller = await Caller("comment on", cancellationToken).ConfigureAwait(false);
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp<UiFeedbackCommentPayload>();

            var note = await Reachable(callerValue, id, cancellationToken).ConfigureAwait(false);
            if (!note.HasSucceeded(out var noteValue))
                return note.PassUp<UiFeedbackCommentPayload>();

            // Why asked here and not by the route: a person without the right to leave comments answers a question put to them, and replies on one they asked.
            if (!callerValue.Writes)
            {
                var engaged = await InQuestion(callerValue, noteValue!, cancellationToken).ConfigureAwait(false);
                if (!engaged.HasSucceeded(out var engagedValue))
                    return engaged.PassUp<UiFeedbackCommentPayload>();

                if (!engagedValue)
                    return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackMayNotComment(_logger, id.ToString("D"), callerValue.UserId.ToString("D"), WritePermission));
            }

            // Why the text is checked after the note is found: a person who may not see the note learns nothing from the refusal, not even that it has a rule for text.
            if (UiFeedbackChecks.BodyProblem(_logger, body, Limits) is { } problem)
                return Failure.From(problem);

            var author = await _userNames.Get(callerValue.UserId, cancellationToken).ConfigureAwait(false);
            if (!author.HasSucceeded(out var authorValue))
                return author.PassUp<UiFeedbackCommentPayload>();

            var comment = UiFeedbackMapping.NewComment(callerValue, authorValue!, noteValue!, body!);
            var written = await _store.AddComment(comment, cancellationToken).ConfigureAwait(false);
            if (!written.IsSuccess)
                return written.PassUp<UiFeedbackCommentPayload>();

            MessagingLog<UiFeedbackService>.UiFeedbackCommented(_logger, id.ToString("D"), authorValue!);
            return Result<UiFeedbackCommentPayload>.Succeeded(UiFeedbackMapping.ToCommentPayload(comment));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(_logger, "comment on", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<UiFeedbackCommentPayload>>> ListComments(Guid id, int skip, int take, CancellationToken cancellationToken = default)
    {
        MessagingLog<UiFeedbackService>.TraceUiFeedbackEntry(_logger, "ListComments");

        try
        {
            var caller = await Caller("list the comments on", cancellationToken).ConfigureAwait(false);
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp<IReadOnlyList<UiFeedbackCommentPayload>>();

            var note = await Reachable(callerValue, id, cancellationToken).ConfigureAwait(false);
            if (!note.HasSucceeded(out _))
                return note.PassUp<IReadOnlyList<UiFeedbackCommentPayload>>();

            if (WindowProblem(skip, take) is { } problem)
                return Failure.From(problem);

            var rows = await _store.FindComments(id, skip, take, cancellationToken).ConfigureAwait(false);
            return rows.HasSucceeded(out var rowsValue)
                ? Result<IReadOnlyList<UiFeedbackCommentPayload>>.Succeeded([.. rowsValue!.Select(UiFeedbackMapping.ToCommentPayload)])
                : rows.PassUp<IReadOnlyList<UiFeedbackCommentPayload>>();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(_logger, "list the comments on", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<UiFeedbackPayload>> Agree(Guid id, CancellationToken cancellationToken = default)
    {
        MessagingLog<UiFeedbackService>.TraceUiFeedbackEntry(_logger, "Agree");

        try
        {
            var caller = await Caller("agree with", cancellationToken).ConfigureAwait(false);
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp<UiFeedbackPayload>();

            var row = await Reachable(callerValue, id, cancellationToken).ConfigureAwait(false);
            if (!row.HasSucceeded(out var rowValue))
                return row.PassUp<UiFeedbackPayload>();

            // Why refused: the person who left the comment is already counted by having written it, so their agreement would count them twice.
            if (rowValue!.AuthorUserId == callerValue.UserId)
                return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackOwnComment(_logger, id.ToString("D"), callerValue.UserId.ToString("D")));

            var held = await _store.FindAgreements([id], cancellationToken).ConfigureAwait(false);
            if (!held.HasSucceeded(out var heldValue))
                return held.PassUp<UiFeedbackPayload>();

            if (heldValue!.AgreedBy(id, callerValue.UserId))
            {
                MessagingLog<UiFeedbackService>.UiFeedbackAlreadyAgreed(_logger, id.ToString("D"), callerValue.UserId.ToString("D"));
            }
            else
            {
                var agreeing = await _userNames.Get(callerValue.UserId, cancellationToken).ConfigureAwait(false);
                if (!agreeing.HasSucceeded(out var agreeingValue))
                    return agreeing.PassUp<UiFeedbackPayload>();

                var written = await _store.AddAgreement(
                    new UiFeedbackAgreementRow { FeedbackId = id, UserId = callerValue.UserId, UserName = agreeingValue!, AgreedAt = DateTimeOffset.UtcNow },
                    cancellationToken).ConfigureAwait(false);
                if (written.IsCancelled)
                    return written.PassUp<UiFeedbackPayload>();

                if (!written.IsSuccess)
                {
                    // Why asked again: two presses of Agree at once both find no agreement and both write, and the second is refused by the table's unique key. If the
                    // agreement is there now, the person did agree and the answer is the same as for a repeat; if it is not, the write really failed.
                    var now = await _store.FindAgreements([id], cancellationToken).ConfigureAwait(false);

                    // A read that neither succeeded nor failed (a cancel) passes up whole, never as the write's failure (FDW-6830).
                    if (now.IsCancelled)
                        return now.PassUp<UiFeedbackPayload>();

                    if (!now.HasSucceeded(out var nowValue))
                        return Failure.Combine([written, now.PassUp()]);

                    if (!nowValue!.AgreedBy(id, callerValue.UserId))
                        return written.PassUp<UiFeedbackPayload>();
                }

                MessagingLog<UiFeedbackService>.UiFeedbackAgreed(_logger, id.ToString("D"), agreeingValue!);
            }

            return await Describe(callerValue, rowValue, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(_logger, "agree with", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<UiFeedbackPayload>> TakeBackAgreement(Guid id, CancellationToken cancellationToken = default)
    {
        MessagingLog<UiFeedbackService>.TraceUiFeedbackEntry(_logger, "TakeBackAgreement");

        try
        {
            var caller = await Caller("take back the agreement with", cancellationToken).ConfigureAwait(false);
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp<UiFeedbackPayload>();

            var row = await Reachable(callerValue, id, cancellationToken).ConfigureAwait(false);
            if (!row.HasSucceeded(out var rowValue))
                return row.PassUp<UiFeedbackPayload>();

            var removed = await _store.RemoveAgreement(id, callerValue.UserId, cancellationToken).ConfigureAwait(false);
            if (!removed.IsSuccess)
                return removed.PassUp<UiFeedbackPayload>();

            MessagingLog<UiFeedbackService>.UiFeedbackAgreementTakenBack(_logger, id.ToString("D"), callerValue.UserId.ToString("D"));
            return await Describe(callerValue, rowValue!, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(_logger, "take back the agreement with", ex.Message));
        }
    }

    /// <inheritdoc />
    public string Kind => UiFeedbackAlert.Kind;

    /// <inheritdoc />
    // Why every action for every comment: the reference default; a company's own choice of the set is read elsewhere (FDW-2430).
    public IReadOnlyList<string> OfferedActions { get; } = ["Acknowledge", "Snooze", "Silence", "Dismiss", "Discard"];

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<AlertSubject?>> Find(Guid id, CancellationToken cancellationToken = default)
    {
        MessagingLog<UiFeedbackService>.TraceUiFeedbackEntry(_logger, "Find an alert of");

        try
        {
            var caller = await Caller("find an alert of", cancellationToken).ConfigureAwait(false);
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp<AlertSubject?>();

            // Why no right is asked first: the alert routes ask only for a signed-in person, and a comment's alert is shown to whoever may see the comment, which
            // a person with neither right to see comments may only when it is a question put to them or one they asked.
            var found = await _store.FindRow(id, cancellationToken).ConfigureAwait(false);
            if (!found.HasSucceeded(out var foundValue))
                return found.PassUp<AlertSubject?>();

            if (foundValue is not { } row)
                return Result<AlertSubject?>.NoValue();

            var seen = await Sees(callerValue, row, cancellationToken).ConfigureAwait(false);
            if (!seen.HasSucceeded(out var seenValue))
                return seen.PassUp<AlertSubject?>();

            return seenValue ? Result<AlertSubject?>.Succeeded(new AlertSubject(row.Id, row.TenantId)) : Result<AlertSubject?>.NoValue();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(_logger, "find an alert of", ex.Message));
        }
    }

    /// <inheritdoc />
    // Why read after any action: a person who acknowledges, silences, snoozes or dismisses an alert has dealt with the notice that told them of it, so it is
    // marked read; also when it was already, so a notice left unread by an earlier failure is put right by acting again.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Acted(Guid id, IAlertAction action, CancellationToken cancellationToken = default)
    {
        MessagingLog<UiFeedbackService>.TraceUiFeedbackEntry(_logger, "Acted on an alert of");

        try
        {
            var caller = await Caller("act on an alert of", cancellationToken).ConfigureAwait(false);
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp();

            return action.ForEveryone
                ? Result.Succeeded()
                : await MarkAlertsRead(id, callerValue, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(_logger, "act on an alert of", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<UiFeedbackPayload>> Resolve(Guid id, CancellationToken cancellationToken = default)
        => Move(id, "Resolve", "Open", "Resolved", "resolved", true, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<UiFeedbackPayload>> Reopen(Guid id, CancellationToken cancellationToken = default)
        => Move(id, "Reopen", "Resolved", "Open", "reopened", false, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<UiFeedbackPayload>> Move(Guid id, string operation, string stateNow, string stateNext, string change, bool resolving, CancellationToken cancellationToken)
    {
        MessagingLog<UiFeedbackService>.TraceUiFeedbackEntry(_logger, operation);

        try
        {
            var caller = await Caller(operation.ToLowerInvariant(), cancellationToken).ConfigureAwait(false);
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp<UiFeedbackPayload>();

            var row = await Reachable(callerValue, id, cancellationToken).ConfigureAwait(false);
            if (!row.HasSucceeded(out var rowValue))
                return row.PassUp<UiFeedbackPayload>();

            if (!string.Equals(rowValue!.State, stateNow, StringComparison.Ordinal))
                return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackWrongState(_logger, id.ToString("D"), rowValue!.State));

            // Why the name is read only when resolving: reopening clears who resolved the comment and records no name.
            string? resolverName = null;
            if (resolving)
            {
                var resolver = await _userNames.Get(callerValue.UserId, cancellationToken).ConfigureAwait(false);
                if (!resolver.HasSucceeded(out var resolverValue))
                    return resolver.PassUp<UiFeedbackPayload>();

                resolverName = resolverValue;
            }

            var update = new UiFeedbackStateUpdate
            {
                State = stateNext,
                ResolvedByUserId = resolving ? callerValue.UserId : null,
                ResolvedByName = resolverName,
                ResolvedAt = resolving ? DateTimeOffset.UtcNow : null
            };

            var changed = await _store.UpdateState(id, stateNow, update, cancellationToken).ConfigureAwait(false);
            if (!changed.HasSucceeded(out var changedValue))
                return changed.PassUp<UiFeedbackPayload>();

            // Why 0 is a conflict: the update is made only while the comment is still in the state it was read in, so nothing changed means someone moved it first.
            if (changedValue == 0)
                return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackWrongState(_logger, id.ToString("D"), stateNext));

            rowValue!.State = update.State;
            rowValue!.ResolvedByUserId = update.ResolvedByUserId;
            rowValue!.ResolvedByName = update.ResolvedByName;
            rowValue!.ResolvedAt = update.ResolvedAt;
            MessagingLog<UiFeedbackService>.UiFeedbackChanged(_logger, id.ToString("D"), change, callerValue.UserId.ToString("D"));
            return await Describe(callerValue, rowValue!, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(_logger, operation.ToLowerInvariant(), ex.Message));
        }
    }

    // Tells the readers of comments and, for a question, the people who can answer for its screen. Returns the failures to report beside the saved comment.
    private async Task<IReadOnlyList<IGenericMessage>> Tell(UiFeedbackRow comment, bool question, Guid? organizationId, CancellationToken cancellationToken)
    {
        var untold = new List<Result>();
        var readers = await TellReaders(comment, question, untold, cancellationToken).ConfigureAwait(false);
        if (question)
            await TellAnswerers(comment, organizationId, readers, untold, cancellationToken).ConfigureAwait(false);

        return [.. untold.SelectMany(failed => failed.Messages)];
    }

    // Tells each person who holds the permission that answers for the question's screen, in the question's tenant and, when it was asked in an organization,
    // through what that organization grants them; not the author, and not a reader, who was told already. One answerer who could not be told does not stop
    // the others, and nothing here fails the saved question.
    private async Task TellAnswerers(UiFeedbackRow comment, Guid? organizationId, HashSet<Guid> readers, List<Result> untold, CancellationToken cancellationToken)
    {
        var feedbackId = comment.Id.ToString("D");
        var permission = await _answerers.PermissionFor(comment.Route, comment.TenantId, cancellationToken).ConfigureAwait(false);
        if (!permission.HasSucceeded(out var permissionValue))
        {
            untold.Add(permission.WithoutValue());
            return;
        }

        if (permissionValue is not { } answering)
            return;

        var lookups = new List<Result<IReadOnlyList<Guid>>>
        {
            await _holders.Get(answering, comment.TenantId, cancellationToken).ConfigureAwait(false)
        };
        if (organizationId is { } organization)
            lookups.Add(await _holders.GetInOrganization(answering, comment.TenantId, organization, cancellationToken).ConfigureAwait(false));

        var answerers = new HashSet<Guid>();
        foreach (var lookup in lookups)
        {
            if (lookup.HasSucceeded(out var lookupValue) && lookupValue is { } found)
                answerers.UnionWith(found);
            else
                untold.Add(lookup.Caused(MessagingLog<UiFeedbackService>.UiFeedbackAnswerersNotFound(_logger, feedbackId, answering, lookup.CurrentMessage)).WithoutValue());
        }

        answerers.Remove(comment.AuthorUserId);
        answerers.ExceptWith(readers);

        var told = 0;
        foreach (var answerer in answerers)
        {
            var sent = await _messages.CreateMessage(AlertFor(comment, answerer, true), cancellationToken).ConfigureAwait(false);
            if (sent.HasSucceeded(out _))
                told++;
            else
                untold.Add(sent.Caused(MessagingLog<UiFeedbackService>.UiFeedbackAnswererNotTold(_logger, feedbackId, answerer.ToString("D"), sent.CurrentMessage)).WithoutValue());
        }

        MessagingLog<UiFeedbackService>.UiFeedbackAnswerersTold(_logger, feedbackId, told, answering);
    }

    // Tells each person who can read comments, in the comment's tenant and on the platform, except the author, and answers who they are. The failures go to
    // untold, to report beside the saved comment: one reader who could not be told does not stop the others from being told.
    private async Task<HashSet<Guid>> TellReaders(UiFeedbackRow comment, bool question, List<Result> untold, CancellationToken cancellationToken)
    {
        var feedbackId = comment.Id.ToString("D");

        // Each lookup stands on its own: a failed one is reported, and the readers the other found are still told.
        var readers = new HashSet<Guid>();
        var lookups = new List<Result<IReadOnlyList<Guid>>>
        {
            await _holders.Get(ReadPermission, comment.TenantId, cancellationToken).ConfigureAwait(false),
            await _holders.GetOnPlatform(ReadPermission, cancellationToken).ConfigureAwait(false)
        };
        foreach (var lookup in lookups)
        {
            if (lookup.HasSucceeded(out var lookupValue) && lookupValue is { } found)
                readers.UnionWith(found);
            else
                untold.Add(lookup.Caused(MessagingLog<UiFeedbackService>.UiFeedbackReadersNotFound(_logger, feedbackId, lookup.CurrentMessage)).WithoutValue());
        }

        readers.Remove(comment.AuthorUserId);

        var told = 0;
        foreach (var reader in readers)
        {
            var sent = await _messages.CreateMessage(AlertFor(comment, reader, question), cancellationToken).ConfigureAwait(false);
            if (sent.HasSucceeded(out _))
                told++;
            else
                untold.Add(sent.Caused(MessagingLog<UiFeedbackService>.UiFeedbackReaderNotTold(_logger, feedbackId, reader.ToString("D"), sent.CurrentMessage)).WithoutValue());
        }

        MessagingLog<UiFeedbackService>.UiFeedbackReadersTold(_logger, feedbackId, told);
        return readers;
    }

    private static CreateMessageRequest AlertFor(UiFeedbackRow comment, Guid reader, bool question)
    {
        var id = comment.Id.ToString("D");
        return new CreateMessageRequest
        {
            TenantId = comment.TenantId,
            RecipientUserId = reader,
            SenderUserId = comment.AuthorUserId,
            MessageType = AlertType,
            Severity = UiFeedbackUrgencies.ByName(comment.Urgency).Severity,
            Subject = question ? $"{comment.AuthorName} asked a question on {comment.Route}" : $"{comment.AuthorName} left a UI comment on {comment.Route}",
            Body = comment.Body,
            ResourceType = AlertType,
            ResourceId = id,
            ReferenceId = id,
            ActionType = "Open",
            ActionUrl = $"/feedback/{id}"
        };
    }

    // The person's alerts about the comment are the messages of type UiFeedback to them that carry its identifier as their reference.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> MarkAlertsRead(Guid feedbackId, UiFeedbackCaller caller, CancellationToken cancellationToken)
    {
        var alerts = await _messages.GetMessages(
            new MessageQuery { UserId = caller.UserId, MessageType = AlertType, ReferenceId = feedbackId.ToString("D") }, cancellationToken).ConfigureAwait(false);
        if (!alerts.HasSucceeded(out var alertsValue) || alertsValue is null)
            return alerts.PassUp();

        foreach (var alert in alertsValue.Where(alert => alert.ReadAt is null))
        {
            var read = await _messages.MarkRead(alert.Id, cancellationToken).ConfigureAwait(false);
            if (!read.IsSuccess)
                return read;
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<UiFeedbackCaller>> Caller(string operation, CancellationToken cancellationToken)
    {
        if (_authContext.Current is not { IsAuthenticated: true } context
            || !Guid.TryParse(context.UserId, out var userId)
            || context.ActiveTenantId is not { } tenantId)
            return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackCallerRequired(_logger, operation));

        var reach = await _scopes.ToReachRows(context, cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue))
            return reach.PassUp<UiFeedbackCaller>();

        var permissions = context.Permissions.ToList();
        return Result<UiFeedbackCaller>.Succeeded(new UiFeedbackCaller(
            userId,
            tenantId,
            reachValue!,
            PermissionCoverage.Covers(permissions, ReadPermission),
            PermissionCoverage.Covers(permissions, WritePermission),
            context.ActiveOrgId,
            permissions));
    }

    // A comment the caller does not reach does not exist for them.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<UiFeedbackRow>> Reachable(UiFeedbackCaller caller, Guid id, CancellationToken cancellationToken)
    {
        var found = await _store.FindRow(id, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<UiFeedbackRow>();

        if (foundValue is not { } row)
            return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackNotFound(_logger, id.ToString("D")));

        var seen = await Sees(caller, row, cancellationToken).ConfigureAwait(false);
        if (!seen.HasSucceeded(out var seenValue))
            return seen.PassUp<UiFeedbackRow>();

        return seenValue
            ? Result<UiFeedbackRow>.Succeeded(row)
            : Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackNotFound(_logger, id.ToString("D")));
    }

    // MaySee for one comment, reading its tags only when the rights the caller holds do not decide.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> Sees(UiFeedbackCaller caller, UiFeedbackRow row, CancellationToken cancellationToken)
    {
        if (!caller.Scope.Reaches(row.TenantId) || caller.SeesAll || row.AuthorUserId == caller.UserId)
            return await MaySee(caller, row, [], cancellationToken).ConfigureAwait(false);

        var tags = await _store.FindTags([row.Id], cancellationToken).ConfigureAwait(false);
        return tags.HasSucceeded(out var tagsValue) ? await MaySee(caller, row, tagsValue![row.Id], cancellationToken).ConfigureAwait(false) : tags.PassUp<bool>();
    }

    // Whether the caller may see a comment: it is in their company's reach, and they hold the read right, wrote it, hold the write right and it is not a
    // security issue, or it is a question put to them. A security issue is an urgency whose collection entry needs acknowledging, never one picked out by its
    // name (FDW-2246).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> MaySee(UiFeedbackCaller caller, UiFeedbackRow row, IEnumerable<string> tags, CancellationToken cancellationToken)
    {
        if (!caller.Scope.Reaches(row.TenantId))
            return Result<bool>.Succeeded(false);

        if (caller.SeesAll || row.AuthorUserId == caller.UserId)
            return Result<bool>.Succeeded(true);

        if (caller.Writes)
        {
            var urgency = UiFeedbackUrgencies.ByName(row.Urgency);
            if (ReferenceEquals(urgency, UiFeedbackUrgencies.NotFound))
                return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(
                    _logger, "decide who may see", $"comment {row.Id:D} carries the urgency '{row.Urgency}', which UiFeedbackUrgencies does not declare"));

            if (!urgency.NeedsAcknowledgement)
                return Result<bool>.Succeeded(true);
        }

        return await AskedOf(caller, row, tags, cancellationToken).ConfigureAwait(false);
    }

    // Whether a comment is a question put to the caller: a tag of it asks for an answer, and the caller's session holds the permission the setting maps its
    // route to. The session's permissions are the roles the person holds in the tenant they act in and what the organization they act in grants them.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> AskedOf(UiFeedbackCaller caller, UiFeedbackRow row, IEnumerable<string> tags, CancellationToken cancellationToken)
    {
        if (!IsQuestion(tags))
            return Result<bool>.Succeeded(false);

        var permission = await _answerers.PermissionFor(row.Route, row.TenantId, cancellationToken).ConfigureAwait(false);
        if (!permission.HasSucceeded(out var permissionValue))
            return permission.PassUp<bool>();

        return Result<bool>.Succeeded(permissionValue is { } answering && PermissionCoverage.Covers(caller.Permissions, answering));
    }

    // Whether the caller takes part in a question: it is one, and they asked it or it was put to them.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> InQuestion(UiFeedbackCaller caller, UiFeedbackRow row, CancellationToken cancellationToken)
    {
        var tags = await _store.FindTags([row.Id], cancellationToken).ConfigureAwait(false);
        if (!tags.HasSucceeded(out var tagsValue))
            return tags.PassUp<bool>();

        if (!IsQuestion(tagsValue![row.Id]))
            return Result<bool>.Succeeded(false);

        return row.AuthorUserId == caller.UserId ? Result<bool>.Succeeded(true) : await AskedOf(caller, row, tagsValue![row.Id], cancellationToken).ConfigureAwait(false);
    }

    // The comments of a list the caller may see, with their tags, and whether the list pages over a window rather than the store's own paging.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(IReadOnlyList<UiFeedbackRow> Rows, ILookup<Guid, string> Tags, bool Windowed)>> VisibleRows(
        UiFeedbackCaller caller, UiFeedbackQuery query, UiFeedbackListRequest request, CancellationToken cancellationToken)
    {
        if (query.Mine)
            request.Filter.AuthorUserId = caller.UserId;

        // Why the questions are picked out after the read: which comments were put to the caller follows from their tags and from the setting that maps
        // routes to permissions, neither of which the store can filter by. A caller who holds neither right to see comments sees their own and those.
        var asked = query.AskedOfMe || (!caller.SeesAll && !caller.Writes);
        List<UiFeedbackFilter> reads = caller.SeesAll || asked ? [request.Filter] : NarrowedFilters(request.Filter, caller.UserId);
        var windowed = request.NeedsWindow || reads.Count > 1 || asked;
        var read = await ReadRows(reads, request, windowed, cancellationToken).ConfigureAwait(false);
        // A None of the rows passes up as it is; the rows are never forced (FDW-8862).
        if (!read.HasSucceeded(out var readValue) || readValue is null)
            return read.PassUp<(IReadOnlyList<UiFeedbackRow>, ILookup<Guid, string>, bool)>();

        var tags = await _store.FindTags([.. readValue.Select(row => row.Id)], cancellationToken).ConfigureAwait(false);
        if (!tags.HasSucceeded(out var tagsValue))
            return tags.PassUp<(IReadOnlyList<UiFeedbackRow>, ILookup<Guid, string>, bool)>();

        var rows = asked ? await PutToCaller(caller, readValue, tagsValue!, query.AskedOfMe, cancellationToken).ConfigureAwait(false) : Result<IReadOnlyList<UiFeedbackRow>>.Succeeded(readValue);
        if (!rows.HasSucceeded(out var rowsValue))
            return rows.PassUp<(IReadOnlyList<UiFeedbackRow>, ILookup<Guid, string>, bool)>();

        var seen = await EveryRowSeen(caller, rowsValue!, tagsValue!, cancellationToken).ConfigureAwait(false);
        if (!seen.IsSuccess)
            return seen.PassUp<(IReadOnlyList<UiFeedbackRow>, ILookup<Guid, string>, bool)>();

        return Result<(IReadOnlyList<UiFeedbackRow>, ILookup<Guid, string>, bool)>.Succeeded((rowsValue!, tagsValue!, windowed));
    }

    // Why checked again after the query narrowed by tenant and by who may see what: a query built with no tenant would return everyone's comments, so the
    // rule the single read applies (Reachable) is applied to every row of the page, and a row the caller may not see fails the list loudly.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> EveryRowSeen(UiFeedbackCaller caller, IReadOnlyList<UiFeedbackRow> rows, ILookup<Guid, string> tags, CancellationToken cancellationToken)
    {
        foreach (var row in rows)
        {
            var seen = await MaySee(caller, row, tags[row.Id], cancellationToken).ConfigureAwait(false);
            if (!seen.HasSucceeded(out var seenValue))
                return seen.PassUp();

            if (!seenValue)
                return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(
                    _logger, "list", $"the store returned comment {row.Id:D}, which the caller may not see"));
        }

        return Result.Succeeded();
    }

    // The comments of a read a caller is shown when only the questions put to them are listed, or when they hold neither right to see comments (then their
    // own as well).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<UiFeedbackRow>>> PutToCaller(
        UiFeedbackCaller caller, IReadOnlyList<UiFeedbackRow> rows, ILookup<Guid, string> tags, bool onlyAsked, CancellationToken cancellationToken)
    {
        var kept = new List<UiFeedbackRow>();
        foreach (var row in rows)
        {
            // Why a row out of the caller's reach is not dropped here: the list fails loudly on it afterwards, as it does for any read the store got wrong.
            if (!onlyAsked && row.AuthorUserId == caller.UserId)
            {
                kept.Add(row);
                continue;
            }

            var asked = await AskedOf(caller, row, tags[row.Id], cancellationToken).ConfigureAwait(false);
            if (!asked.HasSucceeded(out var askedValue))
                return asked.PassUp<IReadOnlyList<UiFeedbackRow>>();

            if (askedValue)
                kept.Add(row);
        }

        return Result<IReadOnlyList<UiFeedbackRow>>.Succeeded(kept);
    }

    private static bool IsQuestion(IEnumerable<string> tags) => tags.Any(tag => UiFeedbackTags.ByName(tag).AsksForAnAnswer);

    // The reads that together give a caller without the read right what they may see: the comments of every urgency that is not a security issue, and their own
    // comments of the urgencies that are. The two sets do not overlap, so their union has no duplicate.
    private static List<UiFeedbackFilter> NarrowedFilters(UiFeedbackFilter filter, Guid userId)
    {
        if (filter.Urgency is not null)
        {
            var stated = filter.Copy();
            if (UiFeedbackUrgencies.ByName(filter.Urgency).NeedsAcknowledgement)
                stated.AuthorUserId = userId;

            return [stated];
        }

        var safe = filter.Copy();
        safe.Urgencies = [.. UiFeedbackUrgencies.All().Where(urgency => !urgency.NeedsAcknowledgement).Select(urgency => urgency.Name)];
        var reads = new List<UiFeedbackFilter> { safe };

        var security = UiFeedbackUrgencies.All().Where(urgency => urgency.NeedsAcknowledgement).Select(urgency => urgency.Name).ToList();
        if (security.Count > 0)
        {
            var own = filter.Copy();
            own.Urgencies = security;
            own.AuthorUserId = userId;
            reads.Add(own);
        }

        return reads;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<UiFeedbackRow>>> ReadRows(
        List<UiFeedbackFilter> reads, UiFeedbackListRequest request, bool windowed, CancellationToken cancellationToken)
    {
        if (reads.Count == 1)
            return windowed
                ? await _store.FindRows(reads[0], 0, WindowSize, cancellationToken).ConfigureAwait(false)
                : await _store.FindRows(reads[0], request.Skip, request.Take, cancellationToken).ConfigureAwait(false);

        var merged = new List<UiFeedbackRow>();
        foreach (var read in reads)
        {
            var rows = await _store.FindRows(read, 0, WindowSize, cancellationToken).ConfigureAwait(false);
            if (!rows.HasSucceeded(out var rowsValue))
                return rows;

            merged.AddRange(rowsValue!);
        }

        return Result<IReadOnlyList<UiFeedbackRow>>.Succeeded([.. merged.DistinctBy(row => row.Id).OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id)]);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<UiFeedbackRow>> Own(UiFeedbackCaller caller, Guid id, string action, CancellationToken cancellationToken)
    {
        var row = await Reachable(caller, id, cancellationToken).ConfigureAwait(false);
        return row.HasSucceeded(out var rowValue) && rowValue!.AuthorUserId != caller.UserId
            ? Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackNotYours(_logger, id.ToString("D"), caller.UserId.ToString("D"), action))
            : row;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<UiFeedbackPayload>> Describe(UiFeedbackCaller caller, UiFeedbackRow row, CancellationToken cancellationToken)
    {
        var tags = await _store.FindTags([row.Id], cancellationToken).ConfigureAwait(false);
        if (!tags.HasSucceeded(out var tagsValue))
            return tags.PassUp<UiFeedbackPayload>();

        var anchors = await _store.FindAnchors([row.Id], cancellationToken).ConfigureAwait(false);
        if (!anchors.HasSucceeded(out var anchorsValue))
            return anchors.PassUp<UiFeedbackPayload>();

        var acknowledged = await _alerts.FindAlertsActedOn(UiFeedbackAlert.Kind, [row.Id], caller.UserId, UiFeedbackAlert.AcknowledgeAction, cancellationToken).ConfigureAwait(false);
        if (!acknowledged.HasSucceeded(out var acknowledgedValue))
            return acknowledged.PassUp<UiFeedbackPayload>();

        var agreements = await _store.FindAgreements([row.Id], cancellationToken).ConfigureAwait(false);
        if (!agreements.HasSucceeded(out var agreementsValue))
            return agreements.PassUp<UiFeedbackPayload>();

        var comments = await _store.FindCommentCounts([row.Id], cancellationToken).ConfigureAwait(false);
        return comments.HasSucceeded(out var commentsValue)
            ? Result<UiFeedbackPayload>.Succeeded(UiFeedbackMapping.ToPayload(row, tagsValue![row.Id], anchorsValue![row.Id], caller.UserId, acknowledgedValue!.Contains(row.Id), agreementsValue!, commentsValue!))
            : comments.PassUp<UiFeedbackPayload>();
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<UiFeedbackListRequest> ListRequestFor(UiFeedbackCaller caller, UiFeedbackQuery query)
    {
        var canonicalState = string.Empty;
        var canonicalUrgency = string.Empty;
        var canonicalTag = string.Empty;

        var problem = ListWindowProblem(query)
            ?? (query.State is null ? null : UiFeedbackChecks.StateProblem(_logger, query.State, out canonicalState))
            ?? (query.Route is not null && string.IsNullOrWhiteSpace(query.Route) ? MessagingLog<UiFeedbackService>.UiFeedbackFieldInvalid(_logger, "route", "is blank; leave it out to list every screen") : null)
            ?? (query.Urgency is null ? null : UiFeedbackChecks.UrgencyProblem(_logger, query.Urgency, out canonicalUrgency))
            ?? (query.Tag is null ? null : UiFeedbackChecks.TagProblem(_logger, query.Tag, out canonicalTag));
        if (problem is not null)
            return Failure.From(problem);

        var filter = new UiFeedbackFilter
        {
            TenantId = caller.Scope.TenantId,
            ExcludedTenantId = caller.Scope.ExcludedTenantId,
            State = query.State is null ? null : canonicalState,
            Route = query.Route,
            Urgency = query.Urgency is null ? null : canonicalUrgency
        };
        return Result<UiFeedbackListRequest>.Succeeded(new UiFeedbackListRequest(filter, query.Tag is null ? null : canonicalTag, query.SortByUrgency, query.Skip, query.Take));
    }

    [ReturnsResultCodes(21001)]
    private IGenericMessage? ListWindowProblem(UiFeedbackQuery query) => WindowProblem(query.Skip, query.Take);

    [ReturnsResultCodes(21001)]
    private IGenericMessage? WindowProblem(int skip, int take)
    {
        if (skip < 0)
            return MessagingLog<UiFeedbackService>.UiFeedbackFieldInvalid(_logger, "skip", "must not be negative");

        return take < 1 || take > Limits.MaxPageSize
            ? MessagingLog<UiFeedbackService>.UiFeedbackFieldInvalid(_logger, "take", $"must be from 1 to {Limits.MaxPageSize}")
            : null;
    }

    [ReturnsResultCodes(91001)]
    private Result<IReadOnlyList<UiFeedbackPayload>> Page(
        UiFeedbackCaller caller,
        UiFeedbackListRequest request,
        bool windowed,
        IReadOnlyList<UiFeedbackRow> rows,
        ILookup<Guid, string> tags,
        ILookup<Guid, string> anchors,
        HashSet<Guid> acknowledged,
        UiFeedbackAgreements agreements,
        UiFeedbackCommentCounts comments)
    {
        var payloads = rows.Select(row => UiFeedbackMapping.ToPayload(row, tags[row.Id], anchors[row.Id], caller.UserId, acknowledged.Contains(row.Id), agreements, comments));
        if (request.Tag is not null)
            payloads = payloads.Where(payload => payload.Tags.Contains(request.Tag, StringComparer.Ordinal));

        if (request.ByUrgency)
        {
            // Why checked here: a comment saved with an urgency the collection no longer declares has no rank, and ordering it anywhere would be a guess.
            if (rows.FirstOrDefault(row => ReferenceEquals(UiFeedbackUrgencies.ByName(row.Urgency), UiFeedbackUrgencies.NotFound)) is { } undeclared)
                return Failure.From(MessagingLog<UiFeedbackService>.UiFeedbackUnexpected(
                    _logger, "list", $"comment {undeclared.Id:D} carries the urgency '{undeclared.Urgency}', which UiFeedbackUrgencies does not declare"));

            payloads = payloads
                .OrderByDescending(payload => UiFeedbackUrgencies.ByName(payload.Urgency).Rank)
                .ThenByDescending(payload => payload.CreatedAt);
        }

        if (windowed)
            payloads = payloads.Skip(request.Skip).Take(request.Take);

        return Result<IReadOnlyList<UiFeedbackPayload>>.Succeeded(payloads.ToList());
    }
}
