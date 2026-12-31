using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The shapes of a return that the result-code analyzer follows since FDW-5670, and the ones it deliberately does not (FDW066). A
/// shape is followed when the code fix writes the method's list from it, so each followed shape is proved by the fix writing the list,
/// and each shape left alone by the diagnostic staying with the source unchanged.
/// </summary>
public class ResultShapeFollowingTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task TaskFromResultOfAFailureIsFollowedToTheFailure()
    {
        await ResultCodeFixHarness.Verify(
            """
            using System.Threading.Tasks;
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Shapes1
            {
                public Task<Result<int>> {|FDW066:Count|}(ILogger logger) => Task.FromResult(new Result<int>(Failure.From(OrderLog.Refused(logger))));
            }
            """,
            """
            using System.Threading.Tasks;
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Shapes1
            {
                [ReturnsResultCodes(21001)]
                public Task<Result<int>> Count(ILogger logger) => Task.FromResult(new Result<int>(Failure.From(OrderLog.Refused(logger))));
            }
            """,
            ResultCodeSources.Library,
            "FDW066");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ValueTaskFromResultAndANewValueTaskAreFollowedToTheResultInside()
    {
        await ResultCodeFixHarness.Verify(
            """
            using System.Threading.Tasks;
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Shapes2
            {
                public ValueTask<Result<int>> {|FDW066:Count|}() => ValueTask.FromResult(Result<int>.Succeeded(1));

                public ValueTask<Result<int>> {|FDW066:Place|}(ILogger logger) => new ValueTask<Result<int>>(new Result<int>(Failure.From(OrderLog.Missing(logger))));
            }
            """,
            """
            using System.Threading.Tasks;
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Shapes2
            {
                [ReturnsResultCodes]
                public ValueTask<Result<int>> Count() => ValueTask.FromResult(Result<int>.Succeeded(1));

                [ReturnsResultCodes(22001)]
                public ValueTask<Result<int>> Place(ILogger logger) => new ValueTask<Result<int>>(new Result<int>(Failure.From(OrderLog.Missing(logger))));
            }
            """,
            ResultCodeSources.Library,
            "FDW066");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TaskFromResultOfSomethingNotFollowedStaysUnwritten()
    {
        await ResultCodeFixHarness.VerifyNoFix(
            """
            using System.Threading.Tasks;
            using Fdw.Results;

            public class Shapes3
            {
                public Task<Result<int>> {|FDW066:Count|}(Result<int> given) => Task.FromResult(given);
            }
            """,
            ResultCodeSources.Library,
            "FDW066");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task MessageFactoryWithAConstResultCodeIsFollowedFromAnotherAssembly()
    {
        await ResultCodeFixHarness.Verify(
            """
            using Fdw.Results;
            using Orders;

            public class Shapes4
            {
                public Result<int> {|FDW066:Place|}() => new Result<int>(Failure.From(StatedRefusal.Message("no")));
            }
            """,
            """
            using Fdw.Results;
            using Orders;

            public class Shapes4
            {
                [ReturnsResultCodes(21777)]
                public Result<int> Place() => new Result<int>(Failure.From(StatedRefusal.Message("no")));
            }
            """,
            ResultCodeSources.Library,
            "FDW066");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task MessageFactoryWithAConstResultCodeIsFollowedInTheSameAssembly()
    {
        await ResultCodeFixHarness.Verify(
            """
            using Fdw.Messages;
            using Fdw.Results;

            public static class Refusal
            {
                public const int ResultCode = 21555;

                public static IGenericMessage Message() => null;
            }

            public class Shapes5
            {
                public Result<int> {|FDW066:Place|}() => new Result<int>(Failure.From(Refusal.Message()));
            }
            """,
            """
            using Fdw.Messages;
            using Fdw.Results;

            public static class Refusal
            {
                public const int ResultCode = 21555;

                public static IGenericMessage Message() => null;
            }

            public class Shapes5
            {
                [ReturnsResultCodes(21555)]
                public Result<int> Place() => new Result<int>(Failure.From(Refusal.Message()));
            }
            """,
            null,
            "FDW066");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task MessageFactoryWhoseConstIsNotAPublicIntIsNotFollowed()
    {
        // Why FDW066 on each Message as well: a factory whose number is not a public int const makes a message with no number of its own, so it is
        // asked to declare its codes (FDW-6005). It builds its message by hand, which the reader does not follow, so the fix writes nothing.
        await ResultCodeFixHarness.VerifyNoFix(
            """
            using Fdw.Messages;
            using Fdw.Results;

            public static class HiddenCode
            {
                private const int ResultCode = 21556;

                public static IGenericMessage {|FDW066:Message|}() => GenericMessage.Create(MessageSeverity.Error, "Hidden", "HIDDEN", "Shapes", ResultCode);
            }

            public static class TextCode
            {
                public const string ResultCode = "21557";

                public static IGenericMessage {|FDW066:Message|}() => GenericMessage.Create(MessageSeverity.Error, "Text", ResultCode, "Shapes");
            }

            public class Shapes6
            {
                public Result<int> {|FDW066:Hidden|}() => new Result<int>(Failure.From(HiddenCode.Message()));

                public Result<int> {|FDW066:Text|}() => new Result<int>(Failure.From(TextCode.Message()));
            }
            """,
            null,
            "FDW066");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task MessageNumberedBelowTheFailureFloorOrWithNoNumberIsNotFollowed()
    {
        // OrderLog.Silent is EventId 3: its own number, but not a failure's. OrderLog.Plain is made by hand and states no number at all.
        await ResultCodeFixHarness.VerifyNoFix(
            """
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Shapes9
            {
                public Result<int> {|FDW066:Quiet|}(ILogger logger) => new Result<int>(Failure.From(OrderLog.Silent(logger)));

                public Result<int> {|FDW066:Plain|}(ILogger logger) => new Result<int>(Failure.From(OrderLog.Plain(logger)));
            }
            """,
            ResultCodeSources.Library,
            "FDW066");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task MessageFactoryWhoseConstIsBelowTheFailureFloorIsNotFollowed()
    {
        await ResultCodeFixHarness.VerifyNoFix(
            """
            using Fdw.Messages;
            using Fdw.Results;

            public static class Informing
            {
                public const int ResultCode = 10001;

                public static IGenericMessage Message() => null;
            }

            public class Shapes10
            {
                public Result<int> {|FDW066:Place|}() => new Result<int>(Failure.From(Informing.Message()));
            }
            """,
            null,
            "FDW066");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task MessageHeldInALocalAssignedOnceIsFollowedToTheLoggedCall()
    {
        await ResultCodeFixHarness.Verify(
            """
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Shapes7
            {
                public Result<int> {|FDW066:Place|}(ILogger logger)
                {
                    var message = OrderLog.Refused(logger);
                    return new Result<int>(Failure.From(message));
                }
            }
            """,
            """
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Shapes7
            {
                [ReturnsResultCodes(21001)]
                public Result<int> Place(ILogger logger)
                {
                    var message = OrderLog.Refused(logger);
                    return new Result<int>(Failure.From(message));
                }
            }
            """,
            ResultCodeSources.Library,
            "FDW066");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task MessageHeldInALocalAssignedTwiceOrInAParameterIsNotFollowed()
    {
        await ResultCodeFixHarness.VerifyNoFix(
            """
            using Fdw.Messages;
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Shapes8
            {
                public Result<int> {|FDW066:Twice|}(ILogger logger, bool refused)
                {
                    var message = OrderLog.Refused(logger);
                    if (!refused)
                    {
                        message = OrderLog.Missing(logger);
                    }

                    return new Result<int>(Failure.From(message));
                }

                public Result<int> {|FDW066:Given|}(IGenericMessage message) => new Result<int>(Failure.From(message));
            }
            """,
            ResultCodeSources.Library,
            "FDW066");
    }
}
