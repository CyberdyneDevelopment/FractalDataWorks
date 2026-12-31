using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Microsoft.AspNetCore.Mvc;

namespace Fdw.Web.RestEndpoints.ErrorMapping;

/// <summary>
/// Maps result failures to HTTP status codes and user-safe error responses.
/// Sensitive information (server addresses, SQL text, usernames) is never included in the response —
/// only a generic, category-derived message is returned.
/// </summary>
/// <remarks>
/// Why: HTTP handling is read from the <see cref="ResultTypes"/> option the result's code reaches, not from per-code strings and
/// never from a case per outcome. <see cref="ResultTypes.ByCode"/> gives the option for the code itself, else the option for its band;
/// a band option answers with its category's <see cref="IResultCategory.HttpStatus"/>, text and retry flag, and the cancelled option
/// (10010) answers 499 with the cancelled text, which band 1's category (Success, 200) could not carry (FDW-6063). A code no option
/// handles reaches <see cref="ResultTypes.NotFound"/>, whose answer is the 500 default. Mapping off the option keeps this correct as
/// codes are added or renumbered — the previous per-code string table silently drifted out of sync the moment a code's Code string
/// changed (e.g. the catalog renumbering), mapping real failures to a generic 500 instead of their intended status.
/// </remarks>
public static class ResultHttpStatusMapper
{
    /// <summary>Writes a failed result union as the answer to a request, as the 1.x mapper does (FDW-8212).</summary>
    /// <param name="failure">The failed result.</param>
    /// <param name="httpContext">The HTTP context for correlation ID extraction.</param>
    /// <returns>The answer.</returns>
    public static IResult Answer(Result failure, HttpContext httpContext) => Written(Map(failure, httpContext));

    /// <summary>Writes a failed result union as the answer to a request, as the 1.x mapper does (FDW-8212).</summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="failure">The failed result.</param>
    /// <param name="httpContext">The HTTP context for correlation ID extraction.</param>
    /// <returns>The answer.</returns>
    public static IResult Answer<T>(Result<T> failure, HttpContext httpContext) => Written(Map(failure, httpContext));

    /// <summary>Writes an unsuccessful result as the answer to a request, as the 1.x mapper does (FDW-8212).</summary>
    /// <param name="failure">The failure or the cancel.</param>
    /// <param name="httpContext">The HTTP context for correlation ID extraction.</param>
    /// <returns>The answer.</returns>
    public static IResult Answer(Unsuccessful failure, HttpContext httpContext) => Written(Map(failure, httpContext));

    /// <summary>Writes a failure as the answer to a request, as the 1.x mapper does (FDW-8212).</summary>
    /// <param name="failure">The failure.</param>
    /// <param name="httpContext">The HTTP context for correlation ID extraction.</param>
    /// <returns>The answer.</returns>
    /// <remarks>
    /// Why an overload for each unsuccessful case: a case converts to both <see cref="Result"/> and <see cref="Unsuccessful"/>, so without it
    /// <c>Answer(Failure.From(...), context)</c> would not choose one.
    /// </remarks>
    public static IResult Answer(Failure failure, HttpContext httpContext) => Answer((Unsuccessful)failure, httpContext);

    /// <summary>Writes a cancel as the answer to a request, as the 1.x mapper does (FDW-8212).</summary>
    /// <param name="failure">The cancel.</param>
    /// <param name="httpContext">The HTTP context for correlation ID extraction.</param>
    /// <returns>The answer.</returns>
    public static IResult Answer(Cancelled failure, HttpContext httpContext) => Answer((Unsuccessful)failure, httpContext);

    /// <summary>
    /// Maps a result union to an HTTP status code and structured error body from the same parts the 1.x mapper reads (FDW-8212): its own code,
    /// its code chain, its details and its failure messages. A success or a None answers as a 1.x success did.
    /// </summary>
    /// <param name="result">The result containing failure information.</param>
    /// <param name="httpContext">The HTTP context for correlation ID extraction.</param>
    /// <returns>A tuple of HTTP status code and error body.</returns>
    public static (int StatusCode, ProblemDetails Response) Map(Result result, HttpContext httpContext) =>
        Map(result.Code, result.CodeChain, result.Details, result.FailureMessages(), httpContext);

