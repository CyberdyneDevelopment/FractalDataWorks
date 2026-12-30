using System;
using System.Collections.Generic;
using Fdw.Messages;
using Fdw.Results.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Results;

/// <summary>
/// A result with no value (FDW-8210): a success, a failure or a cancel. The compiler checks that a switch over it handles all three.
/// </summary>
/// <remarks>
/// A method returns a <see cref="Failure"/> or a <see cref="Cancelled"/> as it is. Reading a <c>default</c> result throws, because it holds no case.
/// </remarks>
public union Result(Success, Failure, Cancelled)
{
    /// <summary>Gets a value indicating whether the operation succeeded.</summary>
    public bool IsSuccess => this is Success;

    /// <summary>Gets a value indicating whether the operation failed. A cancel is not a failure.</summary>
    public bool IsFailure => this is Failure;

    /// <summary>Gets a value indicating whether the operation was cancelled: it neither succeeded nor failed.</summary>
    public bool IsCancelled => this is Cancelled;

    /// <summary>Gets the messages, in the order they were added.</summary>
    public IReadOnlyList<IGenericMessage> Messages => Case.Messages;

    /// <summary>Gets the details, or <see langword="null"/> when there are none.</summary>
    public IResultDetails? Details => Case.Details;

    /// <summary>Gets the code of the case held: its own, or <see langword="null"/> when it has none; a cancel's 10010 (FDW-8212).</summary>
    public IResultCode? Code => Case.Code;

    /// <summary>Gets the codes of the case held and of its causes, outermost first, as 1.x's CodeChain (FDW-8212).</summary>
    public IReadOnlyList<IResultCode> CodeChain => Case.CodeChain;

    /// <summary>
    /// Gets the details of the case held and of its causes, outermost first, as a walk of 1.x's InnerResult read them (FDW-8212). A success or a None
    /// gives its own, or none.
    /// </summary>
    public IReadOnlyList<IResultDetails> DetailsChain => Case.DetailsChain;

    /// <summary>
    /// Gets the innermost cause of a failure or a cancel, as 1.x's RootCause (FDW-8212); <see langword="null"/> for a success or a None, which holds no
    /// cause.
    /// </summary>
    public Unsuccessful? RootCause => Case.RootCause;

    /// <summary>Gets the text of the last message added, or <see langword="null"/> when there is no message.</summary>
    public string? CurrentMessage
    {
        get
        {
            var messages = Messages;
            return messages.Count > 0 ? messages[messages.Count - 1].Message : null;
        }
    }

    // A default union holds no case: FDW078 refuses one at compile time, and reading one throws here, as a switch over it would.
    internal IResultCase Case => Value as IResultCase ?? throw new InvalidOperationException("A default result holds no case.");

    /// <summary>Passes a failure or a cancel up as a result of a value type (FDW-8212): <c>if (!r.IsSuccess) return r.PassUp&lt;T&gt;();</c></summary>
    /// <typeparam name="TOther">The type of the value of the result passed up.</typeparam>
    /// <returns>A failure or a cancel as it is; for a success, the failure <see cref="SuccessPassedUp"/>, since a success is not passed up.</returns>
    [ReturnsResultCodes(SuccessPassedUp.ResultCode)]
    public Result<TOther> PassUp<TOther>() => Case.PassUp<TOther>();

    /// <summary>
    /// Keeps a failure or a cancel whole and adds the caller's message after its own, as 1.x's <c>Caused</c> did (FDW-8212).
    /// </summary>
    /// <param name="context">The caller's message, which says where it surfaced.</param>
    /// <returns>The same failure or cancel with the message last.</returns>
    /// <exception cref="ArgumentException">The result is a success, which has nothing to carry (1.x's type, so a moved catch still catches it).</exception>
    public Result Caused(IGenericMessage context) => Case.CausedFor(context, nameof(Result)).ToResult();

    /// <summary>Puts a code in front of the result, as 1.x's <c>Chain(code, inner)</c> did (FDW-8212).</summary>
    /// <param name="code">The outer code, numbered 20000 or more.</param>
    /// <param name="details">Optional details.</param>
    /// <returns>
    /// The outer failure; a cancel stays a cancel with the code's text added; a success becomes the failure of the code, its messages after the
    /// code's; the failure
    /// <see cref="FailureGivenNonFailureNumber"/> when the code's number is below 20000.
    /// </returns>
    public Result Chain(IResultCode code, IResultDetails? details = null) => Chained(code, details);

