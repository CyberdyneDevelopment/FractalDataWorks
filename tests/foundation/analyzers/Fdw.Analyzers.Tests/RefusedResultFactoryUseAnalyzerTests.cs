using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW069 (FDW-6062): the factory uses Fdw.Results refuses at run time are reported at compile time. A failed result (<c>Failure</c>,
/// <c>Chain</c>) built from a number below 20000; a success built from the cancelled code 10010; a cancel built from any code but 10010.
/// Only a number the rule can follow is judged: a code held in a parameter or a field is never guessed at. The rule ships disabled.
/// </summary>
public class RefusedResultFactoryUseAnalyzerTests : ResultCodeAnalyzerTestBase<RefusedResultFactoryUseAnalyzer>
{
    private const string Rule = RefusedResultFactoryUseAnalyzer.DiagnosticId;

    // Why a collection of the test's own: the rule reads a named code's number from the DeclaredTypeOptionId attributes, and these state
    // one number of each kind the rule tells apart.
    private const string Codes = """
        using Fdw.Collections.Attributes;
        using Fdw.Messages;
        using Fdw.Results;
        using Fdw.Results.Abstractions;
        using Microsoft.Extensions.Logging;
        using Orders;

        [assembly: DeclaredTypeOptionId(typeof(StopCodes), "Stopped", Id = "10010")]
        [assembly: DeclaredTypeOptionId(typeof(StopCodes), "Listed", Id = "11000")]
        [assembly: DeclaredTypeOptionId(typeof(StopCodes), "Refused", Id = "21001")]

        public abstract class CodeCollection
        {
            public static IResultCode ByName(string name) => null!;
        }

        public abstract class StopCodes : CodeCollection
        {
        }

        public static class LowRefusal
        {
            public const int ResultCode = 11500;

            public static IGenericMessage Message(string text) => null!;
        }

        """;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public void TheRuleShipsDisabledAsAnError()
    {
        var descriptor = new RefusedResultFactoryUseAnalyzer().SupportedDiagnostics.Single();

        Assert.Equal(Rule, descriptor.Id);
        Assert.False(descriptor.IsEnabledByDefault);
        Assert.Equal(DiagnosticSeverity.Error, descriptor.DefaultSeverity);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TheRuleIsSilentUntilADomainSwitchesItOn()
    {
        await VerifySwitch(Codes + """
            public class Service
            {
                public Result<int> Run(ILogger logger) => new Result<int>({|FDW069:Failure.From(OrderLog.Silent(logger))|});
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureOfAMessageNumberedBelow20000Reports()
    {
        await VerifyWithLibrary(Codes + """
            public class Service
            {
                public Result<int> Logged(ILogger logger) => new Result<int>({|FDW069:Failure.From(OrderLog.Silent(logger))|});

                public Result HandWritten() => new Result({|FDW069:Failure.From(LowRefusal.Message("no"))|});
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureOfANamedCodeNumberedBelow20000Reports()
    {
        await VerifyWithLibrary(Codes + """
            public class Service
            {
                public Result<int> Cancel() => new Result<int>({|FDW069:Failure.From(StopCodes.ByName("Stopped"))|});

                public Result Listed(ILogger logger) => new Result({|FDW069:Failure.From(StopCodes.ByName("Listed"), logger)|});
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AChainWhoseOuterCodeIsBelow20000Reports()
    {
        await VerifyWithLibrary(Codes + """
            public class Service
            {
                public Result Run(Result inner) => {|FDW069:inner.Chain(StopCodes.ByName("Listed"))|};
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ASuccessOfTheCancelledCodeReports()
    {
        await VerifyWithLibrary(Codes + """
            public class Service
            {
                public Result Run() => {|FDW069:Result.Succeeded(StopCodes.ByName("Stopped"))|};

                public Result<int> Typed() => {|FDW069:Result<int>.Succeeded(1, StopCodes.ByName("Stopped"))|};
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACancelOfAnyCodeButTheCancelledCodeReports()
    {
        await VerifyWithLibrary(Codes + """
            public class Service
            {
                public Result Listed() => {|FDW069:Cancelled.From(StopCodes.ByName("Listed"))|}.ToResult();

                public Result<int> Refused() => {|FDW069:Cancelled.From(StopCodes.ByName("Refused"))|}.ToResult<int>();
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TheUsesFdwResultsAcceptAreNotReported()
    {
        await VerifyWithLibrary(Codes + """
            public class Service
            {
                public Result<int> Failed(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));

                public Result Named() => new Result(Failure.From(StopCodes.ByName("Refused")));

                public Result Chained(Result inner) => inner.Chain(StopCodes.ByName("Refused"));

                public Result Stopped() => Cancelled.From(StopCodes.ByName("Stopped")).ToResult();

                public Result<int> StoppedByMessage(ILogger logger) => new Result<int>(Cancelled.From(OrderLog.Silent(logger)));

                public Result Listed() => Result.Succeeded(StopCodes.ByName("Listed"));

                public Result<int> Value() => Result<int>.Succeeded(1);
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACodeTheRuleCannotFollowIsNeverGuessedAt()
    {
        await VerifyWithLibrary(Codes + """
            public class Service
            {
                private readonly IResultCode _held = StopCodes.ByName("Listed");

                public Result Parameter(IResultCode code) => new Result(Failure.From(code));

                public Result Field() => Cancelled.From(_held).ToResult();

                public Result Message(IGenericMessage message) => new Result(Failure.From(message));
            }
            """, ResultCodeSources.Library, Rule);
    }

    // FDW-8864: on the 2.0 line every result is a union, and this rule must see one. This test failed before the
    // cancel helpers read IsAnyResult and the union producers.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionFailureOfAMessageNumberedBelow20000Reports()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Service
            {
                public Result<int> Logged(ILogger logger) => new Result<int>({|FDW069:Failure.From(OrderLog.Silent(logger))|});
            }
            """, ResultCodeSources.Library, Rule);
    }
}
