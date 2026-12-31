using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW083 (FDW-8839): a failure made from a result code with no logger writes no log line, so the strict build refuses it
/// where <c>FDW_RequireFailureLogger</c> is true. A test per shape: no logger, logger passed, a MessageLogging message
/// used, a Chain of a received result, the property off, and generated code skipped.
/// </summary>
public class CodeFailureWithoutLoggerAnalyzerTests
{
    private const string Header = """
        using Fdw.MessageLogging;
        using Fdw.Messages;
        using Fdw.Results;
        using Fdw.Results.Abstractions;
        using Microsoft.Extensions.Logging;

        public static class Log
        {
            [MessageLogging(EventId = 21001, Level = LogLevel.Error, Message = "Failed: {Reason}")]
            public static IGenericMessage Failed(ILogger logger, string reason) => null!;

            [MessageLogging(EventId = 11001, Level = LogLevel.Information, Message = "Started {What}")]
            public static IGenericMessage Started(ILogger logger, string what) => null!;

            [MessageLogging(EventId = 22001, Level = LogLevel.Error, Message = "Refused")]
            public static IGenericMessage Refused(ILogger logger) => null!;
        }

        """;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureFromACodeWithNoLoggerIsRefused()
    {
        await Verify("""
            public class Test
            {
                public Result Plain(IResultCode code) => new Result({|FDW083:Failure.From(code)|});

                public Result WithDetails(IResultCode code, IResultDetails details) => new Result({|FDW083:Failure.From(code, details)|});

                public Result<int> Typed(IResultCode code) => new Result<int>({|FDW083:Failure.From(code)|});
            }
            """, "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureFromACodeWithTheLoggerPassedIsSilent()
    {
        await Verify("""
            public class Test
            {
                public Result Plain(IResultCode code, ILogger logger) => new Result(Failure.From(code, logger));

                public Result WithDetails(IResultCode code, ILogger logger, IResultDetails details) => new Result(Failure.From(code, logger, details));

                public Result<int> Typed(IResultCode code, ILogger logger) => new Result<int>(Failure.From(code, logger));
            }
            """, "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureFromAMessageIsNotACodeBasedFailureAndIsSilent()
    {
        await Verify("""
            public class Test
            {
                public Result Logged(ILogger logger) => new Result(Failure.From(Log.Refused(logger)));

                public Result<int> Handed(IGenericMessage why) => new Result<int>(Failure.From(why));
            }
            """, "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureWhoseMessageTheMethodPassesToAMessageLoggingMethodIsSilent()
    {
        await Verify("""
            public class Test
            {
                public Result Logged(IResultCode code, ILogger logger)
                {
                    var failure = Failure.From(code);
                    Log.Failed(logger, failure.CurrentMessage);
                    return new Result(failure);
                }

                public Result Assigned(IResultCode code, ILogger logger)
                {
                    Failure failure;
                    failure = Failure.From(code);
                    Log.Failed(logger, failure.CurrentMessage);
                    return new Result(failure);
                }
            }
            """, "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AMessageLoggingCallAboutSomethingElseDoesNotLogTheFailureAndIsStillRefused()
    {
        await Verify("""
            public class Test
            {
                public Result Elsewhere(IResultCode code, ILogger logger)
                {
                    Log.Started(logger, "work");
                    return new Result({|FDW083:Failure.From(code)|});
                }

                public Result OtherResult(IResultCode code, ILogger logger, Result other)
                {
                    Log.Failed(logger, other.CurrentMessage);
                    var failure = {|FDW083:Failure.From(code)|};
                    return new Result(failure);
                }
            }
            """, "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AChainWithNoLoggerIsRefusedAndWithTheLoggerOrOnACancelIsSilent()
    {
        await Verify("""
            public class Test
            {
                public Result NoLogger(IResultCode code, Result inner) => {|FDW083:inner.Chain(code)|};

                public Result<int> TypedNoLogger(IResultCode code, Result<int> inner, IResultDetails details) => {|FDW083:inner.Chain(code, details)|};

                public Failure OnAFailure(IResultCode code, Failure inner) => {|FDW083:inner.Chain(code)|};

                public Unsuccessful OnAnUnsuccessful(IResultCode code, Unsuccessful inner) => {|FDW083:inner.Chain(code)|};

                public Result WithLogger(IResultCode code, Result inner, ILogger logger) => inner.Chain(code, logger);

                public Result<int> TypedWithLogger(IResultCode code, Result<int> inner, ILogger logger) => inner.Chain(code, logger);

                public Unsuccessful OnACancel(IResultCode code, Cancelled inner) => inner.Chain(code);
            }
            """, "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AChainWhoseInnerResultTheMethodPassesToAMessageLoggingMethodIsSilent()
    {
        await Verify("""
            public class Test
            {
                public Result Logged(IResultCode code, Result inner, ILogger logger)
                {
                    Log.Failed(logger, inner.CurrentMessage);
                    return inner.Chain(code);
                }
            }
            """, "true");
    }

    // FDW-9187: the message was made by a MessageLogging method, which wrote its line; the Chain adds a code and writes none.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AChainOfAFailureMadeInPlaceFromAMessageIsSilentButAChainOfAnotherResultIsStillRefused()
    {
        await Verify("""
            public class Test
            {
                public Result FromAMessage(IResultCode code, IGenericMessage why) => new Result(Failure.From(why).Chain(code));

                public Result FromAResult(IResultCode code, Result inner) => {|FDW083:inner.Chain(code)|};
            }
            """, "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AnInnerFailurePassedUpUnchangedIsNotAChainAndIsSilent()
    {
        await Verify("""
            public class Test
            {
                public Result PassedUp(Result inner) => inner;
            }
            """, "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task WhereThePropertyIsFalseOrNotStatedNothingIsReported()
    {
        const string Source = """
            public class Test
            {
                public Result Plain(IResultCode code) => new Result(Failure.From(code));

                public Result Chained(IResultCode code, Result inner) => inner.Chain(code);
            }
            """;

        await Verify(Source, "false");
        await Verify(Source, null);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureInGeneratedCodeIsNotLookedAtEvenWhereThePropertyIsTrue()
    {
        await Verify("""
            [System.CodeDom.Compiler.GeneratedCode("Fdw", "1.0")]
            public class Test
            {
                public Result Plain(IResultCode code) => new Result(Failure.From(code));

                public Result Chained(IResultCode code, Result inner) => inner.Chain(code);
            }
            """, "true");
    }

    // Why not the base's Verify: the rule is switched on by a build property, which a global config file states.
    private static Task Verify(string source, string? property)
    {
        var test = new CSharpAnalyzerTest<CodeFailureWithoutLoggerAnalyzer, DefaultVerifier>
        {
            TestCode = Header + source,
            ReferenceAssemblies = FdwTestReferences.Framework,
        };

        test.TestState.AdditionalReferences.AddRange(FdwTestReferences.All);
        if (property is not null)
        {
            test.TestState.AnalyzerConfigFiles.Add((
                "/.globalconfig",
                $"is_global = true\nbuild_property.{CodeFailureWithoutLoggerAnalyzer.PropertyName} = {property}\n"));
        }

        return test.RunAsync(TestContext.Current.CancellationToken);
    }
}