    /// <summary>The same as the other <c>Chain</c>, and logs the code (FDW-8212).</summary>
    /// <param name="code">The outer code, numbered 20000 or more.</param>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="details">Optional details.</param>
    /// <returns>What the other <c>Chain</c> returns. Nothing is logged when the code's number is below 20000.</returns>
    public Result Chain(IResultCode code, ILogger logger, IResultDetails? details = null)
    {
        if (code.Id >= FailureNumbers.First)
            code.Log(logger, details);

        return Chained(code, details);
    }

    // The chain both overloads make; the logged one writes its line first and never calls the one without a logger (FDW083).
    private Result Chained(IResultCode code, IResultDetails? details) => Case.ChainedFor(code, details, nameof(Result)).ToResult();

    /// <summary>Keeps the outcome and adds details, as 1.x's <c>WithDetails</c> did (FDW-8212).</summary>
    /// <param name="details">The details to add; a key the result already holds takes the new value.</param>
    /// <returns>The same outcome, code and messages with the details added.</returns>
    public Result WithDetails(IResultDetails details) => Case.WithDetailsResult(details);

    /// <summary>
    /// Ends a failure or a cancel here, on purpose, and logs it (FDW-10707): the answer is already decided, as when a rollback fails after the failure it follows.
    /// </summary>
    /// <param name="log">Writes the log line, given the reason (a failure's or a cancel's last message).</param>
    public void LogAndEnd(Func<IGenericMessage, IGenericMessage> log)
    {
        if (IsFailure || IsCancelled)
            _ = log(Case.Reason(nameof(Result)));
    }

    /// <summary>Creates a success with the messages given, if any.</summary>
    /// <param name="messages">The messages.</param>
    /// <returns>The success.</returns>
    public static Result Succeeded(params IGenericMessage[] messages) =>
        new Success(ResultStatuses.ByName("Success"), null, [.. messages], null);

    /// <summary>Creates a success from a code.</summary>
    /// <param name="code">The code, whose severity is a success.</param>
    /// <param name="details">Optional details, formatted into the code's message.</param>
    /// <returns>
    /// The success; the failure <see cref="SuccessGivenCancelledCode"/> for the cancelled code, and a failure with the code itself when its
    /// severity is not a success.
    /// </returns>
    public static Result Succeeded(IResultCode code, IResultDetails? details = null)
    {
        if (SuccessRefusals.Of(code, details) is { } refusal)
            return refusal;

        return new Success(
            ResultStatuses.ByName("Success"), code, [ResultMessages.CodeMessage(code, MessageSeverity.Information, details)], details);
    }

    /// <summary>Creates a success of a stated kind, such as SuccessWithWarnings.</summary>
    /// <param name="status">The success status.</param>
    /// <param name="messages">The messages.</param>
    /// <returns>The success; the failure <see cref="SuccessGivenNonSuccessStatus"/> for a status that is not a success.</returns>
    public static Result Succeeded(IResultStatus status, params IGenericMessage[] messages)
    {
        if (SuccessRefusals.Of(status) is { } refusal)
            return refusal;

        return new Success(status, null, [.. messages], null);
    }
}

/// <summary>
/// A result with a value (FDW-8210, FDW-8436): a success that carries one, a <see cref="None"/> whose value is deliberately absent, a failure or a
/// cancel. The compiler checks that a switch over it handles all four, and only the success has a value to read.
/// </summary>
/// <remarks>
/// <typeparamref name="T"/> is the type of the value. It has no <c>typeparam</c> tag, because RCS1263 does not find a union's type parameter.
/// A method returns a <see cref="None"/>, a <see cref="Failure"/> or a <see cref="Cancelled"/> as it is, whatever <typeparamref name="T"/> is. A success
/// always has a value: a producer that has none says so with <c>NoValue</c>. Reading a <c>default</c> result throws, because it holds no case. A union is not covariant; <c>As</c> gives a result of a base type or interface.
/// </remarks>
public union Result<T>(Success<T>, None, Failure, Cancelled)
{
    /// <summary>Gets a value indicating whether the operation succeeded with a value. A <see cref="None"/> is not a success.</summary>
    public bool IsSuccess => this is Success<T>;

    /// <summary>Gets a value indicating whether the value is deliberately absent: neither a success nor a failure.</summary>
    public bool IsNone => this is None;

