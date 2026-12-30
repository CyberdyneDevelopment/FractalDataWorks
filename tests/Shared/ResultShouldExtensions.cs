global using Fdw.Results.Testing;

using Fdw.Results;
using Shouldly;

namespace Fdw.Results.Testing;

/// <summary>
/// A test's way to the value of a result union (FDW-8772): it asserts that the result succeeded and gives the value it holds.
/// </summary>
/// <remarks>
/// <para>
/// Why it is needed: on <c>Result&lt;T&gt;</c>, <c>Value</c> is the case held (a Success, a None, a Failure or a Cancelled), not the payload, and
/// FDW082 refuses a read of it. A 1.x test read the payload as <c>result.Value</c>, with no check before it; read on a failed result, that gave
/// null and the test failed on it. This fails the same test at the same place, and says why, with the result's message.
/// </para>
/// <para>
/// FDW082's code fix writes it for a test's Value read that no check of the result guards (<c>sut.Read().Value.ShouldBe(1)</c> becomes
/// <c>sut.Read().ShouldHaveSucceeded().ShouldBe(1)</c>). A test that expects a failure reads it with a pattern on the case, and is not written here.
/// It is compiled into every test project that references Fdw.Abstractions, where the unions are declared, and Shouldly
/// (tests/Directory.Build.props). It is internal, so a test project that references another test project sees only its own copy; a public
/// one in each was an ambiguous call (CS0121) there.
/// </para>
/// </remarks>
internal static class ResultShouldExtensions
{
    /// <summary>Asserts that <paramref name="result"/> succeeded, and gives its value.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="result">The result.</param>
    /// <returns>The value of the success; null only for a None whose type can hold null.</returns>
    public static T ShouldHaveSucceeded<T>(this Result<T> result)
    {
        result.HasSucceeded(out var value).ShouldBeTrue(result.CurrentMessage);
        return value!;
    }
}
