using System.Collections.Generic;
using Fdw.Messages;
using Fdw.Results.Abstractions;

namespace Fdw.Results;

/// <summary>
/// Reads the category of a failed result: what kind of failure it is, from the number of its code (FDW-2338).
/// </summary>
/// <remarks>
/// A code's category is its number divided by 10000. A result built from a result code carries that code (or one in its chain); a
/// result built from a <c>[MessageLogging]</c> message carries no code and only the message's <c>PREFIX-NNNNN</c> text, whose number
/// encodes the category the same way. Both are read, the result's own code first, so a caller asking "was this missing" gets the same
/// answer whichever way the failure was made. Success and progress numbers (below 20000) are not failures and are skipped. A cancel has no category (FDW-6060), whatever numbers its messages carry.
/// </remarks>
public static class FailureCategory
{
    private const int CategoryBand = 10000;
    private const int FirstFailureNumber = 20000;

    /// <summary>Reads the category of a failure held by a result.</summary>
    /// <param name="result">The result.</param>
    /// <returns>The category of the failure; null for any other case, a cancel included, or a failure that carries no categorized code.</returns>
    public static IResultCategory? Of(Result result) => result.IsFailure ? Category(result.Code, result.CodeChain, result.Messages) : null;

    /// <summary>Reads the category of a failure held by a result.</summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="result">The result.</param>
    /// <returns>The category of the failure; null for any other case, a cancel included, or a failure that carries no categorized code.</returns>
    public static IResultCategory? Of<T>(Result<T> result) => result.IsFailure ? Category(result.Code, result.CodeChain, result.Messages) : null;

    /// <summary>Reads the category of a failure held by an unsuccessful result.</summary>
    /// <param name="result">The result.</param>
    /// <returns>The category of the failure; null for a cancel, or a failure that carries no categorized code.</returns>
    public static IResultCategory? Of(Unsuccessful result) => result.IsFailure ? Category(result.Code, result.CodeChain, result.Messages) : null;

    /// <summary>Says whether a result holds a "missing" failure.</summary>
    /// <param name="result">The result.</param>
    /// <returns>True when the failure is in the missing category.</returns>
    public static bool IsMissing(Result result) => ReferenceEquals(Of(result), ResultCategories.Missing);

    /// <summary>Says whether a result holds a "missing" failure.</summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="result">The result.</param>
    /// <returns>True when the failure is in the missing category.</returns>
    public static bool IsMissing<T>(Result<T> result) => ReferenceEquals(Of(result), ResultCategories.Missing);

    /// <summary>Says whether an unsuccessful result is a "missing" failure.</summary>
    /// <param name="result">The result.</param>
    /// <returns>True when the failure is in the missing category.</returns>
    public static bool IsMissing(Unsuccessful result) => ReferenceEquals(Of(result), ResultCategories.Missing);

    /// <summary>Says whether a result holds a "forbidden" failure.</summary>
    /// <param name="result">The result.</param>
    /// <returns>True when the failure is in the forbidden category.</returns>
    public static bool IsForbidden(Result result) => ReferenceEquals(Of(result), ResultCategories.Forbidden);

    /// <summary>Says whether a result holds a "forbidden" failure.</summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="result">The result.</param>
    /// <returns>True when the failure is in the forbidden category.</returns>
    public static bool IsForbidden<T>(Result<T> result) => ReferenceEquals(Of(result), ResultCategories.Forbidden);

    /// <summary>Says whether an unsuccessful result is a "forbidden" failure.</summary>
    /// <param name="result">The result.</param>
    /// <returns>True when the failure is in the forbidden category.</returns>
    public static bool IsForbidden(Unsuccessful result) => ReferenceEquals(Of(result), ResultCategories.Forbidden);

    /// <summary>Says whether a result holds a "conflict" failure (FDW-9487).</summary>
    /// <param name="result">The result.</param>
    /// <returns>True when the failure is in the conflict category.</returns>
    public static bool IsConflict(Result result) => ReferenceEquals(Of(result), ResultCategories.Conflict);

    /// <summary>Says whether a result holds a "conflict" failure (FDW-9487).</summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="result">The result.</param>
    /// <returns>True when the failure is in the conflict category.</returns>
    public static bool IsConflict<T>(Result<T> result) => ReferenceEquals(Of(result), ResultCategories.Conflict);

    /// <summary>Says whether an unsuccessful result is a "conflict" failure (FDW-9487).</summary>
    /// <param name="result">The result.</param>
    /// <returns>True when the failure is in the conflict category.</returns>
    public static bool IsConflict(Unsuccessful result) => ReferenceEquals(Of(result), ResultCategories.Conflict);

    /// <summary>Reads the category of a failure: a case converts to both <see cref="Result"/> and <see cref="Unsuccessful"/>, so it has its own overload.</summary>
    /// <param name="result">The failure.</param>
    /// <returns>The category of the failure; null when it carries no categorized code.</returns>
    public static IResultCategory? Of(Failure result) => Of((Unsuccessful)result);