    /// <summary>Gets a value indicating whether the operation failed. A cancel is not a failure.</summary>
    public bool IsFailure => this is Failure;

    /// <summary>Gets a value indicating whether the operation was cancelled: it neither succeeded nor failed.</summary>
    public bool IsCancelled => this is Cancelled;

    /// <summary>Gets the messages, in the order they were added.</summary>
    public IReadOnlyList<IGenericMessage> Messages => Case.Messages;

    /// <summary>Gets the details, or <see langword="null"/> when there are none.</summary>
    public IResultDetails? Details => Case.Details;

    /// <summary>Gets the code of the case held: its own, or <see langword="null"/> when it has none; a cancel's 10010 (FDW-8212).</summary>
    public IResultCode? Code => Case.Code;

    /// <summary>Gets the codes of the case held and of its causes, outermost first, as 1.x's CodeChain (FDW-8212).</summary>
    public IReadOnlyList<IResultCode> CodeChain => Case.CodeChain;

    /// <summary>
    /// Gets the details of the case held and of its causes, outermost first, as a walk of 1.x's InnerResult read them (FDW-8212). A success or a None
    /// gives its own, or none.
    /// </summary>
    public IReadOnlyList<IResultDetails> DetailsChain => Case.DetailsChain;

    /// <summary>
    /// Gets the innermost cause of a failure or a cancel, as 1.x's RootCause (FDW-8212); <see langword="null"/> for a success or a None, which holds no
    /// cause.
    /// </summary>
    public Unsuccessful? RootCause => Case.RootCause;

    /// <summary>Gets the text of the last message added, or <see langword="null"/> when there is no message.</summary>
    public string? CurrentMessage
    {
        get
        {
            var messages = Messages;
            return messages.Count > 0 ? messages[messages.Count - 1].Message : null;
        }
    }

    // A default union holds no case: FDW078 refuses one at compile time, and reading one throws here, as a switch over it would.
    internal IValueResultCase Case => Value as IValueResultCase ?? throw new InvalidOperationException("A default result holds no case.");

    /// <summary>
    /// Says whether the result succeeded, and gives its value (FDW-8212): <c>if (!r.HasSucceeded(out var value)) return r.PassUp&lt;TOther&gt;();</c>
    /// </summary>
    /// <remarks>
    /// Where <typeparamref name="T"/> can hold null, a None answers <see langword="true"/> and gives <see langword="null"/>, as a success holding null
    /// did on 1.x: code moved to the unions keeps its own handling of an absent value. <see cref="IsSuccess"/> and <see cref="IsNone"/> tell the two
    /// apart. Where it cannot (int, Guid, bool...), a None answers <see langword="false"/>, because the type's default is a value that could be real,
    /// and <see cref="PassUp{TOther}"/> passes the None up as it is.
    /// </remarks>
    /// <param name="value">The value of a success; not to be read when the answer is <see langword="false"/>.</param>
    /// <returns>
    /// <see langword="true"/> for a success, and for a None where <typeparamref name="T"/> can hold null; <see langword="false"/> for a None of any
    /// other value type, a failure or a cancel.
    /// </returns>
    public bool HasSucceeded(out T? value) => Case.HasSucceeded(out value);

    /// <summary>Passes a None, a failure or a cancel up as a result of another value type (FDW-8212).</summary>
    /// <typeparam name="TOther">The type of the value of the result passed up.</typeparam>
    /// <returns>A None, a failure or a cancel as it is; for a success, the failure <see cref="SuccessPassedUp"/>, since a success is read, not passed up.</returns>
    [ReturnsResultCodes(SuccessPassedUp.ResultCode)]
    public Result<TOther> PassUp<TOther>() => Case.PassUp<TOther>();

