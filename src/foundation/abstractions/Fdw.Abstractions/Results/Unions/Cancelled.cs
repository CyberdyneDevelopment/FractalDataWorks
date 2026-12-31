using System.Collections.Generic;
using Fdw.Messages;
using Fdw.Results.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Results;

/// <summary>
/// The case of a result whose operation did not complete and did not fail (FDW-8210; FDW-6051: "Not a failure"). It has no value.
/// </summary>
/// <remarks>
/// Its code is always 10010, <see cref="CancelledResult"/>, so a wrong one cannot be stated. A domain's own cancel is a message on it. It is not
/// generic, so a caller returns it as it is from a method whose result carries another type.
/// </remarks>
public sealed class Cancelled : IUnsuccessfulCase
{
    internal Cancelled(IReadOnlyList<IGenericMessage> messages, IResultDetails? details, Unsuccessful? cause)
    {
        Code = ResultMessages.CancelledCode();
        Messages = messages;
        Details = details;
        Cause = cause;
    }

    /// <summary>Gets the cancelled code, 10010.</summary>
    public IResultCode Code { get; }

    /// <summary>Gets the messages, in the order they were added. A cancel needs none, so this can be empty.</summary>
    public IReadOnlyList<IGenericMessage> Messages { get; }

    /// <summary>Gets the details, or <see langword="null"/> when the cancel has none.</summary>
    public IResultDetails? Details { get; }

    /// <summary>Gets the failure or cancel below this one, or <see langword="null"/> when there is none.</summary>
    public Unsuccessful? Cause { get; }

    /// <summary>Gets the codes of the cancel and its causes, outermost first.</summary>
    public IReadOnlyList<IResultCode> CodeChain => UnsuccessfulChain.Codes(this);

    /// <summary>Gets the innermost cause, or this cancel when it has none.</summary>
    public Unsuccessful RootCause => UnsuccessfulChain.Root(this);

    /// <inheritdoc/>
    Unsuccessful? IResultCase.RootCause => RootCause;

    /// <summary>Gets the details of the cancel and of its causes, outermost first (FDW-8212).</summary>
    public IReadOnlyList<IResultDetails> DetailsChain => UnsuccessfulChain.Details(this);

    /// <summary>Gets the text of the last message added, or <see langword="null"/> when the cancel has no message.</summary>
    public string? CurrentMessage => Messages.Count > 0 ? Messages[Messages.Count - 1].Message : null;

    /// <summary>Creates a cancel that states the cancelled code's own message.</summary>
    /// <param name="details">Optional details.</param>
    /// <returns>The cancel.</returns>
    public static Cancelled From(IResultDetails? details = null) =>
        new([ResultMessages.CodeMessage(ResultMessages.CancelledCode(), MessageSeverity.Warning, details)], details, null);

    /// <summary>Creates a cancel from a message the caller already has, such as its domain's own cancel message.</summary>
    /// <param name="message">The message that says what was cancelled. One with no text is left out, and nothing stands in for it.</param>
    /// <returns>The cancel.</returns>
    public static Cancelled From(IGenericMessage message) => new(string.IsNullOrEmpty(message.Message) ? [] : [message], null, null);

    /// <summary>
    /// Creates a cancel stated by a domain's own cancelled code, such as a code numbered 10010 of the domain's collection (FDW-8212). The cancel's
    /// <see cref="Code"/> stays the cancelled code; the domain's code gives its message, so its text is the reason the cancel gives.
    /// </summary>
    /// <remarks>A code with another number is refused.</remarks>
    /// <param name="code">The domain's cancelled code, numbered 10010.</param>
    /// <param name="details">Optional details to format into its message.</param>
    /// <returns>
    /// The cancel; the failure <see cref="CancelledWithWrongCode"/> when the code is not numbered 10010, since a failure is built with
    /// <see cref="Failure.From(IResultCode, IResultDetails)"/> and never by way of a cancel.
    /// </returns>
    public static Unsuccessful From(IResultCode code, IResultDetails? details = null) =>
        code.Id == CancelledResult.ResultCode
            ? new Cancelled([ResultMessages.CodeMessage(code, MessageSeverity.Warning, details)], details, null)
            : Failure.From(CancelledWithWrongCode.Message(code.Id));