    /// <summary>Reads the category of a cancel, which has none: a cancel is not a failure.</summary>
    /// <param name="result">The cancel.</param>
    /// <returns><see langword="null"/>.</returns>
    public static IResultCategory? Of(Cancelled result) => Of((Unsuccessful)result);

    /// <summary>Says whether a failure is a "missing".</summary>
    /// <param name="result">The failure.</param>
    /// <returns>True when the failure is in the missing category.</returns>
    public static bool IsMissing(Failure result) => IsMissing((Unsuccessful)result);

    /// <summary>Says whether a cancel is a "missing": never, a cancel is not a failure.</summary>
    /// <param name="result">The cancel.</param>
    /// <returns><see langword="false"/>.</returns>
    public static bool IsMissing(Cancelled result) => IsMissing((Unsuccessful)result);

    /// <summary>Says whether a failure is a "forbidden".</summary>
    /// <param name="result">The failure.</param>
    /// <returns>True when the failure is in the forbidden category.</returns>
    public static bool IsForbidden(Failure result) => IsForbidden((Unsuccessful)result);

    /// <summary>Says whether a cancel is a "forbidden": never, a cancel is not a failure.</summary>
    /// <param name="result">The cancel.</param>
    /// <returns><see langword="false"/>.</returns>
    public static bool IsForbidden(Cancelled result) => IsForbidden((Unsuccessful)result);

    /// <summary>Says whether a failure is a "conflict" (FDW-9487).</summary>
    /// <param name="result">The failure.</param>
    /// <returns>True when the failure is in the conflict category.</returns>
    public static bool IsConflict(Failure result) => IsConflict((Unsuccessful)result);

    /// <summary>Says whether a cancel is a "conflict" (FDW-9487): never, a cancel is not a failure.</summary>
    /// <param name="result">The cancel.</param>
    /// <returns><see langword="false"/>.</returns>
    public static bool IsConflict(Cancelled result) => IsConflict((Unsuccessful)result);

    /// <summary>
    /// Says whether a result holds the failure that says the store ended a transaction as the victim of a deadlock: all of it was rolled back, so the same writes can be sent again.
    /// Any store's own code says it, so the caller need not know the store.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <returns>True when the failure's code, or one of its causes', is a deadlock victim's.</returns>
    public static bool IsDeadlockVictim(Result result) => result.IsFailure && HoldsVictim(result.CodeChain);

    /// <summary>
    /// Says whether a result holds the failure that says the store ended a transaction as the victim of a deadlock: all of it was rolled back, so the same writes can be sent again.
    /// Any store's own code says it, so the caller need not know the store.
    /// </summary>
    /// <typeparam name="T">The type of the result's value.</typeparam>
    /// <param name="result">The result.</param>
    /// <returns>True when the failure's code, or one of its causes', is a deadlock victim's.</returns>
    public static bool IsDeadlockVictim<T>(Result<T> result) => result.IsFailure && HoldsVictim(result.CodeChain);

    /// <summary>
    /// Says whether an unsuccessful result is the failure that says the store ended a transaction as the victim of a deadlock: all of it was rolled back, so the same writes can be sent again.
    /// Any store's own code says it, so the caller need not know the store.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <returns>True when the failure's code, or one of its causes', is a deadlock victim's.</returns>
    public static bool IsDeadlockVictim(Unsuccessful result) => result.IsFailure && HoldsVictim(result.CodeChain);

    /// <summary>
    /// Says whether a failure says that the store ended a transaction as the victim of a deadlock: all of it was rolled back, so the same writes can be sent again.
    /// Any store's own code says it, so the caller need not know the store.
    /// </summary>
    /// <param name="result">The failure.</param>
    /// <returns>True when the failure's code, or one of its causes', is a deadlock victim's.</returns>
    public static bool IsDeadlockVictim(Failure result) => HoldsVictim(result.CodeChain);

    /// <summary>Says whether a cancel is a deadlock victim: never, a cancel is not a failure.</summary>
    /// <param name="result">The cancel.</param>
    /// <returns><see langword="false"/>.</returns>
    public static bool IsDeadlockVictim(Cancelled result) => IsDeadlockVictim((Unsuccessful)result);

    private static bool HoldsVictim(IReadOnlyList<IResultCode> chain)
    {
        foreach (var code in chain)
        {
            if (code is ResultCodeBase { IsDeadlockVictim: true })
                return true;
        }

        return false;
    }

    // The result's own code first, then its chain, then its messages' numbers.
    private static IResultCategory? Category(IResultCode? code, IReadOnlyList<IResultCode> chain, IReadOnlyList<IGenericMessage> messages)
    {
        if (code is not null && code.Id >= FirstFailureNumber)
            return ResultCategories.ById(code.Id / CategoryBand);

        foreach (var chained in chain)
        {
            if (chained is not null && chained.Id >= FirstFailureNumber)
                return ResultCategories.ById(chained.Id / CategoryBand);
        }

        foreach (var message in messages)
        {
            if (FailureNumbers.Of(message) is { } number && number >= FirstFailureNumber)
                return ResultCategories.ById(number / CategoryBand);
        }

        return null;
    }
}
