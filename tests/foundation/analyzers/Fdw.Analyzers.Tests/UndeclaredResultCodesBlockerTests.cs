using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW066 says what stopped it (FDW-5670): when it cannot work out the codes a method returns, its message names the shape of the
/// return it does not follow, or the method it calls that declares no list, so a plain build log is enough to count the roots of a
/// domain. The same text is the diagnostic's <c>Blocker</c> property.
/// </summary>
public class UndeclaredResultCodesBlockerTests : ResultCodeAnalyzerTestBase<UndeclaredResultCodesAnalyzer>
{
    private const string Rule = UndeclaredResultCodesAnalyzer.DiagnosticId;

    private static readonly string[] On = [Rule];

    private const string Header = """
        using Fdw.Messages;
        using Fdw.Results;
        using Microsoft.Extensions.Logging;
        using Orders;

        """;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task ANewObjectIsNamed()
    {
        await VerifyMessages(
            Header + """
            public class Blockers1
            {
                public Result {|#0:Run|}() => new Result();
            }
            """,
            ResultCodeSources.Library,
            On,
            Expected(0, "Run", "returns a new object"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task ACalleeThatDeclaresNothingIsNamedBySymbol()
    {
        await VerifyMessages(
            Header + """
            public class Blockers2
            {
                public Result<int> {|#0:Run|}(IOrderService orders) => orders.Undeclared();
            }
            """,
            ResultCodeSources.Library,
            On,
            Expected(0, "Run", "calls IOrderService.Undeclared, which declares no result codes (assembly Library)"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AnInterfaceMemberHasNoBodyToRead()
    {
        await VerifyMessages(
            Header + """
            public interface IBlockers3
            {
                Result {|#0:Run|}();
            }
            """,
            ResultCodeSources.Library,
            On,
            Expected(0, "Run", "has no body (an interface or abstract member)"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AParameterAndALocalAssignedTwiceAreNamedWithTheirNames()
    {
        await VerifyMessages(
            Header + """
            public class Blockers4
            {
                public Result<int> {|#0:Given|}(IGenericMessage message) => new Result<int>(Failure.From(message));

                public Result<int> {|#1:Twice|}(ILogger logger, bool refused)
                {
                    var message = OrderLog.Refused(logger);
                    if (!refused)
                    {
                        message = OrderLog.Missing(logger);
                    }

                    return new Result<int>(Failure.From(message));
                }
            }
            """,
            ResultCodeSources.Library,
            On,
            Expected(0, "Given", "returns Failure of the parameter 'message', whose message is not followed"),
            Expected(1, "Twice", "returns Failure of the local 'message', which is assigned 2 times (only a single assignment is followed)"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AMessageThatStatesNoResultCodeIsNamedByTheCallThatMadeIt()
    {
        await VerifyMessages(
            Header + """
            public class Blockers5
            {
                public Result<int> {|#0:Run|}(ILogger logger) => new Result<int>(Failure.From(OrderLog.Silent(logger)));
            }
            """,
            ResultCodeSources.Library,
            On,
            Expected(0, "Run", "returns Failure of the message made by OrderLog.Silent, numbered 3, which is below the failure numbers (20000 and more)"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AHandBuiltMessageWithNoNumberIsNamedLikeOneBelowTheFailureFloor()
    {
        await VerifyMessages(
            Header + """
            public class Blockers5b
            {
                public Result<int> {|#0:Run|}(ILogger logger) => new Result<int>(Failure.From(OrderLog.Plain(logger)));
            }
            """,
            ResultCodeSources.Library,
            On,
            Expected(0, "Run", "returns Failure of the message made by OrderLog.Plain, which states no failure number"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureOfAResultCodeIsNamedAsNotAMessage()
    {
        await VerifyMessages(
            Header + """
            using Fdw.Results.Abstractions;

            public class Blockers6
            {
                public Result<int> {|#0:Run|}(IResultCode code) => new Result<int>(Failure.From(code));
            }
            """,
            ResultCodeSources.Library,
            On,
            Expected(0, "Run", "returns Failure of the parameter 'code', whose code is not followed"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task EveryReasonOfAMethodIsGivenNotOnlyTheFirst()
    {
        await VerifyMessages(
            Header + """
            public class Blockers7
            {
                public Result<int> {|#0:Run|}(IOrderService orders, IGenericMessage message, bool first)
                {
                    if (first)
                    {
                        return orders.Undeclared();
                    }

                    return new Result<int>(Failure.From(message));
                }
            }
            """,
            ResultCodeSources.Library,
            On,
            Expected(0, "Run", "calls IOrderService.Undeclared, which declares no result codes (assembly Library); returns Failure of the parameter 'message', whose message is not followed"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AMethodWhoseCodesAreKnownSaysNothingOfBlockers()
    {
        await VerifyMessages(
            Header + """
            public class Blockers8
            {
                public Result<int> {|#0:Run|}(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """,
            ResultCodeSources.Library,
            On,
            new DiagnosticResult(Rule, DiagnosticSeverity.Error)
                .WithLocation(0)
                .WithMessage("Method 'Run' returns a result but declares no result codes: add [ReturnsResultCodes] or [ReturnsResultCodeRange] to it, or to its type as the default for its members"));
    }

    private static DiagnosticResult Expected(int place, string method, string blocker) =>
        new DiagnosticResult(Rule, DiagnosticSeverity.Error)
            .WithLocation(place)
            .WithMessage(
                "Method '" + method + "' returns a result but declares no result codes: add [ReturnsResultCodes] or [ReturnsResultCodeRange] to it, or to its type as the default for its members" +
                " (the fix cannot write it: it " + blocker + ")");
}