    /// <summary>
    /// Maps a result union to an HTTP status code and structured error body from the same parts the 1.x mapper reads (FDW-8212).
    /// </summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="result">The result containing failure information.</param>
    /// <param name="httpContext">The HTTP context for correlation ID extraction.</param>
    /// <returns>A tuple of HTTP status code and error body.</returns>
    public static (int StatusCode, ProblemDetails Response) Map<T>(Result<T> result, HttpContext httpContext) =>
        Map(result.Code, result.CodeChain, result.Details, result.FailureMessages(), httpContext);

    /// <summary>
    /// Maps an unsuccessful result to an HTTP status code and structured error body from the same parts the 1.x mapper reads (FDW-8212).
    /// </summary>
    /// <param name="result">The failure or the cancel.</param>
    /// <param name="httpContext">The HTTP context for correlation ID extraction.</param>
    /// <returns>A tuple of HTTP status code and error body.</returns>
    public static (int StatusCode, ProblemDetails Response) Map(Unsuccessful result, HttpContext httpContext) =>
        Map(result.Code, result.CodeChain, result.Details, result.FailureMessages(), httpContext);

    /// <summary>Maps a failure as <see cref="Map(Unsuccessful, HttpContext)"/> does (FDW-8212); see <see cref="Answer(Failure, HttpContext)"/> for why.</summary>
    /// <param name="result">The failure.</param>
    /// <param name="httpContext">The HTTP context for correlation ID extraction.</param>
    /// <returns>A tuple of HTTP status code and error body.</returns>
    public static (int StatusCode, ProblemDetails Response) Map(Failure result, HttpContext httpContext) => Map((Unsuccessful)result, httpContext);

    /// <summary>Maps a cancel as <see cref="Map(Unsuccessful, HttpContext)"/> does (FDW-8212); see <see cref="Answer(Failure, HttpContext)"/> for why.</summary>
    /// <param name="result">The cancel.</param>
    /// <param name="httpContext">The HTTP context for correlation ID extraction.</param>
    /// <returns>A tuple of HTTP status code and error body.</returns>
    public static (int StatusCode, ProblemDetails Response) Map(Cancelled result, HttpContext httpContext) => Map((Unsuccessful)result, httpContext);

    private static JsonHttpResult<ProblemDetails> Written((int StatusCode, ProblemDetails Response) mapped) =>
        TypedResults.Json(mapped.Response, statusCode: mapped.StatusCode);

    // Why the parts and not the result: a 1.x result and a union are mapped by one reading, so they cannot answer differently.
    private static (int StatusCode, ProblemDetails Response) Map(
        IResultCode? own,
        IReadOnlyList<IResultCode> chain,
        IResultDetails? details,
        IReadOnlyList<FailureMessage> failures,
        HttpContext httpContext)
    {
        var referenceId = httpContext.TraceIdentifier;
        var code = ExtractResultCode(own, chain);

        if (code is not null)
        {
            var option = ResultTypes.ByCode(code.Id);
            if (!ReferenceEquals(option, ResultTypes.NotFound))
            {
                return (option.HttpStatus, Build(
                    option.HttpStatus,
                    option.ClientMessage,
                    code.Code,
                    referenceId,
                    option.IsRetryable,
                    option.ClientAction,
                    httpContext,
                    ClientReason(code, own, details, failures),
                    RelayedDetails(own, details, code)));
            }
        }

        // Why the messages are read when the result carries no IResultCode: Failure.From(message)
        // never sets result.Code, so a failure built from a [MessageLogging] message reaches here with
        // only that message's Code ("PREFIX-31550"). Its number encodes the category exactly as a
        // ResultCode's does; ignoring it answered 500 for every such NotFound/validation failure.
        if (code is null && failures is [{ } messageCode, ..])
        {
            var option = ResultTypes.ByCode(messageCode.Number);
            if (!ReferenceEquals(option, ResultTypes.NotFound))
            {
                var problem = Build(
                    option.HttpStatus,
                    option.ClientMessage,
                    messageCode.Code,
                    referenceId,
                    option.IsRetryable,
                    option.ClientAction,
                    httpContext,
                    ClientReason(failures, messageCode, option));
                AddRefusals(problem, failures);
                return (option.HttpStatus, problem);
            }
        }

        // A code no option handles (uncategorized/legacy code), or no code at all: NotFound's answer, the 500 default.
        return (ResultTypes.NotFound.HttpStatus, Build(
            ResultTypes.NotFound.HttpStatus,
            ResultTypes.NotFound.ClientMessage,
            code?.Code ?? EndpointPlaceholders.UnknownErrorCode,
            referenceId,
            ResultTypes.NotFound.IsRetryable,
            ResultTypes.NotFound.ClientAction,
            httpContext));
    }

