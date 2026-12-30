using System.Collections.Generic;
using Fdw.Messages;
using Fdw.Results.Abstractions;

namespace Fdw.Results;

/// <summary>
/// The case of a <see cref="Result{T}"/> whose value is deliberately absent (FDW-8436; ask 26014d5b): SQL NULL, no setting found, not
/// found. It is not a failure and not a success: a success always has a value.
/// </summary>
/// <remarks>
/// It is built with <c>Result&lt;T&gt;.NoValue</c>, which refuses what <c>Succeeded</c> refuses. It is not generic, so a method returns a received
/// None as it is, whatever its own <c>T</c> is. It holds what a success with no value held before 2.0, a success status, a code and the messages, so
/// a move from a success with no value keeps all of them.
/// </remarks>
public sealed class None : IValueResultCase
{
    internal None(IResultStatus status, IResultCode? code, IReadOnlyList<IGenericMessage> messages, IResultDetails? details)
    {
        Status = status;
        Code = code;
        Messages = messages;
        Details = details;
    }

    /// <summary>Gets the kind of success it reports, such as Success or SuccessWithWarnings. It is always a success status.</summary>
    public IResultStatus Status { get; }

    /// <summary>Gets the code it was built from, or <see langword="null"/> when it was built without one.</summary>
    public IResultCode? Code { get; }

    /// <summary>Gets the messages, in the order they were added; empty when there are none.</summary>
    public IReadOnlyList<IGenericMessage> Messages { get; }

    /// <summary>Gets the details, or <see langword="null"/> when there are none.</summary>
    public IResultDetails? Details { get; }

    /// <inheritdoc/>
    Result<TOther> IValueResultCase.As<TOther>() => this;

    /// <inheritdoc/>
    /// <remarks>A None passes up as it is, so a "not found" stays one in its caller's result.</remarks>
    Result<TOther> IResultCase.PassUp<TOther>() => this;

    /// <inheritdoc/>
    /// <remarks>A None reaches a failure path wherever its value type cannot hold null (its HasSucceeded answers no), and a reason read there
    /// must not throw, so it states the missing value (on 1.x a success holding null threw for FailureReason and gave this for NoValueReason).</remarks>
    IGenericMessage IResultCase.Reason(string valueType) => MissingValue.Message(valueType);

    /// <inheritdoc/>
    Unsuccessful IResultCase.CausedFor(IGenericMessage context, string valueType) => Failure.From([MissingValue.Message(valueType), context]);

    /// <inheritdoc/>
    /// <remarks>The None's own messages are kept ahead of <see cref="MissingValue"/>, as a 1.x success holding null kept its messages (DR-12631).</remarks>
    Unsuccessful IResultCase.ChainedFor(IResultCode code, IResultDetails? details, string valueType) =>
        Failure.From([.. Messages, MissingValue.Message(valueType)]).Chain(code, details);

    /// <inheritdoc/>
    /// <remarks>A None is never held by a result with no value; read as one, it is the success WithoutValue gives.</remarks>
    Result IResultCase.WithDetailsResult(IResultDetails details) => new Success(Status, Code, Messages, ResultMessages.MergeDetails(Details, details));

    /// <inheritdoc/>
    IValueResultCase IValueResultCase.WithDetailsValue(IResultDetails details) => new None(Status, Code, Messages, ResultMessages.MergeDetails(Details, details));

    /// <inheritdoc/>
    IReadOnlyList<IResultCode> IResultCase.CodeChain => Code is { } code ? [code] : [];

    /// <inheritdoc/>
    IReadOnlyList<IResultDetails> IResultCase.DetailsChain => Details is { } details ? [details] : [];

    /// <inheritdoc/>
    Unsuccessful? IResultCase.RootCause => null;

    /// <inheritdoc/>
    IReadOnlyList<IGenericMessage> IResultCase.FailureMessages => [];

    /// <inheritdoc/>
    int? IResultCase.FailureResultCode => null;

    /// <inheritdoc/>
    int? IResultCase.CancelledResultCode => null;

    /// <inheritdoc/>
    int? IResultCase.ResultCode => null;

    /// <inheritdoc/>
    string IResultCase.StatusName => Status.Name;

    /// <inheritdoc/>
    /// <remarks>
    /// True with null where the value's type can hold null, as a success holding null was on 1.x, so code moved from it keeps its own handling of the
    /// absent value. False where it cannot (int, Guid, bool...): the default of such a type is a value that could be real, so it is never given as
    /// the value; the None takes the caller's pass-up path instead (DR-12509).
    /// </remarks>
    bool IValueResultCase.HasSucceeded<TValue>(out TValue? value) where TValue : default
    {
        value = default;
        return value is null;
    }

    /// <inheritdoc/>
    Result IValueResultCase.WithoutValue() => new Success(Status, Code, Messages, Details);

    /// <inheritdoc/>
    /// <remarks>The caller could not go on without the value, and a result with no value has no None to say so; a success here would say that the
    /// work was done (FDW-8859). The None's own messages are kept ahead of <see cref="MissingValue"/>, as <c>Chain</c> keeps them.</remarks>
    Result IValueResultCase.PassUp(string valueType) => Failure.From([.. Messages, MissingValue.Message(valueType)]);
}
