using System;
using System.Collections.Generic;

namespace Fdw.Results;

/// <summary>
/// Reads which message of a failed result says why it failed (FDW-3302).
/// </summary>
/// <remarks>
/// Why one reader: a failure can carry several messages (progress logged on the way, the coded failure, the exception chain behind
/// it). <see cref="Result.CurrentMessage"/> is the last of them; the HTTP answer is the first failure-category one. Two readers
/// that pick different messages tell the API caller and the pipeline run different things about the same failure, so both read it here.
/// <para>
/// Why a cancel answers none (FDW-6060): a caller may add its own coded message to a cancel it passes up, and that message keeps its number;
/// reading it as the cancel's failure would answer a failure the operation did not have.
/// </para>
/// <para>
/// Why all of a failure's messages can be read: a refusal by a validator carries one message for each rule that failed, and the answer to the
/// caller gives every one of them while taking its code and status from the first (FDW-4738).
/// </para>
/// </remarks>
public static class FailureMessageExtensions
{
    // Why 20000: a code's number divided by 10000 is its category, and 10000 to 19999 are success and progress.
    private const int FirstFailureNumber = 20000;

    /// <summary>
    /// Reads <paramref name="message"/> as a failure message: its code in the generator's "PREFIX-NNNNN" form with a number of 20000 or more.
    /// </summary>
    /// <param name="message">The message to read.</param>
    /// <returns>The failure message, or <see langword="null"/> when the message has no code, a code of another form, or a success or progress number.</returns>
    public static FailureMessage? AsFailureMessage(this Fdw.Messages.IGenericMessage message)
    {
        return message.Code is { } text && FailureNumbers.Of(message) is { } number && number >= FirstFailureNumber
            ? new FailureMessage(text, number, message)
            : null;
    }

    /// <summary>
    /// Gets the code that says why a result did not succeed: the downstream's own code when the failure relays one
    /// (<see cref="ResultDetailKeys.UpstreamCode"/> in its details), otherwise the code of its <see cref="ResultReasons.FailureReason{T}(Result{T})"/>.
    /// </summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="result">A result that did not succeed: a None, a failure or a cancel.</param>
    /// <returns>The code, or none when the failure states none.</returns>
    /// <exception cref="InvalidOperationException">The result succeeded.</exception>
    /// <remarks>
    /// Why the relayed code leads (FDW-9505): a client that relays a downstream's refusal answers its own code for how the call ended
    /// (an <c>UpstreamResourceNotFound</c> for every 404) and keeps the downstream's code in its details. The downstream's code is the one
    /// that says why, so a record of the failure (a schedule fire's execution item) keeps it, as the HTTP answer relays it beside its own.
    /// </remarks>
    public static string? ReasonCode<T>(this Result<T> result)
    {
        if (result.IsSuccess)
        {
            throw new InvalidOperationException("A successful result has no failure reason.");
        }

        return result.Details is { } details && details.Data.TryGetValue(ResultDetailKeys.UpstreamCode, out var relayed) && relayed is string { Length: > 0 } upstream
            ? upstream
            : result.FailureReason().Code;
    }

    /// <summary>
    /// Gets the code that says why a result with no value did not succeed, read as <see cref="ReasonCode{T}(Result{T})"/> reads one.
    /// </summary>
    /// <param name="result">A failure or a cancel.</param>
    /// <returns>The code, or none when the failure states none.</returns>
    /// <exception cref="InvalidOperationException">The result succeeded.</exception>
    public static string? ReasonCode(this Result result)
    {
        if (result.IsSuccess)
        {
            throw new InvalidOperationException("A successful result has no failure reason.");
        }

        return result.Details is { } details && details.Data.TryGetValue(ResultDetailKeys.UpstreamCode, out var relayed) && relayed is string { Length: > 0 } upstream
            ? upstream
            : result.FailureReason().Code;
    }

    /// <summary>
    /// Gets the messages of a failure whose code number is in a failure category (20000 and up), parsed from the generator's "PREFIX-NNNNN"
    /// form. Success and progress codes are skipped. A cancel, a success and a None hold none.
    /// </summary>
    /// <param name="result">The result to read.</param>
    /// <returns>The messages, in order; empty when the result is no failure or carries none.</returns>
    public static IReadOnlyList<FailureMessage> FailureMessages(this Result result) => Numbered(result.Case.FailureMessages);

    /// <summary>
    /// Gets the messages of a failure whose code number is in a failure category (20000 and up), parsed from the generator's "PREFIX-NNNNN"
    /// form. Success and progress codes are skipped. A cancel, a success and a None hold none.
    /// </summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="result">The result to read.</param>
    /// <returns>The messages, in order; empty when the result is no failure or carries none.</returns>
    public static IReadOnlyList<FailureMessage> FailureMessages<T>(this Result<T> result) => Numbered(result.Case.FailureMessages);

    /// <summary>
    /// Gets the messages of a failure held by an unsuccessful result whose code number is in a failure category (20000 and up). A cancel holds
    /// none.
    /// </summary>
    /// <param name="result">The result to read.</param>
    /// <returns>The messages, in order; empty for a cancel or a failure that carries none.</returns>
    public static IReadOnlyList<FailureMessage> FailureMessages(this Unsuccessful result) => Numbered(result.Case.FailureMessages);

    /// <summary>Gets the first of <see cref="FailureMessages(Result)"/>.</summary>
    /// <param name="result">The result to read.</param>
    /// <returns>The message, or <see langword="null"/> when there is none.</returns>
    public static FailureMessage? FirstFailureMessage(this Result result) => First(result.FailureMessages());

    /// <summary>Gets the first of <see cref="FailureMessages{T}(Result{T})"/>.</summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="result">The result to read.</param>
    /// <returns>The message, or <see langword="null"/> when there is none.</returns>
    public static FailureMessage? FirstFailureMessage<T>(this Result<T> result) => First(result.FailureMessages());

    /// <summary>Gets the first of <see cref="FailureMessages(Unsuccessful)"/>.</summary>
    /// <param name="result">The result to read.</param>
    /// <returns>The message, or <see langword="null"/> when there is none.</returns>
    public static FailureMessage? FirstFailureMessage(this Unsuccessful result) => First(result.FailureMessages());

    private static List<FailureMessage> Numbered(IReadOnlyList<Fdw.Messages.IGenericMessage> messages)
    {
        var failures = new List<FailureMessage>();
        foreach (var message in messages)
        {
            if (message?.AsFailureMessage() is { } failure)
                failures.Add(failure);
        }

        return failures;
    }

    private static FailureMessage? First(IReadOnlyList<FailureMessage> failures) => failures.Count > 0 ? failures[0] : null;
}