    // Why a code that opted in, in any category: a refusal says why (FDW-1566), and a code that formats a
    // client message says its text was written for the caller. Every other failure answers with its category's generic
    // text, because its message was written for the log. The details are the result's own, so the code must be the
    // result's own code and not one found further down its chain. A code that wrote nothing leaves it to the latest message
    // that did.
    private static string? ClientReason(IResultCode code, IResultCode? own, IResultDetails? details, IReadOnlyList<FailureMessage> failures)
    {
        var text = ReferenceEquals(own, code) ? code.FormatClientMessage(details) : null;
        return string.IsNullOrWhiteSpace(text) ? LatestClientReason(failures) : text;
    }

    // The text of the latest failure message written for the caller; null when none was. Caused keeps the cause first, so the
    // status and code stay its own, and appends the caller's message, which says what happened to the request (FDW-8504).
    private static string? LatestClientReason(IReadOnlyList<FailureMessage> failures)
    {
        for (var i = failures.Count - 1; i >= 0; i--)
        {
            if (ClientReason(failures[i].Message) is { Length: > 0 } text)
                return text;
        }

        return null;
    }

    // The same for a failure built from a [MessageLogging] message: the reason is the text the method wrote for the caller
    // (a ClientMessage template, so the message is an IClientMessage), never the log's own line. Any other message was
    // written only for the log, and shows nothing, whatever its category.
    private static string? ClientReason(IGenericMessage message)
        => message is IClientMessage { ClientText: { } text } ? text : null;

    // The same for a failure built from [MessageLogging] messages, one for each rule a validator refused (FDW-4738). The code and the status
    // are the first message's; the reason names every Validation-band rule that failed, because the first one alone would hide the others
    // from a caller who must fix them all. A first message that is not a client message leaves the reason to the latest one that is; a first
    // message that is one, in another band, answers as one message does.
    private static string? ClientReason(IReadOnlyList<FailureMessage> failures, FailureMessage first, IResultType option)
    {
        if (first.Message is not IClientMessage)
            return LatestClientReason(failures);

        if (!ReferenceEquals(option, ResultTypes.ByName("Validation")))
            return ClientReason(first.Message);

        var reasons = new List<string>();
        foreach (var failure in failures)
        {
            if (failure.Message is IClientMessage { ClientText: { Length: > 0 } text }
                && ReferenceEquals(ResultTypes.ByCode(failure.Number), option))
            {
                reasons.Add(text);
            }
        }

        return string.Join("; ", reasons);
    }

