using System;
using System.Collections.Generic;
using Fdw.Messages;
using Fdw.Results.Abstractions;

namespace Fdw.Results;

/// <summary>
/// The case of a result that succeeded and carries no value (FDW-8210). It is built with <c>Result.Succeeded</c>, which refuses a
/// code or a status that is not a success.
/// </summary>
public sealed class Success : IResultCase
{
    internal Success(IResultStatus status, IResultCode? code, IReadOnlyList<IGenericMessage> messages, IResultDetails? details)
    {
        Status = status;
        Code = code;
        Messages = messages;
        Details = details;
    }

    /// <summary>Gets the kind of success, such as Success or SuccessWithWarnings. It is always a success status.</summary>
    public IResultStatus Status { get; }

    /// <summary>Gets the code the success was built from, or <see langword="null"/> when it was built without one.</summary>
    public IResultCode? Code { get; }

    /// <summary>Gets the messages, in the order they were added; empty when there are none.</summary>
    public IReadOnlyList<IGenericMessage> Messages { get; }

    /// <summary>Gets the details, or <see langword="null"/> when the success has none.</summary>
    public IResultDetails? Details { get; }

    /// <inheritdoc/>
    Result<TOther> IResultCase.PassUp<TOther>() => Failure.From(SuccessPassedUp.Message(nameof(Result), typeof(TOther).Name));

    /// <inheritdoc/>
    IGenericMessage IResultCase.Reason(string valueType) => throw new InvalidOperationException("A successful result has no failure reason.");

    /// <inheritdoc/>
    /// <remarks>ArgumentException, as 1.x's Caused threw for a success cause, so a catch moved from 1.x still catches it (DR-12631).</remarks>
    Unsuccessful IResultCase.CausedFor(IGenericMessage context, string valueType) => SuccessRefusals.AsCause(this);

    /// <inheritdoc/>
    /// <remarks>
    /// As 1.x's Chain(code, success) built it: the code's message first, then the success's own messages (DR-12631). A failure's cause
    /// is unsuccessful, so the success is not kept as one: its own code is not in the failure's CodeChain and its details are not carried, where
    /// 1.x kept both reachable through InnerResult (DR-12633). Its details are not merged into the failure's, since the HTTP answer relays a
    /// failure's own details.
    /// </remarks>
    Unsuccessful IResultCase.ChainedFor(IResultCode code, IResultDetails? details, string valueType) =>
        code.Id < FailureNumbers.First
            ? Failure.RefusedNumber(code.Id)
            : new Failure(code, [ResultMessages.CodeMessage(code, MessageSeverity.Error, details), .. Messages], details, null);

    /// <inheritdoc/>
    Result IResultCase.WithDetailsResult(IResultDetails details) => new Success(Status, Code, Messages, ResultMessages.MergeDetails(Details, details));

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
}

/// <summary>
/// The case of a result that succeeded with a value (FDW-8210). It is built with <c>Result&lt;T&gt;.Succeeded</c>, which refuses a
/// code or a status that is not a success, and a null value.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
public sealed class Success<T> : IValueResultCase
{
    internal Success(T value, IResultStatus status, IResultCode? code, IReadOnlyList<IGenericMessage> messages, IResultDetails? details)
    {
        Value = value;
        Status = status;
        Code = code;
        Messages = messages;
        Details = details;
    }

    /// <summary>Gets the value. It is never null.</summary>
    public T Value { get; }

    /// <summary>Gets the kind of success, such as Success or SuccessWithWarnings. It is always a success status.</summary>
    public IResultStatus Status { get; }

    /// <summary>Gets the code the success was built from, or <see langword="null"/> when it was built without one.</summary>
    public IResultCode? Code { get; }

    /// <summary>Gets the messages, in the order they were added; empty when there are none.</summary>
    public IReadOnlyList<IGenericMessage> Messages { get; }

    /// <summary>Gets the details, or <see langword="null"/> when the success has none.</summary>
    public IResultDetails? Details { get; }

    /// <inheritdoc/>
    /// <remarks>The value is converted through <see langword="object"/>: As's constraint makes the value's type convert.</remarks>
    Result<TOther> IValueResultCase.As<TOther>() => new Success<TOther>((TOther)(object)Value!, Status, Code, Messages, Details);

    /// <inheritdoc/>
    Result<TOther> IResultCase.PassUp<TOther>() => Failure.From(SuccessPassedUp.Message($"Result<{typeof(T).Name}>", typeof(TOther).Name));

    /// <inheritdoc/>
    IGenericMessage IResultCase.Reason(string valueType) => throw new InvalidOperationException("A successful result has no failure reason.");

    /// <inheritdoc/>
    /// <remarks>ArgumentException, as 1.x's Caused threw for a success cause, so a catch moved from 1.x still catches it (DR-12631).</remarks>
    Unsuccessful IResultCase.CausedFor(IGenericMessage context, string valueType) => SuccessRefusals.AsCause(this);

    /// <inheritdoc/>
    /// <remarks>
    /// As 1.x's Chain(code, success) built it: the code's message first, then the success's own messages (DR-12631). A failure's cause
    /// is unsuccessful, so the success is not kept as one: its own code is not in the failure's CodeChain and its details are not carried, where
    /// 1.x kept both reachable through InnerResult (DR-12633). Its details are not merged into the failure's, since the HTTP answer relays a
    /// failure's own details.
    /// </remarks>
    Unsuccessful IResultCase.ChainedFor(IResultCode code, IResultDetails? details, string valueType) =>
        code.Id < FailureNumbers.First
            ? Failure.RefusedNumber(code.Id)
            : new Failure(code, [ResultMessages.CodeMessage(code, MessageSeverity.Error, details), .. Messages], details, null);

    /// <inheritdoc/>
    Result IResultCase.WithDetailsResult(IResultDetails details) => new Success(Status, Code, Messages, ResultMessages.MergeDetails(Details, details));

    /// <inheritdoc/>
    IValueResultCase IValueResultCase.WithDetailsValue(IResultDetails details) =>
        new Success<T>(Value, Status, Code, Messages, ResultMessages.MergeDetails(Details, details));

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
    /// <remarks>The value is converted through <see langword="object"/>: the only caller asks for the result's own <c>T</c>.</remarks>
    bool IValueResultCase.HasSucceeded<TValue>(out TValue? value) where TValue : default
    {
        value = (TValue)(object)Value!;
        return true;
    }

    /// <inheritdoc/>
    Result IValueResultCase.WithoutValue() => new Success(Status, Code, Messages, Details);

    /// <inheritdoc/>
    Result IValueResultCase.PassUp(string valueType) => Failure.From(SuccessPassedUp.Message($"Result<{valueType}>", nameof(Result)));
}
