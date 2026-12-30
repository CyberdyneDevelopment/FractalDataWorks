using Fdw.Services.Etl.Content;
using Fdw.Services.Pipelines.Abstractions.Content;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Data;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.AnswerRequests;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Pipelines.Runs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Execution.Answering;

/// <summary>
/// The answer requests of runs (FDW-6142), the rows of <c>etl.PipelineAnswerRequest</c> and its children in the operational store. Asking, answering and starting are each held by the store, not by memory:
/// a unique key on the asking step refuses a second request for it, one conditional update (the request is Open, is the caller's and has not ended) says by the rows it changed whether this call owns the answer,
/// and the start of the continuation is a claim under the asking run's chain (<see cref="IPipelineStepClaims"/>) that only one call can make.
/// </summary>
/// <remarks>
/// <para>
/// The person is the caller, read by the rule every run's person is read by (<see cref="RunPerson"/>), and the tenant is the caller's own active tenant (<see cref="RunTenant"/>); nothing a request carries names either.
/// What the person is shown and the continuation's arguments and roles are written when the run asks and read from the rows when it starts, so the answer states its text and nothing else.
/// </para>
/// <para>
/// Why the continuation's start is not retried after a failure: an answer is taken once. A start that failed is recorded as failed and refused the same way again, and a start whose host went down mid-start
/// recorded no outcome, so nobody can say whether the continuation began; it is refused and says so (the stance FDW-6139 takes for a step with an outside effect).
/// </para>
/// </remarks>
public sealed class AnswerRequests : IAnswerRequests
{
    /// <summary>The start of the component name the claim of an answered step is made under; a component of a graph cannot be named so, or its claim could be taken for the answered step's.</summary>
    public const string ClaimNamePrefix = "AnswerRequest:";

    private const string PathName = "etl";
    private const string RequestContainerName = "PipelineAnswerRequest";
    private const string ShownContainerName = "PipelineAnswerRequestShown";
    private const string ArgumentContainerName = "PipelineAnswerRequestArgument";
    private const string RoleContainerName = "PipelineAnswerRequestRole";
    private const string ContentContainerName = "PipelineAnswerRequestContent";
    private const string TriggerSourcePrefix = "Answer:";

    private readonly IDataGatewayProvider _gateways;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly IPipelineRuns _runs;
    private readonly IPipelineStepClaims _claims;
    private readonly RunTenantReach _reach;
    private readonly IPipelineClosures _closures;
    private readonly TimeProvider _time;
    private readonly IHostPipelineRuns _pipelineRuns;
    private readonly ILogger<AnswerRequests> _logger;

    /// <summary>Initializes a new instance of the <see cref="AnswerRequests"/> class.</summary>
    /// <param name="gateways">Gives the data gateway the operational store is reached through.</param>
    /// <param name="authentication">Gives the caller, who is the person that answers.</param>
    /// <param name="runs">Starts the continuation, as the caller.</param>
    /// <param name="claims">Claims the start of the continuation, so it is made once.</param>
    /// <param name="time">The clock a request's end is judged against.</param>
    /// <param name="pipelineRuns">The host's pipeline runs, which name the operational store.</param>
    /// <param name="reach">Checks the caller's tenant before a read or a write.</param>
    /// <param name="closures">Reads what a continuation holds now, to compare with what the question was asked with.</param>
    /// <param name="logger">The logger.</param>
    public AnswerRequests(
        IDataGatewayProvider gateways, IAuthenticationContextAccessor authentication, IPipelineRuns runs, IPipelineStepClaims claims, TimeProvider time, IHostPipelineRuns pipelineRuns,
        RunTenantReach reach, IPipelineClosures closures,
        ILogger<AnswerRequests>? logger = null)
    {
        _gateways = gateways;
        _authentication = authentication;
        _runs = runs;
        _claims = claims;
        _time = time;
        _pipelineRuns = pipelineRuns;
        _reach = reach;
        _closures = closures;
        _logger = logger ?? NullLogger<AnswerRequests>.Instance;
    }

    private sealed record Caller(Guid Person, Guid Tenant);

    private static string Keeping => AnswerRequestStates.ByName("Keeping").Name;

    private static string Open => AnswerRequestStates.ByName("Open").Name;

    private static string Answered => AnswerRequestStates.ByName("Answered").Name;

    private static string Started => AnswerRequestStates.ByName("Started").Name;

    private static string Expired => AnswerRequestStates.ByName("Expired").Name;