    /// <summary>
    /// Says where the cancel surfaced with a code's text. The cancel stays a cancel: the text is added after its messages, without the code's
    /// number, and the details are added to its own.
    /// </summary>
    /// <param name="code">The outer code, numbered 20000 or more.</param>
    /// <param name="details">Optional details to add.</param>
    /// <returns>The cancel; the failure <see cref="FailureGivenNonFailureNumber"/> when the code's number is below 20000.</returns>
    public Unsuccessful Chain(IResultCode code, IResultDetails? details = null)
    {
        if (code.Id < FailureNumbers.First)
            return Failure.RefusedNumber(code.Id);

        return new Cancelled(
            [.. Messages, ResultMessages.OuterMessage(code, details)],
            details is null ? Details : ResultMessages.MergeDetails(Details, details),
            Cause);
    }

    /// <summary>The same as the other <c>Chain</c>, and logs the code.</summary>
    /// <param name="code">The outer code, numbered 20000 or more.</param>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="details">Optional details.</param>
    /// <returns>What the other <c>Chain</c> returns. Nothing is logged when the code's number is below 20000.</returns>
    public Unsuccessful Chain(IResultCode code, ILogger logger, IResultDetails? details = null)
    {
        if (code.Id >= FailureNumbers.First)
            code.Log(logger, details);

        return Chain(code, details);
    }

    /// <summary>Keeps this cancel whole and adds the caller's message after its own, which says where it surfaced.</summary>
    /// <param name="context">The caller's message.</param>
    /// <returns>This cancel with the message last.</returns>
    public Cancelled Caused(IGenericMessage context) => new([.. Messages, context], Details, Cause);

    /// <summary>Keeps this cancel whole and adds details; a key it already holds takes the new value.</summary>
    /// <param name="details">The details to add.</param>
    /// <returns>This cancel with the details added.</returns>
    public Cancelled WithDetails(IResultDetails details) => new(Messages, ResultMessages.MergeDetails(Details, details), Cause);

    /// <inheritdoc/>
    IResultCode? IResultCase.Code => Code;

    /// <inheritdoc/>
    int? IUnsuccessfulCase.Number => CancelledResult.ResultCode;

    /// <inheritdoc/>
    Unsuccessful IUnsuccessfulCase.Caused(IGenericMessage context) => Caused(context);

    /// <inheritdoc/>
    Unsuccessful IUnsuccessfulCase.WithDetails(IResultDetails details) => WithDetails(details);

    /// <inheritdoc/>
    Result IUnsuccessfulCase.ToResult() => this;

    /// <inheritdoc/>
    Result<TOther> IValueResultCase.As<TOther>() => this;

    /// <inheritdoc/>
    Result<TOther> IResultCase.PassUp<TOther>() => this;

    /// <inheritdoc/>
    /// <remarks>A cancel built from an empty message holds none; it then gives its own cancel message, so a cancel's reason is never read as
    /// a failure's (<see cref="UnstatedFailure"/>).</remarks>
    IGenericMessage IResultCase.Reason(string valueType) =>
        Messages.Count > 0 ? Messages[Messages.Count - 1] : ResultMessages.CodeMessage(Code, MessageSeverity.Warning, Details);

    /// <inheritdoc/>
    /// <remarks>A cancel is not a failure (FDW-6060), so a failure reader reads none of its messages, as on 1.x.</remarks>
    IReadOnlyList<IGenericMessage> IResultCase.FailureMessages => [];

    /// <inheritdoc/>
    int? IResultCase.FailureResultCode => null;

    /// <inheritdoc/>
    int? IResultCase.CancelledResultCode => Code.Id;

    /// <inheritdoc/>
    int? IResultCase.ResultCode => Code.Id;

    /// <inheritdoc/>
    string IResultCase.StatusName => ResultStatuses.ByName("Cancelled").Name;

    /// <inheritdoc/>
    Unsuccessful IResultCase.CausedFor(IGenericMessage context, string valueType) => Caused(context);

    /// <inheritdoc/>
    Unsuccessful IResultCase.ChainedFor(IResultCode code, IResultDetails? details, string valueType) => Chain(code, details);

    /// <inheritdoc/>
    Result IResultCase.WithDetailsResult(IResultDetails details) => WithDetails(details);

    /// <inheritdoc/>
    IValueResultCase IValueResultCase.WithDetailsValue(IResultDetails details) => WithDetails(details);

    /// <inheritdoc/>
    bool IValueResultCase.HasSucceeded<TValue>(out TValue? value) where TValue : default
    {
        value = default;
        return false;
    }

    /// <inheritdoc/>
    Result IValueResultCase.WithoutValue() => this;

    /// <inheritdoc/>
    Result IValueResultCase.PassUp(string valueType) => this;

    /// <inheritdoc/>
    Unsuccessful IUnsuccessfulCase.Chain(IResultCode code, IResultDetails? details) => Chain(code, details);
}
