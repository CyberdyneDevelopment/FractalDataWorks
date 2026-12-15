using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Microsoft.AspNetCore.Mvc;

namespace Fdw.Web.RestEndpoints.ErrorMapping;

/// <summary>
/// Maps IGenericResult failures to HTTP status codes and user-safe error responses.
/// Sensitive information (server addresses, SQL text, usernames) is never included in the response —
/// only a generic, category-derived message is returned.
/// </summary>
/// <remarks>
/// Why: HTTP handling is derived from the result code's CATEGORY, not per-code strings. Every
/// categorized ResultCode's number encodes its handling category (number / 10000), and each
/// <see cref="IResultCategory"/> carries the authoritative <see cref="IResultCategory.HttpStatus"/>
/// and <see cref="IResultCategory.IsRetryable"/>. Mapping off the category keeps this correct as
/// codes are added or renumbered — the previous per-code string table silently drifted out of sync
/// the moment a code's Code string changed (e.g. the catalog renumbering), mapping real failures to
/// a generic 500 instead of their intended status.
/// </remarks>
public static class ResultHttpStatusMapper
{
    /// <summary>Writes a failed result as the answer to a request: its status code and the structured error body.</summary>
    /// <param name="failure">The failed result.</param>
    /// <param name="httpContext">The HTTP context for correlation ID extraction.</param>
    /// <returns>The answer.</returns>
    public static IResult Answer(IGenericResult failure, HttpContext httpContext)
    {
        var (statusCode, errorResponse) = Map(failure, httpContext);
        return TypedResults.Json(errorResponse, statusCode: statusCode);
    }

    /// <summary>
    /// Maps an IGenericResult to an HTTP status code and structured ErrorResponse.
    /// </summary>
    /// <param name="result">The result containing failure information.</param>
    /// <param name="httpContext">The HTTP context for correlation ID extraction.</param>
    /// <returns>A tuple of HTTP status code and ErrorResponse.</returns>
    public static (int StatusCode, ProblemDetails Response) Map(IGenericResult result, HttpContext httpContext)
    {
        var referenceId = httpContext.TraceIdentifier;
        var code = ExtractResultCode(result);

        if (code is not null && code.Id >= 10000)
        {
            var category = ResultCategories.ById(code.Id / 10000);
            if (!ReferenceEquals(category, ResultCategories.NotFound) && category.IsFailure)
            {
                return (category.HttpStatus, Build(
                    category.HttpStatus,
                    category.ClientMessage,
                    code.Code,
                    referenceId,
                    category.IsRetryable,
                    category.ClientAction,
                    httpContext,
                    ClientReason(code, result),
                    RelayedDetails(result, code)));
            }
        }

        // Why the messages are read when the result carries no IResultCode: GenericResult.Failure(message)
        // never sets result.Code, so a failure built from a [MessageLogging] message reaches here with
        // only that message's Code ("PREFIX-31550"). Its number encodes the category exactly as a
        // ResultCode's does; ignoring it answered 500 for every such NotFound/validation failure.
        if (code is null && result.FirstFailureMessage() is { } messageCode)
        {
            var category = ResultCategories.ById(messageCode.Number / 10000);
            if (!ReferenceEquals(category, ResultCategories.NotFound) && category.IsFailure)
            {
                var problem = Build(
                    category.HttpStatus,
                    category.ClientMessage,
                    messageCode.Code,
                    referenceId,
                    category.IsRetryable,
                    category.ClientAction,
                    httpContext,
                    ClientReason(result, messageCode, category));
                AddRefusals(problem, result);
                return (category.HttpStatus, problem);
            }
        }

        // Default: 500 with a generic message (uncategorized/legacy code, or no code at all).
        return (500, Build(
            500,
            "An unexpected error occurred",
            code?.Code ?? EndpointPlaceholders.UnknownErrorCode,
            referenceId,
            false,
            "Contact your administrator",
            httpContext));
    }

    // Why a code that opted in, in any category: a refusal says why (Mike, 2026-10-16, FDW-1566), and a code that formats a
    // client message says its text was written for the caller. Every other failure answers with its category's generic
    // text, because its message was written for the log. The details are the result's own, so the code must be the
    // result's own code and not one found further down its chain. A code that wrote nothing leaves it to the latest message
    // that did.
    private static string? ClientReason(IResultCode code, IGenericResult result)
    {
        var own = ReferenceEquals(result.Code, code) ? code.FormatClientMessage(result.Details) : null;
        return string.IsNullOrWhiteSpace(own) ? LatestClientReason(result) : own;
    }

    // The text of the latest failure message written for the caller; null when none was. GenericResult.Caused keeps the cause first, so the
    // status and code stay its own, and appends the caller's message, which says what happened to the request (FDW-8504).
    private static string? LatestClientReason(IGenericResult result)
    {
        var failures = result.FailureMessages();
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
    // are the first message's; the reason names every Validation-category rule that failed, because the first one alone would hide the others
    // from a caller who must fix them all. A first message that is not a client message leaves the reason to the latest one that is; a first
    // message that is one, in another category, answers as one message does.
    private static string? ClientReason(IGenericResult result, FailureMessage first, IResultCategory category)
    {
        if (first.Message is not IClientMessage)
            return LatestClientReason(result);

        if (!ReferenceEquals(category, ResultCategories.ByName("Validation")))
            return ClientReason(first.Message);

        var reasons = new List<string>();
        foreach (var failure in result.FailureMessages())
        {
            if (failure.Message is IClientMessage { ClientText: { Length: > 0 } text }
                && ReferenceEquals(ResultCategories.ById(failure.Number / 10000), category))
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
    private static void AddRefusals(ProblemDetails problem, IGenericResult result)
    {
        List<IReadOnlyDictionary<string, string>> refusals = [];
        foreach (var failure in result.FailureMessages())
        {
            if (failure.Message is IClientMessage { ClientText: { Length: > 0 } text })
                refusals.Add(new Dictionary<string, string>(StringComparer.Ordinal) { ["code"] = failure.Code, ["message"] = text });
        }

        if (refusals.Count > 1) problem.Extensions["refusals"] = refusals;
    }

    // Why only the result's own code: the details hold what the client captured from the downstream host's answer for THAT
    // failure. A code found further down a chain belongs to a different failure, and its id would trace the wrong call.
    private static IResultDetails? RelayedDetails(IGenericResult result, IResultCode code)
        => ReferenceEquals(result.Code, code) ? result.Details : null;

    private static string? RelayedText(IResultDetails? details, string key)
        => details is not null && details.Data.TryGetValue(key, out var value) && value is string { Length: > 0 } text ? text : null;

    private static IResultCode? ExtractResultCode(IGenericResult result)
    {
        // Primary: the result's own code.
        if (result.Code is IResultCode resultCode && !string.IsNullOrEmpty(resultCode.Code))
        {
            return resultCode;
        }

        // Secondary: the first non-empty code in the chain.
        if (result.CodeChain is { Count: > 0 })
        {
            foreach (var chainCode in result.CodeChain)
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