    private IDataGateway Gateway => _gateways.ByName(DataGatewayNames.HostServices);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<AnswerRequestKept>> Ask(AnswerRequestAsk ask, CancellationToken cancellationToken = default)
    {
        if (_pipelineRuns.OperationalConnection is not { Length: > 0 } store)
            return Failure.From(AnswerRequestLog<AnswerRequests>.OperationalStoreNotNamed(_logger, "Ask"));

        if (Problem(ask) is { IsSuccess: false } problem)
            return problem.PassUp<AnswerRequestKept>();

        var reached = await _reach.ToChange(ask.TenantId, "the keeping of an answer request", cancellationToken).ConfigureAwait(false);
        if (!reached.IsSuccess)
            return reached.PassUp<AnswerRequestKept>();

        var row = RowOf(ask, _time.GetUtcNow());
        var inserted = await Gateway.Execute<int>(Insert.Into<EtlPipelineAnswerRequestRecord>(RequestContainerName).DataStore(store).Path(PathName).Value(row), cancellationToken).ConfigureAwait(false);
        if (inserted.IsCancelled)
            return inserted.PassUp<AnswerRequestKept>();

        var isNew = true;
        if (inserted.IsFailure)
        {
            // Why the refusal is read back and not read from its text: the unique key on the asking step is what refuses a second request, so the row that is there says whether this step asked before.
            var earlier = await ReadByStep(store, ask, inserted.PassUp(), cancellationToken).ConfigureAwait(false);
            if (!earlier.HasSucceeded(out var earlierValue) || earlierValue is not { } existing)
                return earlier.PassUp<AnswerRequestKept>();

            row = existing;
            isNew = false;
        }

        if (string.Equals(row.StateName, Keeping, StringComparison.Ordinal))
        {
            var kept = await KeepParts(store, ask, row, cancellationToken).ConfigureAwait(false);
            if (!kept.IsSuccess)
                return kept.PassUp<AnswerRequestKept>();

            row.StateName = Open;
        }

        var request = await Present(store, row, cancellationToken).ConfigureAwait(false);
        if (!request.HasSucceeded(out var requestValue) || requestValue is not { } read)
            return request.PassUp<AnswerRequestKept>();

        _ = isNew
            ? AnswerRequestLog<AnswerRequests>.Kept(_logger, row.Id, row.PersonId, ask.ComponentName, ask.ExecutionId, row.ExpiresAt)
            : AnswerRequestLog<AnswerRequests>.AlreadyKept(_logger, ask.ComponentName, ask.ExecutionId, row.Id);
        return Result<AnswerRequestKept>.Succeeded(new AnswerRequestKept(read, isNew));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Announced(Guid tenantId, Guid requestId, CancellationToken cancellationToken = default)
    {
        if (_pipelineRuns.OperationalConnection is not { Length: > 0 } store)
            return Failure.From(AnswerRequestLog<AnswerRequests>.OperationalStoreNotNamed(_logger, "Announced"));

        var reached = await _reach.ToChange(tenantId, "the announcement of an answer request", cancellationToken).ConfigureAwait(false);
        if (!reached.IsSuccess)
            return reached;

        var written = await Gateway.Execute<int>(
            Update.In<EtlPipelineAnswerRequestAnnounced>(RequestContainerName).DataStore(store).Path(PathName).Where("Id", requestId).Where("TenantId", tenantId)
                .Value(new EtlPipelineAnswerRequestAnnounced { AnnouncedAt = _time.GetUtcNow() }),
            cancellationToken).ConfigureAwait(false);
        if (written.IsCancelled)
            return written.WithoutValue();

        if (!written.HasSucceeded(out var writtenValue))
            return written.Caused(AnswerRequestLog<AnswerRequests>.NotAnnouncedRecorded(_logger, requestId, written.CurrentMessage)).PassUp();

        return writtenValue > 0
            ? Result.Succeeded()
            : Failure.From(AnswerRequestLog<AnswerRequests>.NotAnnouncedRecorded(_logger, requestId, "no request has that id in the tenant"));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<AnswerRequestAnswered>> Answer(Guid requestId, string answer, CancellationToken cancellationToken = default)
    {
        var caller = CallerOf("Answer");
        if (!caller.HasSucceeded(out var callerValue) || callerValue is not { } who)
            return caller.PassUp<AnswerRequestAnswered>();

        if (_pipelineRuns.OperationalConnection is not { Length: > 0 } store)
            return Failure.From(AnswerRequestLog<AnswerRequests>.OperationalStoreNotNamed(_logger, "Answer"));

        if (string.IsNullOrWhiteSpace(answer))
            return Failure.From(AnswerRequestLog<AnswerRequests>.AnswerEmpty(_logger, requestId));

        var now = _time.GetUtcNow();
        var due = await ExpireDue(store, who, now, cancellationToken).ConfigureAwait(false);
        if (!due.IsSuccess)
            return due.PassUp<AnswerRequestAnswered>();

        var found = await ReadOwn(store, who, requestId, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } row)
            return found.PassUp<AnswerRequestAnswered>();

        // Why before the answer is taken (FDW-11040): a request whose continuation changed stays unanswered, with the reason.
        if (AnswerRequestStates.ByName(row.StateName).AcceptsAnAnswer)
        {
            var same = await ContinuationAsAsked(store, row, cancellationToken).ConfigureAwait(false);
            if (!same.IsSuccess)
                return same.PassUp<AnswerRequestAnswered>();
        }

        var taken = await TakeTheAnswer(store, who, row, answer, now, cancellationToken).ConfigureAwait(false);
        if (!taken.HasSucceeded(out var takenValue) || takenValue is not { } answered)
            return taken.PassUp<AnswerRequestAnswered>();

        return await StartContinuation(store, answered, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<AnswerRequest>>> List(CancellationToken cancellationToken = default)
    {
        var caller = CallerOf("List");
        if (!caller.HasSucceeded(out var callerValue) || callerValue is not { } who)
            return caller.PassUp<IReadOnlyList<AnswerRequest>>();

        if (_pipelineRuns.OperationalConnection is not { Length: > 0 } store)
            return Failure.From(AnswerRequestLog<AnswerRequests>.OperationalStoreNotNamed(_logger, "List"));

        var due = await ExpireDue(store, who, _time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (!due.IsSuccess)
            return due.PassUp<IReadOnlyList<AnswerRequest>>();

        var rows = await Gateway.Execute<IEnumerable<EtlPipelineAnswerRequestRecord>>(
            Query.From<EtlPipelineAnswerRequestRecord>(store, PathName, RequestContainerName)
                .Where("TenantId", who.Tenant).Where("PersonId", who.Person).Where("StateName", Open).Build(),
            cancellationToken).ConfigureAwait(false);
        if (rows.IsCancelled)
            return rows.PassUp<IReadOnlyList<AnswerRequest>>();

        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
            return rows.Caused(AnswerRequestLog<AnswerRequests>.NotRead(_logger, "the open requests", rows.CurrentMessage)).PassUp<IReadOnlyList<AnswerRequest>>();

        List<AnswerRequest> requests = [];
        foreach (var row in rowsValue.OrderBy(row => row.AskedAt))
        {
            var presented = await Present(store, row, cancellationToken).ConfigureAwait(false);
            if (!presented.HasSucceeded(out var presentedValue) || presentedValue is not { } request)
                return presented.PassUp<IReadOnlyList<AnswerRequest>>();

            requests.Add(request);
        }

        return Result<IReadOnlyList<AnswerRequest>>.Succeeded(requests);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<AnswerRequest>> Read(Guid requestId, CancellationToken cancellationToken = default)
    {
        var caller = CallerOf("Read");
        if (!caller.HasSucceeded(out var callerValue) || callerValue is not { } who)
            return caller.PassUp<AnswerRequest>();

        if (_pipelineRuns.OperationalConnection is not { Length: > 0 } store)
            return Failure.From(AnswerRequestLog<AnswerRequests>.OperationalStoreNotNamed(_logger, "Read"));

        var due = await ExpireDue(store, who, _time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (!due.IsSuccess)
            return due.PassUp<AnswerRequest>();

        var found = await ReadOwn(store, who, requestId, cancellationToken).ConfigureAwait(false);
        return !found.HasSucceeded(out var foundValue) || foundValue is not { } row
            ? found.PassUp<AnswerRequest>()
            : await Present(store, row, cancellationToken).ConfigureAwait(false);
    }

    // What an ask must state to be kept: the first thing wrong, as a failure with a message of its own, or a success when nothing is.
    [ReturnsResultCodes(21440)]
    [ReturnsResultCodeRange(21434, 21436)]
    [ReturnsResultCodeRange(21455, 21458)]
    private Result Problem(AnswerRequestAsk ask)
    {
        if (ReferenceEquals(AnswerRequestKinds.ByName(ask.KindName), AnswerRequestKinds.NotFound))
            return Failure.From(AnswerRequestLog<AnswerRequests>.KindUnknown(_logger, ask.ComponentName, ask.KindName));

        if (ask.ExpiresAfterSeconds <= 0)
            return Failure.From(AnswerRequestLog<AnswerRequests>.ExpiryNotPositive(_logger, ask.ComponentName, ask.PolicyName));

        if (string.IsNullOrWhiteSpace(ask.ComponentName) || string.IsNullOrWhiteSpace(ask.PolicyName) || string.IsNullOrWhiteSpace(ask.CallName) || string.IsNullOrWhiteSpace(ask.AnswerParameterName))
            return Failure.From(AnswerRequestLog<AnswerRequests>.AskNamesMissing(_logger, ask.ExecutionId));

        var shown = ShownProblem(ask);
        return !shown.IsSuccess ? shown : ArgumentProblem(ask);
    }

    [ReturnsResultCodes(21457)]
    [ReturnsResultCodeRange(21434, 21435)]
    private Result ShownProblem(AnswerRequestAsk ask)
    {
        if (!ask.Shown.Any(shown => string.Equals(shown.Key, AnswerRequestShown.Title, StringComparison.Ordinal)))
            return Failure.From(AnswerRequestLog<AnswerRequests>.NoTitleShown(_logger, ask.ComponentName));

        var options = ask.Shown.Count(shown => string.Equals(shown.Key, AnswerRequestShown.Option, StringComparison.Ordinal));
        var mustBeAnOption = AnswerRequestKinds.ByName(ask.KindName).AnswerMustBeAnOption;
        if (mustBeAnOption && options == 0)
            return Failure.From(AnswerRequestLog<AnswerRequests>.ChoiceNeedsOptions(_logger, ask.ComponentName));

        return !mustBeAnOption && options > 0 ? Failure.From(AnswerRequestLog<AnswerRequests>.QuestionTakesNoOptions(_logger, ask.ComponentName)) : Result.Succeeded();
    }

    [ReturnsResultCodes(21436, 21458)]
    private Result ArgumentProblem(AnswerRequestAsk ask)
    {
        if (ask.Arguments.Any(argument => string.Equals(argument.Key, ask.AnswerParameterName, StringComparison.OrdinalIgnoreCase)))
            return Failure.From(AnswerRequestLog<AnswerRequests>.ArgumentNamedLikeTheAnswer(_logger, ask.ComponentName, ask.AnswerParameterName));

        return ask.Arguments.Select(argument => argument.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() == ask.Arguments.Count
            ? Result.Succeeded()
            : Failure.From(AnswerRequestLog<AnswerRequests>.ArgumentsRepeated(_logger, ask.ComponentName));
    }

    private static EtlPipelineAnswerRequestRecord RowOf(AnswerRequestAsk ask, DateTimeOffset now) => new()
    {
        TenantId = ask.TenantId,
        PersonId = ask.PersonId,
        ExecutionId = ask.ExecutionId,
        ClaimRootId = ask.ClaimRootId,
        ComponentName = ask.ComponentName,
        Iteration = ask.Iteration,
        KindName = ask.KindName,
        PolicyName = ask.PolicyName,
        CallName = ask.CallName,
        ContinuationPipelineId = ask.ContinuationPipelineId,
        AnswerParameterName = ask.AnswerParameterName,
        GrantId = ask.GrantId,
        StateName = Keeping,
        AskedAt = now,
        ExpiresAt = now.AddSeconds(ask.ExpiresAfterSeconds)
    };

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<EtlPipelineAnswerRequestRecord>> ReadByStep(string store, AnswerRequestAsk ask, Result insertRefusal, CancellationToken cancellationToken)
    {
        var read = await Gateway.Execute<IEnumerable<EtlPipelineAnswerRequestRecord>>(
            Query.From<EtlPipelineAnswerRequestRecord>(store, PathName, RequestContainerName)
                .Where("TenantId", ask.TenantId).Where("ClaimRootId", ask.ClaimRootId).Where("ComponentName", ask.ComponentName).Where("Iteration", ask.Iteration).Build(),
            cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled)
            return read.PassUp<EtlPipelineAnswerRequestRecord>();

        if (!read.HasSucceeded(out var readValue) || readValue is null)
            return read.Caused(AnswerRequestLog<AnswerRequests>.NotKept(_logger, ask.ComponentName, read.CurrentMessage)).PassUp<EtlPipelineAnswerRequestRecord>();

        return readValue.FirstOrDefault() is { } found
            ? Result<EtlPipelineAnswerRequestRecord>.Succeeded(found)
            : insertRefusal.Caused(AnswerRequestLog<AnswerRequests>.NotKept(_logger, ask.ComponentName, insertRefusal.CurrentMessage)).PassUp<EtlPipelineAnswerRequestRecord>();
    }

    // The parts are written again from the ask each time a request is found still being kept, so a host that went down between the row and its parts leaves nothing half written that anyone could read or answer;
    // the request opens only when every part is there.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> KeepParts(string store, AnswerRequestAsk ask, EtlPipelineAnswerRequestRecord row, CancellationToken cancellationToken)
    {
        foreach (var container in new[] { ShownContainerName, ArgumentContainerName, RoleContainerName, ContentContainerName })
        {
            var deleted = await Gateway.Execute<int>(Delete.From(container).DataStore(store).Path(PathName).Where("RequestId", row.Id).Build(), cancellationToken).ConfigureAwait(false);
            if (deleted.IsCancelled)
                return deleted.WithoutValue();

            if (deleted.IsFailure)
                return deleted.Caused(AnswerRequestLog<AnswerRequests>.NotKept(_logger, ask.ComponentName, deleted.CurrentMessage)).PassUp();
        }

        var shown = await InsertAll(store, ShownContainerName, ask.ComponentName, ask.Shown.Select((item, ordinal) =>
            new EtlPipelineAnswerRequestShownRecord { RequestId = row.Id, Ordinal = ordinal, Name = item.Key, ValueText = item.Value }), cancellationToken).ConfigureAwait(false);
        var arguments = !shown.IsSuccess ? shown : await InsertAll(store, ArgumentContainerName, ask.ComponentName, ask.Arguments.Select(item =>
            new EtlPipelineAnswerRequestArgumentRecord { RequestId = row.Id, Name = item.Key, ValueText = item.Value }), cancellationToken).ConfigureAwait(false);
        var roles = !arguments.IsSuccess ? arguments : await InsertAll(store, RoleContainerName, ask.ComponentName, ask.RunRoles.Select(role =>
            new EtlPipelineAnswerRequestRoleRecord { RequestId = row.Id, RoleName = role }), cancellationToken).ConfigureAwait(false);
        var content = !roles.IsSuccess || ask.Content is not { } asked ? roles : await InsertAll(store, ContentContainerName, ask.ComponentName, asked.Select(entry =>
            new EtlPipelineAnswerRequestContentRecord { RequestId = row.Id, ContributorKind = entry.Kind, ContributorId = entry.Id, Fingerprint = entry.Fingerprint }),
            cancellationToken).ConfigureAwait(false);
        if (!content.IsSuccess)
            return content;

        var opened = await Gateway.Execute<int>(
            Update.In<EtlPipelineAnswerRequestStateChange>(RequestContainerName).DataStore(store).Path(PathName)
                .Where("Id", row.Id).Where("TenantId", row.TenantId).Where("StateName", Keeping)
                .Value(new EtlPipelineAnswerRequestStateChange { StateName = Open }),
            cancellationToken).ConfigureAwait(false);
        if (opened.IsCancelled)
            return opened.WithoutValue();

        if (!opened.HasSucceeded(out var openedValue))
            return opened.Caused(AnswerRequestLog<AnswerRequests>.NotKept(_logger, ask.ComponentName, opened.CurrentMessage)).PassUp();

        return openedValue > 0
            ? Result.Succeeded()
            : Failure.From(AnswerRequestLog<AnswerRequests>.NotKept(_logger, ask.ComponentName, "the request was no longer being kept"));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> InsertAll<T>(string store, string container, string component, IEnumerable<T> rows, CancellationToken cancellationToken)
        where T : class
    {
        foreach (var row in rows)
        {
            var inserted = await Gateway.Execute<int>(Insert.Into<T>(container).DataStore(store).Path(PathName).Value(row), cancellationToken).ConfigureAwait(false);
            if (inserted.IsCancelled)
                return inserted.WithoutValue();

            if (inserted.IsFailure)
                return inserted.Caused(AnswerRequestLog<AnswerRequests>.NotKept(_logger, component, inserted.CurrentMessage)).PassUp();
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(51410, 51411)]
    private Result<Caller> CallerOf(string operation)
    {
        if (RunPerson.Of(_authentication.Current) is not { } person)
            return Failure.From(AnswerRequestLog<AnswerRequests>.CallerIsNoPerson(_logger, operation));

        return RunTenant.Of(_authentication.Current) is { } tenant
            ? Result<Caller>.Succeeded(new Caller(person, tenant))
            : Failure.From(AnswerRequestLog<AnswerRequests>.CallerHasNoTenant(_logger, operation));
    }

    // The requests of the caller whose end has passed become Expired, so what is read is true. It is one update, judged by the end the policy gave each request when it was asked.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ExpireDue(string store, Caller caller, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var expired = await Gateway.Execute<int>(
            Update.In<EtlPipelineAnswerRequestStateChange>(RequestContainerName).DataStore(store).Path(PathName)
                .Where("TenantId", caller.Tenant).Where("PersonId", caller.Person).Where("StateName", Open).Where("ExpiresAt", FilterOperators.ByName("LessThanOrEqual"), now)
                .Value(new EtlPipelineAnswerRequestStateChange { StateName = Expired }),
            cancellationToken).ConfigureAwait(false);
        if (expired.IsCancelled)
            return expired.WithoutValue();

        if (!expired.HasSucceeded(out var expiredValue))
            return expired.Caused(AnswerRequestLog<AnswerRequests>.NotRead(_logger, "the requests that passed their end", expired.CurrentMessage)).PassUp();

        if (expiredValue > 0)
            _ = AnswerRequestLog<AnswerRequests>.ExpiredNow(_logger, expiredValue, caller.Person);

        return Result.Succeeded();
    }

    // One request of the caller. A request that is not in the caller's tenant, or is still being kept, is not found; one kept for another person is not theirs.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<EtlPipelineAnswerRequestRecord>> ReadOwn(string store, Caller caller, Guid requestId, CancellationToken cancellationToken)
    {
        var read = await Gateway.Execute<IEnumerable<EtlPipelineAnswerRequestRecord>>(
            Query.From<EtlPipelineAnswerRequestRecord>(store, PathName, RequestContainerName).Where("Id", requestId).Where("TenantId", caller.Tenant).Build(),
            cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled)
            return read.PassUp<EtlPipelineAnswerRequestRecord>();

        if (!read.HasSucceeded(out var readValue) || readValue is null)
            return read.Caused(AnswerRequestLog<AnswerRequests>.NotRead(_logger, "the request", read.CurrentMessage)).PassUp<EtlPipelineAnswerRequestRecord>();

        if (readValue.FirstOrDefault() is not { } row)
            return Failure.From(AnswerRequestLog<AnswerRequests>.NotFound(_logger, requestId));

        if (!AnswerRequestStates.ByName(row.StateName).IsReadable)
            return Failure.From(AnswerRequestLog<AnswerRequests>.NotFound(_logger, requestId));

        return row.PersonId == caller.Person
            ? Result<EtlPipelineAnswerRequestRecord>.Succeeded(row)
            : Failure.From(AnswerRequestLog<AnswerRequests>.NotYours(_logger, requestId));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<KeyValuePair<string, string>>>> ReadShown(string store, Guid requestId, CancellationToken cancellationToken)
    {
        var read = await Gateway.Execute<IEnumerable<EtlPipelineAnswerRequestShownRecord>>(
            Query.From<EtlPipelineAnswerRequestShownRecord>(store, PathName, ShownContainerName).Where("RequestId", requestId).Build(), cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled)
            return read.PassUp<IReadOnlyList<KeyValuePair<string, string>>>();

        return !read.HasSucceeded(out var readValue) || readValue is null
            ? read.Caused(AnswerRequestLog<AnswerRequests>.NotRead(_logger, "what the person is shown", read.CurrentMessage)).PassUp<IReadOnlyList<KeyValuePair<string, string>>>()
            : Result<IReadOnlyList<KeyValuePair<string, string>>>.Succeeded([.. readValue.OrderBy(row => row.Ordinal).Select(row => new KeyValuePair<string, string>(row.Name, row.ValueText))]);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<AnswerRequest>> Present(string store, EtlPipelineAnswerRequestRecord row, CancellationToken cancellationToken)
    {
        var shown = await ReadShown(store, row.Id, cancellationToken).ConfigureAwait(false);
        if (!shown.HasSucceeded(out var shownValue) || shownValue is not { } items)
            return shown.PassUp<AnswerRequest>();

        var kind = AnswerRequestKinds.ByName(row.KindName);
        var state = AnswerRequestStates.ByName(row.StateName);
        if (ReferenceEquals(kind, AnswerRequestKinds.NotFound) || ReferenceEquals(state, AnswerRequestStates.NotFound))
            return Failure.From(AnswerRequestLog<AnswerRequests>.NotRead(_logger, "the request", $"its kind '{row.KindName}' or state '{row.StateName}' is none of the options"));

        return Result<AnswerRequest>.Succeeded(new AnswerRequest
        {
            Id = row.Id,
            TenantId = row.TenantId,
            PersonId = row.PersonId,
            ExecutionId = row.ExecutionId,
            Kind = kind,
            PolicyName = row.PolicyName,
            CallName = row.CallName,
            State = state,
            AskedAt = row.AskedAt,
            ExpiresAt = row.ExpiresAt,
            AnnouncedAt = row.AnnouncedAt,
            AnsweredAt = row.AnsweredAt,
            ContinuationExecutionId = row.ContinuationExecutionId,
            Shown = items
        });
    }

    // The answer is taken once: an Open request that has not ended takes it by the one conditional update; a request that was answered and whose start is owed takes only the same answer again (so the start can be finished);
    // any other request takes none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<EtlPipelineAnswerRequestRecord>> TakeTheAnswer(
        string store, Caller caller, EtlPipelineAnswerRequestRecord row, string answer, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var state = AnswerRequestStates.ByName(row.StateName);
        if (state.OwesTheStart)
        {
            return string.Equals(answer, row.AnswerText, StringComparison.Ordinal)
                ? Result<EtlPipelineAnswerRequestRecord>.Succeeded(row)
                : Failure.From(AnswerRequestLog<AnswerRequests>.AnswerDiffers(_logger, row.Id));
        }

        if (!state.AcceptsAnAnswer)
        {
            return string.Equals(row.StateName, Expired, StringComparison.Ordinal)
                ? Failure.From(AnswerRequestLog<AnswerRequests>.Expired(_logger, row.Id, row.ExpiresAt))
                : Failure.From(AnswerRequestLog<AnswerRequests>.AlreadyAnswered(_logger, row.Id, row.StateName));
        }

        var option = await OptionJudgment(store, row, answer, cancellationToken).ConfigureAwait(false);
        if (!option.IsSuccess)
            return option.PassUp<EtlPipelineAnswerRequestRecord>();

        var changed = await Gateway.Execute<int>(
            Update.In<EtlPipelineAnswerRequestAnswer>(RequestContainerName).DataStore(store).Path(PathName)
                .Where("Id", row.Id).Where("TenantId", caller.Tenant).Where("PersonId", caller.Person).Where("StateName", Open).Where("ExpiresAt", FilterOperators.ByName("GreaterThan"), now)
                .Value(new EtlPipelineAnswerRequestAnswer { StateName = Answered, AnsweredAt = now, AnswerText = answer }),
            cancellationToken).ConfigureAwait(false);
        if (changed.IsCancelled)
            return changed.PassUp<EtlPipelineAnswerRequestRecord>();

        if (!changed.HasSucceeded(out var changedValue))
            return changed.Caused(AnswerRequestLog<AnswerRequests>.AnswerNotRecorded(_logger, row.Id, changed.CurrentMessage)).PassUp<EtlPipelineAnswerRequestRecord>();

        if (changedValue == 0)
            return await WhyNotTaken(store, caller, row.Id, cancellationToken).ConfigureAwait(false);

        _ = AnswerRequestLog<AnswerRequests>.Answered(_logger, row.Id, caller.Person);
        row.StateName = Answered;
        row.AnsweredAt = now;
        row.AnswerText = answer;
        return Result<EtlPipelineAnswerRequestRecord>.Succeeded(row);
    }

    // A choice takes one of its options and nothing else.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> OptionJudgment(string store, EtlPipelineAnswerRequestRecord row, string answer, CancellationToken cancellationToken)
    {
        if (!AnswerRequestKinds.ByName(row.KindName).AnswerMustBeAnOption)
            return Result.Succeeded();

        var shown = await ReadShown(store, row.Id, cancellationToken).ConfigureAwait(false);
        if (!shown.HasSucceeded(out var shownValue) || shownValue is not { } items)
            return shown.PassUp();

        return items.Any(item => string.Equals(item.Key, AnswerRequestShown.Option, StringComparison.Ordinal) && string.Equals(item.Value, answer, StringComparison.Ordinal))
            ? Result.Succeeded()
            : Failure.From(AnswerRequestLog<AnswerRequests>.AnswerNotAnOption(_logger, row.Id));
    }

    // Every pipeline and transformation the continuation holds now is one the question was asked with, unchanged.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ContinuationAsAsked(string store, EtlPipelineAnswerRequestRecord row, CancellationToken cancellationToken)
    {
        var content = await ReadContent(store, row.Id, cancellationToken).ConfigureAwait(false);
        if (!content.HasSucceeded(out var contentValue) || contentValue is not { } askedWith)
            return content.PassUp();

        if (askedWith.Count == 0)
            return Failure.From(PipelineContentLog<AnswerRequests>.RunContentNotRecorded(_logger, row.ComponentName));

        var closure = await _closures.Of(row.ContinuationPipelineId, cancellationToken).ConfigureAwait(false);
        if (!closure.HasSucceeded(out var closureValue) || closureValue is not { } now)
            return closure.PassUp();

        var asked = new RunContentList(askedWith);
        return now.Content.FirstOrDefault(entry => !asked.Holds(entry)) is { } changed
            ? Failure.From(PipelineContentLog<AnswerRequests>.AnswerContinuationChanged(_logger, row.Id, changed.Kind, changed.Name))
            : Result.Succeeded();
    }

    // The kept rows hold no name: a comparison reads kind, id and fingerprint alone.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<RunContentEntry>>> ReadContent(string store, Guid requestId, CancellationToken cancellationToken)
    {
        var read = await Gateway.Execute<IEnumerable<EtlPipelineAnswerRequestContentRecord>>(
            Query.From<EtlPipelineAnswerRequestContentRecord>(store, PathName, ContentContainerName).Where("RequestId", requestId).Build(), cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled)
            return read.PassUp<IReadOnlyList<RunContentEntry>>();

        return !read.HasSucceeded(out var rows) || rows is null
            ? read.Caused(AnswerRequestLog<AnswerRequests>.NotRead(_logger, "the content the question was asked with", read.CurrentMessage)).PassUp<IReadOnlyList<RunContentEntry>>()
            : Result<IReadOnlyList<RunContentEntry>>.Succeeded(
                [.. rows.Select(kept => new RunContentEntry(kept.ContributorKind, kept.ContributorId, string.Empty, kept.Fingerprint))]);
    }

    // The conditional update changed no row, so the request is read again to say why: another call answered first, its end passed, or nothing is known.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<EtlPipelineAnswerRequestRecord>> WhyNotTaken(string store, Caller caller, Guid requestId, CancellationToken cancellationToken)
    {
        var now = await ReadOwn(store, caller, requestId, cancellationToken).ConfigureAwait(false);
        if (!now.HasSucceeded(out var nowValue) || nowValue is not { } row)
            return now;

        if (string.Equals(row.StateName, Expired, StringComparison.Ordinal) || (AnswerRequestStates.ByName(row.StateName).AcceptsAnAnswer && row.ExpiresAt <= _time.GetUtcNow()))
            return Failure.From(AnswerRequestLog<AnswerRequests>.Expired(_logger, requestId, row.ExpiresAt));

        return AnswerRequestStates.ByName(row.StateName).AcceptsAnAnswer
            ? Failure.From(AnswerRequestLog<AnswerRequests>.AnswerNotRecorded(_logger, requestId, "no row changed although the request is open"))
            : Failure.From(AnswerRequestLog<AnswerRequests>.AlreadyAnswered(_logger, requestId, row.StateName));
    }

    /// <summary>Checks whether a run was started by an answer.</summary>
    /// <param name="run">The run.</param>
    /// <returns><see langword="true"/> when it was.</returns>
    internal static bool IsContinuation(IExecutionItem run) => run.TriggerSource is { } source && source.StartsWith(TriggerSourcePrefix, StringComparison.Ordinal);

    // The start: what the continuation is given is read from the request's rows, the start is claimed under the asking run's chain (only one call makes the claim), the continuation is started as the caller,
    // the request moves to Started and the claim records how it ended.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<AnswerRequestAnswered>> StartContinuation(string store, EtlPipelineAnswerRequestRecord row, CancellationToken cancellationToken)
    {
        if (row.AnswerText is not { } answerText)
            return Failure.From(AnswerRequestLog<AnswerRequests>.NotRead(_logger, "the answer", "the request is answered and holds no answer"));

        var arguments = await ReadArguments(store, row.Id, cancellationToken).ConfigureAwait(false);
        if (!arguments.HasSucceeded(out var argumentsValue) || argumentsValue is not { } given)
            return arguments.PassUp<AnswerRequestAnswered>();

        var roles = await ReadRoles(store, row.Id, cancellationToken).ConfigureAwait(false);
        if (!roles.HasSucceeded(out var rolesValue) || rolesValue is not { } actsWith)
            return roles.PassUp<AnswerRequestAnswered>();

        var content = await ReadContent(store, row.Id, cancellationToken).ConfigureAwait(false);
        if (!content.HasSucceeded(out var contentValue) || contentValue is not { } askedWith)
            return content.PassUp<AnswerRequestAnswered>();

        var claim = await _claims.Claim(row.TenantId, row.ClaimRootId, ClaimNamePrefix + row.Id.ToString("D"), 0, row.ExecutionId, cancellationToken).ConfigureAwait(false);
        if (claim.IsCancelled)
            return claim.PassUp<AnswerRequestAnswered>();

        if (!claim.HasSucceeded(out var claimValue) || claimValue is not { } made)
            return claim.Caused(AnswerRequestLog<AnswerRequests>.StartNotClaimed(_logger, row.Id, claim.CurrentMessage)).PassUp<AnswerRequestAnswered>();

        if (!made.IsNew)
        {
            return string.Equals(made.Outcome, StepClaimOutcomes.Failed, StringComparison.Ordinal)
                ? Failure.From(AnswerRequestLog<AnswerRequests>.StartFailedBefore(_logger, row.Id, made.ExecutionId))
                : Failure.From(AnswerRequestLog<AnswerRequests>.StartOutcomeUnknown(_logger, row.Id, made.ExecutionId));
        }

        var started = await _runs.Start(new PipelineStart
        {
            PipelineId = row.ContinuationPipelineId,
            TriggerSource = TriggerSourcePrefix + row.Id.ToString("D"),
            TenantId = row.TenantId,
            RunRoles = actsWith,
            Content = askedWith,
            Parameters = [.. given, new KeyValuePair<string, string>(row.AnswerParameterName, answerText)],
            ParentExecutionId = row.ExecutionId,
            AwaitCompletion = false
        }, cancellationToken).ConfigureAwait(false);
        if (!started.HasSucceeded(out var startedValue))
        {
            await RecordOutcome(row, made, StepClaimOutcomes.Failed, cancellationToken).ConfigureAwait(false);
            return started.PassUp<AnswerRequestAnswered>();
        }

        return await Finish(store, row, made, startedValue, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<AnswerRequestAnswered>> Finish(string store, EtlPipelineAnswerRequestRecord row, StepClaim claim, Guid continuationId, CancellationToken cancellationToken)
    {
        var moved = await Gateway.Execute<int>(
            Update.In<EtlPipelineAnswerRequestStart>(RequestContainerName).DataStore(store).Path(PathName).Where("Id", row.Id).Where("TenantId", row.TenantId).Where("StateName", Answered)
                .Value(new EtlPipelineAnswerRequestStart { StateName = Started, ContinuationExecutionId = continuationId }),
            cancellationToken).ConfigureAwait(false);
        await RecordOutcome(row, claim, StepClaimOutcomes.Succeeded, cancellationToken).ConfigureAwait(false);
        if (moved.IsCancelled)
            return moved.PassUp<AnswerRequestAnswered>();

        if (!moved.HasSucceeded(out var movedRows))
            return moved.Caused(AnswerRequestLog<AnswerRequests>.StartNotRecorded(_logger, row.Id, continuationId, moved.CurrentMessage)).PassUp<AnswerRequestAnswered>();

        if (movedRows == 0)
            return Failure.From(AnswerRequestLog<AnswerRequests>.StartNotRecorded(_logger, row.Id, continuationId, "the request was no longer Answered"));

        _ = AnswerRequestLog<AnswerRequests>.Started(_logger, row.Id, continuationId);
        row.StateName = Started;
        row.ContinuationExecutionId = continuationId;
        var request = await Present(store, row, cancellationToken).ConfigureAwait(false);
        return !request.HasSucceeded(out var requestValue) || requestValue is not { } read
            ? request.PassUp<AnswerRequestAnswered>()
            : Result<AnswerRequestAnswered>.Succeeded(new AnswerRequestAnswered(read, continuationId));
    }

    // How the start ended is written on the claim. A claim whose outcome cannot be written is logged, not returned: the continuation already began, and the request says so.
    private async Task RecordOutcome(EtlPipelineAnswerRequestRecord row, StepClaim claim, string outcome, CancellationToken cancellationToken)
    {
        var recorded = await _claims.Record(row.TenantId, claim.Id, outcome, cancellationToken).ConfigureAwait(false);
        if (recorded.IsFailure)
        {
            // The continuation has begun, and the request holds that.
            recorded.LogAndEnd(reason => AnswerRequestLog<AnswerRequests>.StartNotClaimed(_logger, row.Id, reason.Message));
        }
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<KeyValuePair<string, string>>>> ReadArguments(string store, Guid requestId, CancellationToken cancellationToken)
    {
        var read = await Gateway.Execute<IEnumerable<EtlPipelineAnswerRequestArgumentRecord>>(
            Query.From<EtlPipelineAnswerRequestArgumentRecord>(store, PathName, ArgumentContainerName).Where("RequestId", requestId).Build(), cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled)
            return read.PassUp<IReadOnlyList<KeyValuePair<string, string>>>();

        return !read.HasSucceeded(out var readValue) || readValue is null
            ? read.Caused(AnswerRequestLog<AnswerRequests>.NotRead(_logger, "the arguments of the continuation", read.CurrentMessage)).PassUp<IReadOnlyList<KeyValuePair<string, string>>>()
            : Result<IReadOnlyList<KeyValuePair<string, string>>>.Succeeded([.. readValue.Select(row => new KeyValuePair<string, string>(row.Name, row.ValueText))]);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<string>>> ReadRoles(string store, Guid requestId, CancellationToken cancellationToken)
    {
        var read = await Gateway.Execute<IEnumerable<EtlPipelineAnswerRequestRoleRecord>>(
            Query.From<EtlPipelineAnswerRequestRoleRecord>(store, PathName, RoleContainerName).Where("RequestId", requestId).Build(), cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled)
            return read.PassUp<IReadOnlyList<string>>();

        return !read.HasSucceeded(out var readValue) || readValue is null
            ? read.Caused(AnswerRequestLog<AnswerRequests>.NotRead(_logger, "the roles of the continuation", read.CurrentMessage)).PassUp<IReadOnlyList<string>>()
            : Result<IReadOnlyList<string>>.Succeeded([.. readValue.Select(row => row.RoleName)]);
    }
}