    // Why a list beside the joined reason (FDW-9069): the status and the code are the first refusal's, so a caller who must fix every refusal, a promotion
    // refused for two reasons for one, could not tell which code said which text. Each failure written for the caller is listed with its own code and its
    // own text, in the order they were found. One refusal is the answer's own code and reason, so it lists nothing. Every failure category lists them, not only
    // Validation: an add refused because its row names an option type that is not there (404) also says which row it is (DATA-21676, FDW-9464).
    private static void AddRefusals(ProblemDetails problem, IReadOnlyList<FailureMessage> failures)
    {
        List<IReadOnlyDictionary<string, string>> refusals = [];
        foreach (var failure in failures)
        {
            if (failure.Message is IClientMessage { ClientText: { Length: > 0 } text })
                refusals.Add(new Dictionary<string, string>(StringComparer.Ordinal) { ["code"] = failure.Code, ["message"] = text });
        }

        if (refusals.Count > 1) problem.Extensions["refusals"] = refusals;
    }

    // Why only the result's own code: the details hold what the client captured from the downstream host's answer for THAT
    // failure. A code found further down a chain belongs to a different failure, and its id would trace the wrong call.
    private static IResultDetails? RelayedDetails(IResultCode? own, IResultDetails? details, IResultCode code)
        => ReferenceEquals(own, code) ? details : null;

    private static string? RelayedText(IResultDetails? details, string key)
        => details is not null && details.Data.TryGetValue(key, out var value) && value is string { Length: > 0 } text ? text : null;

    private static IResultCode? ExtractResultCode(IResultCode? own, IReadOnlyList<IResultCode> chain)
    {
        // Primary: the result's own code.
        if (own is IResultCode resultCode && !string.IsNullOrEmpty(resultCode.Code))
        {
            return resultCode;
        }

        // Secondary: the first non-empty code in the chain.
        if (chain is { Count: > 0 })
        {
            foreach (var chainCode in chain)
            {
                if (chainCode is not null && !string.IsNullOrEmpty(chainCode.Code))
                {
                    return chainCode;
                }
            }
        }

        return null;
    }

    /// <summary>Builds the RFC 7807 body, carrying FDW's own fields as extensions.</summary>
    /// <remarks>
    /// Why ProblemDetails and not a bespoke model: every HTTP client, OpenAPI generator and agent
    /// framework already understands status/title/detail. The FDW-specific parts a caller may still
    /// want - the result code, the trace id, whether retrying could help, and what to do about it -
    /// travel as extensions, so nothing is lost and nothing has to be taught.
    /// </remarks>
    private static ProblemDetails Build(
        int status,
        string? message,
        string code,
        string referenceId,
        bool isRetryable,
        string? action,
        HttpContext httpContext,
        string? reason = null,
        IResultDetails? relayed = null)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = message,
            Detail = string.IsNullOrWhiteSpace(reason) ? message : reason,
            Instance = httpContext.Request.Path.HasValue ? httpContext.Request.Path.Value : null,
        };

        problem.Extensions["code"] = code;
        AddReferences(problem, referenceId, relayed);
        problem.Extensions["isRetryable"] = isRetryable;
        problem.Extensions["action"] = action;
        return problem;
    }

    // Why the downstream's id leads: a browser sees one failure, so one id must name it. When a downstream host answered with
    // its own referenceId that id is reported as the referenceId, and this host's trace id travels beside it as
    // proxyReferenceId so either log can be found. With nothing relayed, this host's trace id is the only id there is.
    private static void AddReferences(ProblemDetails problem, string referenceId, IResultDetails? relayed)
    {
        if (RelayedText(relayed, ResultDetailKeys.UpstreamReferenceId) is { } upstreamReferenceId)
        {
            problem.Extensions["referenceId"] = upstreamReferenceId;
            problem.Extensions["proxyReferenceId"] = referenceId;
        }
        else
        {
            problem.Extensions["referenceId"] = referenceId;
        }

        if (RelayedText(relayed, ResultDetailKeys.UpstreamCode) is { } upstreamCode)
        {
            problem.Extensions["upstreamCode"] = upstreamCode;
        }

        if (RelayedText(relayed, ResultDetailKeys.ExecutionId) is { } executionId)
        {
            problem.Extensions["executionId"] = executionId;
        }
    }
}