    /// <summary>
    /// Answers a None of a list as an empty success (ask feefdc1b): a read that answers a list and finds nothing has found zero items, which
    /// is a real answer, not an absent value.
    /// </summary>
    /// <remarks>
    /// The data layer applies it where every list read leaves it (<c>ConnectionBase.Execute</c> and the configuration gateway's derived values), so
    /// a caller of a list read is never handed a None. The rule cannot live where the case is made: a None enters a result through <c>NoValue</c>,
    /// through <see cref="PassUp{TOther}"/> and through the implicit case conversion.
    /// </remarks>
    /// <returns>
    /// For a None where <typeparamref name="T"/> is a one-dimensional array, <see cref="System.Collections.IEnumerable"/>, or
    /// <see cref="IEnumerable{T}"/>, <see cref="IReadOnlyList{T}"/>, <see cref="IReadOnlyCollection{T}"/>, <see cref="ICollection{T}"/> or
    /// <see cref="IList{T}"/>, a success holding an empty array with the None's status, code, messages and details; any other result as it is.
    /// </returns>
    public Result<T> EmptyWhenNone()
        => this is None none && EmptyList<T>.Empty is T empty ? new Success<T>(empty, none.Status, none.Code, none.Messages, none.Details) : this;

    /// <summary>Passes a None, a failure or a cancel up from a method that declares <see cref="Result"/> (FDW-8859).</summary>
    /// <remarks>
    /// For the branch where the value is not there and the method cannot go on. <see cref="WithoutValue"/> is for work that is done: it answers a
    /// success for a None, so a guard that returned it would say the work was done.
    /// </remarks>
    /// <returns>
    /// A failure or a cancel as it is; for a None, a failure with the None's messages and <see cref="MissingValue"/>; for a success, the failure
    /// <see cref="SuccessPassedUp"/>, since a success is read, not passed up.
    /// </returns>
    [ReturnsResultCodes(MissingValue.ResultCode, SuccessPassedUp.ResultCode)]
    public Result PassUp() => Case.PassUp(typeof(T).Name);

    /// <summary>Gives the result of finished work as one with no value (FDW-8212), where a method that declares <see cref="Result"/> returns it.</summary>
    /// <remarks>Not for a guard whose value is missing: that is <see cref="PassUp()"/>.</remarks>
    /// <returns>A success for a success or a None, with the same status, code, messages and details; a failure or a cancel as it is.</returns>
    public Result WithoutValue() => Case.WithoutValue();

    /// <summary>
    /// Keeps a failure or a cancel whole and adds the caller's message after its own, as 1.x's <c>Caused</c> did (FDW-8212).
    /// </summary>
    /// <param name="context">The caller's message, which says where it surfaced.</param>
    /// <returns>The same failure or cancel with the message last; a None becomes the failure MissingValue with the message.</returns>
    /// <exception cref="ArgumentException">The result is a success, which has nothing to carry (1.x's type, so a moved catch still catches it).</exception>
    public Result<T> Caused(IGenericMessage context) => Case.CausedFor(context, typeof(T).Name).ToResult<T>();

    /// <summary>Puts a code in front of the result, as 1.x's <c>Chain(code, inner)</c> did (FDW-8212).</summary>
    /// <param name="code">The outer code, numbered 20000 or more.</param>
    /// <param name="details">Optional details.</param>
    /// <returns>
    /// The outer failure; a cancel stays a cancel with the code's text added; a success becomes the failure of the code, its messages after the
    /// code's; the failure
    /// <see cref="FailureGivenNonFailureNumber"/> when the code's number is below 20000.
    /// </returns>
    public Result<T> Chain(IResultCode code, IResultDetails? details = null) => Chained(code, details);

    /// <summary>The same as the other <c>Chain</c>, and logs the code (FDW-8212).</summary>
    /// <param name="code">The outer code, numbered 20000 or more.</param>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="details">Optional details.</param>
    /// <returns>What the other <c>Chain</c> returns. Nothing is logged when the code's number is below 20000.</returns>
    public Result<T> Chain(IResultCode code, ILogger logger, IResultDetails? details = null)
    {
        if (code.Id >= FailureNumbers.First)
            code.Log(logger, details);

        return Chained(code, details);
    }

    // The chain both overloads make; the logged one writes its line first and never calls the one without a logger (FDW083).
    private Result<T> Chained(IResultCode code, IResultDetails? details) => Case.ChainedFor(code, details, typeof(T).Name).ToResult<T>();

    /// <summary>Keeps the outcome and the value and adds details, as 1.x's <c>WithDetails</c> did (FDW-8212).</summary>
    /// <param name="details">The details to add; a key the result already holds takes the new value.</param>
    /// <returns>The same case, value, code and messages with the details added.</returns>
    public Result<T> WithDetails(IResultDetails details) => Case.WithDetailsValue(details).As<T>();

