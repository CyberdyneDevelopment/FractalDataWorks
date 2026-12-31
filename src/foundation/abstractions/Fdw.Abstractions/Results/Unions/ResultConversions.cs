namespace Fdw.Results;

/// <summary>
/// Gives a result of a base type or interface (FDW-8210), which a covariant interface would do without a call. A union
/// is a struct and has no variance.
/// </summary>
/// <remarks>
/// Why an extension with both types: a method of <c>Result&lt;T&gt;</c> cannot put a constraint on the union's own <c>T</c>. Here the compiler
/// checks the conversion, so one that does not hold is a compile error and needs no failure at run time.
/// </remarks>
public static class ResultConversions
{
    /// <summary>Gives the result as one whose value is <typeparamref name="TOther"/>.</summary>
    /// <typeparam name="T">The type the result carries.</typeparam>
    /// <typeparam name="TOther">A base type or interface of <typeparamref name="T"/>.</typeparam>
    /// <param name="result">The result.</param>
    /// <returns>A success with the same value, status, code, messages and details; a None, failure or cancel as it is.</returns>
    public static Result<TOther> As<T, TOther>(this Result<T> result)
        where T : TOther => result.Case.As<TOther>();
}
