using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Messages;
using Fdw.Results.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Results;

/// <summary>
/// The case of a result that failed (FDW-8210). It has no value, so none can be read from it by mistake.
/// </summary>
/// <remarks>
/// It is built with <c>From</c> and never with a constructor. Each factory refuses a number below the failure numbers, and the refusal
/// is itself a failure, so none of them throws (ee99604a). It is not generic, so a caller returns it as it is from a method whose result
/// carries another type.
/// </remarks>
public sealed class Failure : IUnsuccessfulCase
{
    internal Failure(IResultCode? code, IReadOnlyList<IGenericMessage> messages, IResultDetails? details, Unsuccessful? cause)
    {
        Code = code;
        Messages = messages.Count > 0 ? messages : [UnstatedFailure.Message()];
        Details = details;
        Cause = cause;
    }

    /// <summary>
    /// Gets the code the failure was built from; <see langword="null"/> for one built from a message, whose number is on the message
    /// (see <see cref="Number"/>). It is the caller's own object and is never looked up from a number: numbers repeat across collections.
    /// </summary>
    public IResultCode? Code { get; }

    /// <summary>Gets the messages, in the order they were added. A failure always has one.</summary>
    public IReadOnlyList<IGenericMessage> Messages { get; }

    /// <summary>Gets the details, or <see langword="null"/> when the failure has none.</summary>
    public IResultDetails? Details { get; }

    /// <summary>Gets the failure or cancel this failure was chained over, or <see langword="null"/> when there is none.</summary>
    public Unsuccessful? Cause { get; }

    /// <summary>
    /// Gets the number <c>ResultTypes.ByCode</c> takes: the first number of 20000 or more that a message carries, then one of its cause's, as
    /// <c>FailureResultCode()</c> reads it. <see langword="null"/> when none carries one; no number is made up for it.
    /// </summary>
    public int? Number => UnsuccessfulChain.FailureNumber(this);

    /// <summary>Gets the codes of the failure and its causes, outermost first. One built from a message adds none.</summary>
    public IReadOnlyList<IResultCode> CodeChain => UnsuccessfulChain.Codes(this);

    /// <summary>Gets the innermost cause, or this failure when it has none.</summary>
    public Unsuccessful RootCause => UnsuccessfulChain.Root(this);

    /// <inheritdoc/>
    Unsuccessful? IResultCase.RootCause => RootCause;

    /// <summary>Gets the details of the failure and of its causes, outermost first (FDW-8212).</summary>
    public IReadOnlyList<IResultDetails> DetailsChain => UnsuccessfulChain.Details(this);

    /// <summary>Gets the text of the last message added.</summary>
    public string CurrentMessage => Messages[Messages.Count - 1].Message;

    /// <summary>Creates a failure from a message.</summary>
    /// <param name="message">The message that says why it failed.</param>
    /// <returns>
    /// The failure. It is <see cref="FailureGivenNonFailureNumber"/> when the message's number is below 20000, and
    /// <see cref="UnstatedFailure"/> when the message has no text.
    /// </returns>
    public static Failure From(IGenericMessage message)
    {
        if (FailureNumbers.Refused(message) is { } number)
            return RefusedNumber(number);

        return new Failure(null, message is { Message.Length: > 0 } ? [message] : [], null, null);
    }

    /// <summary>Creates a failure from several messages, such as one for each rule a validator refused.</summary>
    /// <param name="messages">The messages that say why it failed.</param>
    /// <returns>
    /// The failure. It is <see cref="FailureGivenNonFailureNumber"/> when messages carry numbers and none is 20000 or more, and
    /// <see cref="UnstatedFailure"/> when there are no messages.
    /// </returns>
    public static Failure From(IEnumerable<IGenericMessage> messages)
    {
        // Why held: the messages are read twice, once for the refusal and once into the failure.
        List<IGenericMessage> held = messages is null ? [] : [.. messages];
        return FailureNumbers.Refused(held) is { } number ? RefusedNumber(number) : new Failure(null, held.AsReadOnly(), null, null);
    }

    /// <summary>
    /// Combines several refusals into one failure (FDW-8934): each refusal's own
    /// message is given as the client text its code formats from its details, so the caller is told every refusal in its own words.
    /// </summary>
    /// <param name="refusals">The refusals, each one a failure.</param>
    /// <returns>The failure that holds every refusal's messages, built as <see cref="From(IEnumerable{IGenericMessage})"/> builds one.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Failure Combine(IEnumerable<Result> refusals) =>
        From(refusals.SelectMany(refusal => MessagesForTheCaller(refusal.Code, refusal.Details, refusal.Messages)));

    // A refusal's own message (the one carrying its code) is given as the client text its code formats, when the code has one.
    private static IReadOnlyList<IGenericMessage> MessagesForTheCaller(IResultCode? code, IResultDetails? details, IReadOnlyList<IGenericMessage> messages)
    {
        if (code is null || code.FormatClientMessage(details) is not { Length: > 0 } text)
            return messages;

        var own = messages.FirstOrDefault(message => message is not IClientMessage && string.Equals(message.Code, code.Code, StringComparison.Ordinal));
        return [.. messages.Select(message => ReferenceEquals(message, own) ? new ClientMessage(MessageSeverity.Error, message.Message, message.Code, message.Source, text) : message)];
    }

