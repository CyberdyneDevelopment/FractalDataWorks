using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW066 reports a method that makes a message with no number of its own and declares no list (FDW-6005), as it reports a method that returns a
/// result: the fix writes the list from the codes its returns carry. A method whose message states its own number (a logged message, a static
/// method of a type with a <c>const ResultCode</c>) is not reported, and the text of a result-returning method's report is unchanged.
/// </summary>
public class MessageHelperUndeclaredTests : ResultCodeAnalyzerTestBase<UndeclaredResultCodesAnalyzer>
{
    private const string Rule = UndeclaredResultCodesAnalyzer.DiagnosticId;

    private const string Header = """
        using Fdw.MessageLogging;
        using Fdw.Messages;
        using Fdw.Results;
        using Microsoft.Extensions.Logging;
        using Orders;

        """;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACheckWithNoListIsReportedAndTold()
    {
        await VerifyMessages(
            Header + """
            public static class Checks
            {
                public static IGenericMessage {|#0:Problem|}(bool first, ILogger logger) => first ? OrderLog.Refused(logger) : null;
            }
            """,
            ResultCodeSources.Library,
            [Rule],
            new DiagnosticResult(Rule, DiagnosticSeverity.Error)
                .WithLocation(0)
                .WithMessage("Method 'Problem' makes a message with no number of its own but declares no result codes: add [ReturnsResultCodes] or [ReturnsResultCodeRange] to it"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACallerOfACheckWithNoListNamesTheCheck()
    {
        await VerifyMessages(
            Header + """
            public static class Checks
            {
                public static IGenericMessage {|#0:Problem|}(ILogger logger) => OrderLog.Refused(logger);
            }

            public class Service
            {
                public Result<int> {|#1:Place|}(ILogger logger)
                {
                    var problem = Checks.Problem(logger);
                    return new Result<int>(Failure.From(problem));
                }
            }
            """,
            ResultCodeSources.Library,
            [Rule],
            new DiagnosticResult(Rule, DiagnosticSeverity.Error)
                .WithLocation(0)
                .WithMessage("Method 'Problem' makes a message with no number of its own but declares no result codes: add [ReturnsResultCodes] or [ReturnsResultCodeRange] to it"),
            new DiagnosticResult(Rule, DiagnosticSeverity.Error)
                .WithLocation(1)
                .WithMessage(
                    "Method 'Place' returns a result but declares no result codes: add [ReturnsResultCodes] or [ReturnsResultCodeRange] to it, or to its type as the default for its members" +
                    " (the fix cannot write it: it returns Failure of the message made by Checks.Problem, which states no failure number)"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AMessageThatStatesItsOwnNumberIsNotReported()
    {
        await VerifyWithLibrary(Header + """
            public static class PlaceLog
            {
                [MessageLogging(EventId = 21002, Level = LogLevel.Error, Message = "Refused")]
                public static IGenericMessage Refused(ILogger logger) => null;

                [MessageLogging(Level = LogLevel.Error, Message = "Unnumbered")]
                public static IGenericMessage Unnumbered(ILogger logger) => null;
            }

            public static class StatedPlaceRefusal
            {
                public const int ResultCode = 21003;

                public static IGenericMessage Message(string text) => null;
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACheckWithItsOwnListIsNotReported()
    {
        await VerifyWithLibrary(Header + """
            public static class Checks
            {
                [ReturnsResultCodes(21001)]
                public static IGenericMessage Problem(bool first, ILogger logger) => first ? OrderLog.Refused(logger) : null;
            }
            """, ResultCodeSources.Library, Rule);
    }
}
