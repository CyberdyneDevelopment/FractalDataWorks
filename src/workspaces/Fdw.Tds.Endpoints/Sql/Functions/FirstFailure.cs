using System.Linq;
using Fdw.Results;

namespace Fdw.Tds.Endpoints.Sql.Functions;

/// <summary>
/// Picks the first result that did not succeed among a function's evaluated arguments, in argument order: a failure, or a cancel passed up whole (FDW-6830).
/// </summary>
public static class FirstFailure
{
    /// <summary>Answers the first result that did not succeed as the function's result.</summary>
    /// <param name="results">The arguments' results, in order; at least one did not succeed.</param>
    /// <returns>The first result that did not succeed.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<object?> Of(params Result[] results)
        => results.First(r => !r.IsSuccess).PassUp<object?>();

    /// <summary>The same for a function's two typed arguments (FDW-8212): each is read without its value, so the first failure or cancel answers.</summary>
    /// <typeparam name="T1">The first argument's type.</typeparam>
    /// <typeparam name="T2">The second argument's type.</typeparam>
    /// <param name="first">The first argument's result.</param>
    /// <param name="second">The second argument's result.</param>
    /// <returns>The first result that did not succeed.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<object?> Of<T1, T2>(Result<T1> first, Result<T2> second)
        => Of(first.WithoutValue(), second.WithoutValue());

    /// <summary>The same for a function's three typed arguments (FDW-8212).</summary>
    /// <typeparam name="T1">The first argument's type.</typeparam>
    /// <typeparam name="T2">The second argument's type.</typeparam>
    /// <typeparam name="T3">The third argument's type.</typeparam>
    /// <param name="first">The first argument's result.</param>
    /// <param name="second">The second argument's result.</param>
    /// <param name="third">The third argument's result.</param>
    /// <returns>The first result that did not succeed.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<object?> Of<T1, T2, T3>(Result<T1> first, Result<T2> second, Result<T3> third)
        => Of(first.WithoutValue(), second.WithoutValue(), third.WithoutValue());
}
