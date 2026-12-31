using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// A caller of a member that names a message, a result-code or a name parameter in <c>[ReturnsCodesOfArgument]</c> carries what it hands there
/// (FDW-6170): a logged message by its number, a named code by its number, a constant name by the code it names in the collection the attribute
/// states. Inside the member, the named parameter adds nothing. Proved through FDW065, which reports only what the reader follows.
/// </summary>
public class ArgumentKindsReadingTests : ResultCodeAnalyzerTestBase<ReturnedCodeOutsideListAnalyzer>
{
    private const string Rule = ReturnedCodeOutsideListAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AMessageArgumentAddsItsNumber()
    {
        await VerifyWithLibrary(ArgumentKindsSources.Header + """
            public class Service
            {
                [ReturnsResultCodes(22001)]
                public Result<int> Place(ILogger logger) => {|FDW065:Refusals.Refused(KindLog.Refused(logger))|};
            }
            """, ArgumentKindsSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AMessageArgumentInsideTheListIsNotReported()
    {
        await VerifyWithLibrary(ArgumentKindsSources.Header + """
            public class Service
            {
                [ReturnsResultCodes(21001)]
                public Result<int> Place(ILogger logger) => Refusals.Refused(KindLog.Refused(logger));
            }
            """, ArgumentKindsSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACodeArgumentAddsItsNumber()
    {
        await VerifyWithLibrary(ArgumentKindsSources.Header + """
            public class Service
            {
                [ReturnsResultCodes(22001)]
                public Result<int> Place() => {|FDW065:Refusals.Coded(KindResultCodes.ByName("Refused"))|};
            }
            """, ArgumentKindsSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AConstantNameAddsTheCodeItNamesInTheStatedCollection()
    {
        await VerifyWithLibrary(ArgumentKindsSources.Header + """
            public class Service
            {
                private const string Which = "Refused";

                [ReturnsResultCodes(22001)]
                public Result<int> Literal() => {|FDW065:Refusals.Named("Refused")|};

                [ReturnsResultCodes(22001)]
                public Result<int> Constant() => {|FDW065:Refusals.Named(Which)|};

                [ReturnsResultCodes(21001)]
                public Result<int> Inside() => Refusals.Named("Refused");
            }
            """, ArgumentKindsSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ANamedParameterAddsNothingInsideItsMember()
    {
        await VerifyWithLibrary(ArgumentKindsSources.Header + """
            public static class Local
            {
                [ReturnsResultCodes]
                [ReturnsCodesOfArgument(nameof(message))]
                public static Result<int> Refused(IGenericMessage message) => new Result<int>(Failure.From(message));

                [ReturnsResultCodes]
                [ReturnsCodesOfArgument(nameof(code))]
                public static Result<int> Coded(IResultCode code) => new Result<int>(Failure.From(code));

                [ReturnsResultCodes]
                [ReturnsCodesOfArgument(nameof(code), Collection = typeof(KindResultCodes))]
                public static Result<int> Named(string code) => new Result<int>(Failure.From(KindResultCodes.ByName(code)));

                [ReturnsResultCodes]
                [ReturnsCodesOfArgument(nameof(code), Collection = typeof(KindResultCodes))]
                public static Result<int> Passed(string code) => Named(code);
            }
            """, ArgumentKindsSources.Library, Rule);
    }
}