    /// <summary>
    /// Ends a failure or a cancel here, on purpose, and logs it (FDW-10707): the answer is already decided, as when a rollback fails after the failure it follows.
    /// </summary>
    /// <param name="log">Writes the log line, given the reason (a failure's or a cancel's last message).</param>
    /// <remarks>A success and a None have no failure to end, so nothing is logged.</remarks>
    public void LogAndEnd(Func<IGenericMessage, IGenericMessage> log)
    {
        if (IsFailure || IsCancelled)
            _ = log(Case.Reason(typeof(T).Name));
    }

    /// <summary>Creates a <see cref="None"/>: the value is deliberately absent. Its status is Success.</summary>
    /// <param name="messages">The messages, if any.</param>
    /// <returns>The None.</returns>
    public static Result<T> NoValue(params IGenericMessage[] messages) => new None(ResultStatuses.ByName("Success"), null, [.. messages], null);

    /// <summary>Creates a <see cref="None"/> from a code.</summary>
    /// <param name="code">The code, whose severity is a success.</param>
    /// <param name="details">Optional details, formatted into the code's message.</param>
    /// <returns>
    /// The None; the failure <see cref="SuccessGivenCancelledCode"/> for the cancelled code, and a failure with the code itself when its severity is
    /// not a success, as <c>Succeeded</c> answers.
    /// </returns>
    public static Result<T> NoValue(IResultCode code, IResultDetails? details = null)
    {
        if (SuccessRefusals.Of(code, details) is { } refusal)
            return refusal;

        return new None(ResultStatuses.ByName("Success"), code, [ResultMessages.CodeMessage(code, MessageSeverity.Information, details)], details);
    }

    /// <summary>Creates a <see cref="None"/> of a stated kind, such as SuccessWithWarnings.</summary>
    /// <param name="status">The success status.</param>
    /// <param name="messages">The messages.</param>
    /// <returns>The None; the failure <see cref="SuccessGivenNonSuccessStatus"/> for a status that is not a success.</returns>
    public static Result<T> NoValue(IResultStatus status, params IGenericMessage[] messages)
    {
        if (SuccessRefusals.Of(status) is { } refusal)
            return refusal;

        return new None(status, null, [.. messages], null);
    }

    /// <summary>Creates a success with a value and the messages given, if any.</summary>
    /// <param name="value">The value.</param>
    /// <param name="messages">The messages.</param>
    /// <returns>The success; the failure <see cref="MissingValue"/> when the value is null. A value that is deliberately absent is <c>NoValue</c>.</returns>
    public static Result<T> Succeeded(T value, params IGenericMessage[] messages)
    {
        if (value is null)
            return Failure.From(MissingValue.Message(typeof(T).Name));

        return new Success<T>(value, ResultStatuses.ByName("Success"), null, [.. messages], null);
    }

    /// <summary>Creates a success with a value from a code.</summary>
    /// <param name="value">The value.</param>
    /// <param name="code">The code, whose severity is a success.</param>
    /// <param name="details">Optional details, formatted into the code's message.</param>
    /// <returns>
    /// The success; the failure <see cref="SuccessGivenCancelledCode"/> for the cancelled code, a failure with the code itself when its
    /// severity is not a success, and the failure <see cref="MissingValue"/> when the value is null.
    /// </returns>
    public static Result<T> Succeeded(T value, IResultCode code, IResultDetails? details = null)
    {
        if (SuccessRefusals.Of(code, details) is { } refusal)
            return refusal;

        if (value is null)
            return Failure.From(MissingValue.Message(typeof(T).Name));

        return new Success<T>(
            value, ResultStatuses.ByName("Success"), code, [ResultMessages.CodeMessage(code, MessageSeverity.Information, details)], details);
    }

    /// <summary>Creates a success with a value and a stated kind, such as SuccessWithWarnings.</summary>
    /// <param name="value">The value.</param>
    /// <param name="status">The success status.</param>
    /// <param name="messages">The messages.</param>
    /// <returns>
    /// The success; the failure <see cref="SuccessGivenNonSuccessStatus"/> for a status that is not a success, and the failure
    /// <see cref="MissingValue"/> when the value is null.
    /// </returns>
    public static Result<T> Succeeded(T value, IResultStatus status, params IGenericMessage[] messages)
    {
        if (SuccessRefusals.Of(status) is { } refusal)
            return refusal;

        if (value is null)
            return Failure.From(MissingValue.Message(typeof(T).Name));

        return new Success<T>(value, status, null, [.. messages], null);
    }
}