    /// <summary>Creates a failure from a result code.</summary>
    /// <param name="code">The code, numbered 20000 or more.</param>
    /// <param name="details">Optional details, formatted into the code's message.</param>
    /// <returns>The failure; <see cref="FailureGivenNonFailureNumber"/> when the code's number is below 20000.</returns>
    public static Failure From(IResultCode code, IResultDetails? details = null) =>
        code.Id < FailureNumbers.First ? RefusedNumber(code.Id) : Stated(code, details);

    /// <summary>Creates a failure from a result code and logs the code.</summary>
    /// <param name="code">The code, numbered 20000 or more.</param>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="details">Optional details, formatted into the code's message.</param>
    /// <returns>The failure; <see cref="FailureGivenNonFailureNumber"/>, with nothing logged, when the code's number is below 20000.</returns>
    public static Failure From(IResultCode code, ILogger logger, IResultDetails? details = null)
    {
        if (code.Id < FailureNumbers.First)
            return RefusedNumber(code.Id);

        code.Log(logger, details);
        return Stated(code, details);
    }

    /// <summary>
    /// Puts a code in front of this failure. The new failure's messages are the code's and then this failure's, and this failure is its cause.
    /// </summary>
    /// <param name="code">The outer code, numbered 20000 or more.</param>
    /// <param name="details">Optional details of the outer failure. This failure's own details stay on the cause.</param>
    /// <returns>The outer failure; <see cref="FailureGivenNonFailureNumber"/> when the code's number is below 20000.</returns>
    public Failure Chain(IResultCode code, IResultDetails? details = null) => Chained(code, details);

    /// <summary>The same as the other <c>Chain</c>, and logs the code.</summary>
    /// <param name="code">The outer code, numbered 20000 or more.</param>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="details">Optional details.</param>
    /// <returns>What the other <c>Chain</c> returns. Nothing is logged when the code's number is below 20000.</returns>
    public Failure Chain(IResultCode code, ILogger logger, IResultDetails? details = null)
    {
        if (code.Id >= FailureNumbers.First)
            code.Log(logger, details);

        return Chained(code, details);
    }

    // The chain both overloads make; the logged one writes its line first and never calls the one without a logger (FDW083).
    private Failure Chained(IResultCode code, IResultDetails? details) =>
        code.Id < FailureNumbers.First
            ? RefusedNumber(code.Id)
            : new Failure(code, [ResultMessages.CodeMessage(code, MessageSeverity.Error, details), .. Messages], details, (Unsuccessful)this);

    /// <summary>
    /// Keeps this failure whole and adds the caller's message after its own, which says where it surfaced. What classifies the failure is
    /// still its own code and first coded message.
    /// </summary>
    /// <param name="context">The caller's message.</param>
    /// <returns>This failure with the message last.</returns>
    public Failure Caused(IGenericMessage context) => new(Code, [.. Messages, context], Details, Cause);

    /// <summary>
    /// Keeps this failure whole and states the code it is known by, for one that was built from messages and whose caller acts on what failed.
    /// </summary>
    /// <param name="code">The code, numbered 20000 or more. Its own message is not added: the messages already say what failed.</param>
    /// <returns>This failure with the code; this failure as it is when it already has one; <see cref="FailureGivenNonFailureNumber"/> when the code's number is below 20000.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Failure WithCode(IResultCode code)
    {
        if (code.Id < FailureNumbers.First)
            return RefusedNumber(code.Id);

        return Code is null ? new Failure(code, Messages, Details, Cause) : this;
    }

    /// <summary>Keeps this failure whole and adds details; a key it already holds takes the new value.</summary>
    /// <param name="details">The details to add.</param>
    /// <returns>This failure with the details added.</returns>
    public Failure WithDetails(IResultDetails details) => new(Code, Messages, ResultMessages.MergeDetails(Details, details), Cause);

    /// <inheritdoc/>
    Unsuccessful IUnsuccessfulCase.Chain(IResultCode code, IResultDetails? details) => Chained(code, details);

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
    /// <remarks>A failure always holds a message: one built with none holds <see cref="UnstatedFailure"/>.</remarks>
    IGenericMessage IResultCase.Reason(string valueType) => Messages[Messages.Count - 1];

    /// <inheritdoc/>
    IReadOnlyList<IGenericMessage> IResultCase.FailureMessages => Messages;

    /// <inheritdoc/>
    int? IResultCase.FailureResultCode => Number;

    /// <inheritdoc/>
    int? IResultCase.CancelledResultCode => null;

    /// <inheritdoc/>
    int? IResultCase.ResultCode => Number;

    /// <inheritdoc/>
    string IResultCase.StatusName => ResultStatuses.ByName("Failure").Name;

    /// <inheritdoc/>
    Unsuccessful IResultCase.CausedFor(IGenericMessage context, string valueType) => Caused(context);

    /// <inheritdoc/>
    Unsuccessful IResultCase.ChainedFor(IResultCode code, IResultDetails? details, string valueType) => Chained(code, details);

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

    // A failure stated by a code whose number is not checked. Beside From, only a success refused for its code's severity uses it.
    internal static Failure Stated(IResultCode code, IResultDetails? details) =>
        new(code, [ResultMessages.CodeMessage(code, MessageSeverity.Error, details)], details, null);

    // Built directly, so the refusal is never refused itself.
    internal static Failure RefusedNumber(int number) => new(null, [FailureGivenNonFailureNumber.Message(number)], null, null);
}
