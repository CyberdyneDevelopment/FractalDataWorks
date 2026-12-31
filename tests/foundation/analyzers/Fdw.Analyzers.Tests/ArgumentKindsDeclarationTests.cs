using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW068 accepts a message and a result-code parameter in <c>[ReturnsCodesOfArgument]</c>, and a string parameter only with the
/// <c>Collection</c> it is looked up in, in an attribute that names string parameters only (FDW-6170). A <c>Collection</c> that has no static
/// <c>ByName(string)</c> is refused. Compiled against the real Fdw assemblies.
/// </summary>
public class ArgumentKindsDeclarationTests : ResultCodeAnalyzerTestBase<ReturnsCodesOfArgumentAnalyzer>
{
    private const string Rule = ReturnsCodesOfArgumentAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AMessageACodeAndANameWithItsCollectionAreAccepted()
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
            }
            """, ArgumentKindsSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ANameWithNoCollectionIsRefused()
    {
        await VerifyWithLibrary(ArgumentKindsSources.Header + """
            public static class Local
            {
                [ReturnsResultCodes]
                [ReturnsCodesOfArgument({|FDW068:nameof(code)|})]
                public static Result<int> Named(string code) => new Result<int>(Failure.From(KindResultCodes.ByName(code)));
            }
            """, ArgumentKindsSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AParameterThatIsNotAStringIsRefusedBesideACollection()
    {
        await VerifyWithLibrary(ArgumentKindsSources.Header + """
            public static class Local
            {
                [ReturnsResultCodes]
                [ReturnsCodesOfArgument(nameof(code), {|FDW068:nameof(message)|}, Collection = typeof(KindResultCodes))]
                public static Result<int> Either(string code, IGenericMessage message) =>
                    message is null ? new Result<int>(Failure.From(KindResultCodes.ByName(code))) : new Result<int>(Failure.From(message));
            }
            """, ArgumentKindsSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACollectionWithNoByNameIsRefused()
    {
        await VerifyWithLibrary(ArgumentKindsSources.Header + """
            public static class Local
            {
                [ReturnsResultCodes]
                [ReturnsCodesOfArgument(nameof(code), {|FDW068:Collection = typeof(Local)|})]
                public static Result<int> Named(string code) => new Result<int>(Failure.From(KindResultCodes.ByName(code)));
            }
            """, ArgumentKindsSources.Library, Rule);
    }
}
