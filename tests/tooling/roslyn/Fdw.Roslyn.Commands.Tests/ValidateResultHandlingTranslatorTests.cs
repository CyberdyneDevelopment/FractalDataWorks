using Fdw.Roslyn.Commands.Conventions.Commands;
using Fdw.Roslyn.Commands.Conventions.Translators;

namespace Fdw.Roslyn.Commands.Tests;

/// <summary>
/// ValidateResultHandling reports a call whose result union is discarded: a statement of its own, awaited or not, or assigned to <c>_</c>
/// (FDW-10072). A result that is returned, kept or passed on, and a call that answers no result, are not reported.
/// </summary>
public sealed class ValidateResultHandlingTranslatorTests
{
    private const string Source = """
        using System.Threading.Tasks;
        using Fdw.Results;

        public class Orders
        {
            public Result Close() => Result.Succeeded();

            public Task<Result<int>> Load() => Task.FromResult(Result<int>.Succeeded(1));

            public int Count() => 3;

            public async Task<Result> Run()
            {
                Close();
                await Load();
                await Load().ConfigureAwait(false);
                _ = Close();
                _ = await Load();
                Count();
                var kept = await Load();
                return kept.IsSuccess ? Close() : kept.WithoutValue();
            }
        }
        """;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ADiscardedResultIsReportedAndAKeptOneIsNot()
    {
        var result = await new ValidateResultHandlingTranslator().Translate(
            new ValidateResultHandlingCommand(), ResultTranslatorSolution.Of(Source), TestContext.Current.CancellationToken);

        result.HasSucceeded(out var found).ShouldBeTrue();
        found!.Data.Issues.ShouldAllBe(issue => issue.Severity == "Warning");
        found.Data.Issues.Select(issue => issue.Line).ShouldBe([14, 15, 16, 17, 18]);
        found.Data.Issues.Select(issue => issue.MethodName).ShouldBe(["Close", "Load", "Load", "Close", "Load"]);
    }
}
