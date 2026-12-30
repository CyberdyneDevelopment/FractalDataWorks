using Fdw.Roslyn.Commands.Conventions.Commands;
using Fdw.Roslyn.Commands.Conventions.Translators;

namespace Fdw.Roslyn.Commands.Tests;

/// <summary>FindResultUsages reports the methods that return one of the result unions, or a task of one, and counts their returns (FDW-10072).</summary>
public sealed class FindResultUsagesTranslatorTests
{
    private const string Source = """
        using System.Threading.Tasks;
        using Fdw.Messages;
        using Fdw.Results;

        namespace Orders
        {
            public class Orders
            {
                public Result Close() => Result.Succeeded();

                public Result<int> Place(bool known, IGenericMessage refused)
                {
                    if (!known)
                    {
                        return new Result<int>(Failure.From(refused));
                    }

                    return Result<int>.Succeeded(1);
                }

                public async Task<Result<int>> Load()
                {
                    await Task.Yield();
                    return Result<int>.Succeeded(2);
                }

                public ValueTask<Result> Save() => default;

                public Unsuccessful Refuse(Unsuccessful why) => why;

                public int Count() => 3;

                public Task<int> CountLater() => Task.FromResult(3);

                public Own.Result NotOurs() => new();
            }
        }

        namespace Own
        {
            public class Result { }
        }
        """;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task TheMethodsThatReturnAResultAreFoundAndTheirReturnsCounted()
    {
        var result = await new FindResultUsagesTranslator().Translate(
            new FindResultUsagesCommand(),
            ResultTranslatorSolution.Of(Source),
            TestContext.Current.CancellationToken);

        result.HasSucceeded(out var found).ShouldBeTrue();
        found!.Data.Usages.Select(usage => usage.MethodName).ShouldBe(["Close", "Place", "Load", "Save", "Refuse"]);
        found.Data.Count.ShouldBe(5);

        var place = found.Data.Usages[1];
        place.ReturnType.ShouldBe("Result<int>");
        place.SuccessReturns.ShouldBe(1);
        place.FailureReturns.ShouldBe(1);
        place.TotalReturns.ShouldBe(2);
    }
}
