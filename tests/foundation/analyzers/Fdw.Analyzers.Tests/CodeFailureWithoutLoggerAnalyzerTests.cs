using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW083 (FDW-8839): a failure made from a result code with no logger writes no log line, so the strict build refuses it
/// where <c>FDW_RequireFailureLogger</c> is true. A test per shape: no logger, logger passed, a MessageLogging message
/// used, a Chain of an inner result, the property off, and generated code skipped.
/// </summary>
public class CodeFailureWithoutLoggerAnalyzerTests
{
    private const string Stubs = @"
using System;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Microsoft.Extensions.Logging
{
    public interface ILogger { }
}

namespace Fdw.Messages
{
    public interface IGenericMessage { string Message { get; } }
}

namespace Fdw.MessageLogging
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class MessageLoggingAttribute : Attribute { }
}

namespace Fdw.Results
{
    public interface IResultCode { }
    public interface IResultDetails { }

    public interface IGenericResult
    {
        bool IsFailure { get; }
        Fdw.Messages.IGenericMessage CurrentMessage { get; }
    }

    public interface IGenericResult<T> : IGenericResult { }

    public class GenericResult : IGenericResult
    {
        public bool IsFailure => true;
        public Fdw.Messages.IGenericMessage CurrentMessage => throw new NotImplementedException();
        public static IGenericResult Failure(Fdw.Messages.IGenericMessage message) => throw new NotImplementedException();
        public static IGenericResult Failure(IResultCode code, IResultDetails details = null) => throw new NotImplementedException();
        public static IGenericResult Failure(IResultCode code, Microsoft.Extensions.Logging.ILogger logger, IResultDetails details = null) => throw new NotImplementedException();
        public static IGenericResult Chain(IResultCode code, IGenericResult inner, IResultDetails details = null) => throw new NotImplementedException();
        public static IGenericResult Chain(IResultCode code, IGenericResult inner, Microsoft.Extensions.Logging.ILogger logger, IResultDetails details = null) => throw new NotImplementedException();
    }

    public class GenericResult<T> : GenericResult, IGenericResult<T>
    {
        public new static IGenericResult<T> Failure(Fdw.Messages.IGenericMessage message) => throw new NotImplementedException();
        public new static IGenericResult<T> Failure(IResultCode code, IResultDetails details = null) => throw new NotImplementedException();
        public new static IGenericResult<T> Failure(IResultCode code, Microsoft.Extensions.Logging.ILogger logger, IResultDetails details = null) => throw new NotImplementedException();
        public new static IGenericResult<T> Chain(IResultCode code, IGenericResult inner, IResultDetails details = null) => throw new NotImplementedException();
        public new static IGenericResult<T> Chain(IResultCode code, IGenericResult inner, Microsoft.Extensions.Logging.ILogger logger, IResultDetails details = null) => throw new NotImplementedException();
    }
}

static class Log
{
    [Fdw.MessageLogging.MessageLogging]
    public static Fdw.Messages.IGenericMessage Failed(Microsoft.Extensions.Logging.ILogger logger, Fdw.Messages.IGenericMessage message) => throw new NotImplementedException();

    [Fdw.MessageLogging.MessageLogging]
    public static Fdw.Messages.IGenericMessage Started(Microsoft.Extensions.Logging.ILogger logger, string what) => throw new NotImplementedException();

    [Fdw.MessageLogging.MessageLogging]
    public static Fdw.Messages.IGenericMessage Refused(Microsoft.Extensions.Logging.ILogger logger) => throw new NotImplementedException();
}
";

    private static async Task Verify(string source, string? property)
    {
        var test = new CSharpAnalyzerTest<CodeFailureWithoutLoggerAnalyzer, DefaultVerifier>
        {
            TestCode = Stubs + source,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net90,
        };

        if (property is not null)
        {
            test.TestState.AnalyzerConfigFiles.Add((
                "/.globalconfig",
                $"is_global = true\nbuild_property.{CodeFailureWithoutLoggerAnalyzer.PropertyName} = {property}\n"));
        }

        await test.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureFromACodeWithNoLoggerIsRefused()
    {
        await Verify(@"
class Test
{
    IGenericResult Plain(IResultCode code) => {|FDW083:GenericResult.Failure(code)|};
    IGenericResult WithDetails(IResultCode code, IResultDetails details) => {|FDW083:GenericResult.Failure(code, details)|};
    IGenericResult<int> Typed(IResultCode code) => {|FDW083:GenericResult<int>.Failure(code)|};
}", "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureFromACodeWithTheLoggerPassedIsSilent()
    {
        await Verify(@"
class Test
{
    IGenericResult Plain(IResultCode code, ILogger logger) => GenericResult.Failure(code, logger);
    IGenericResult WithDetails(IResultCode code, ILogger logger, IResultDetails details) => GenericResult.Failure(code, logger, details);
    IGenericResult<int> Typed(IResultCode code, ILogger logger) => GenericResult<int>.Failure(code, logger);
}", "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureFromAMessageLoggingMessageIsNotACodeBasedFailureAndIsSilent()
    {
        await Verify(@"
class Test
{
    IGenericResult Logged(ILogger logger) => GenericResult.Failure(Log.Refused(logger));
    IGenericResult<int> Typed(ILogger logger) => GenericResult<int>.Failure(Log.Refused(logger));
}", "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureWhoseMessageTheMethodPassesToAMessageLoggingMethodIsSilent()
    {
        await Verify(@"
class Test
{
    IGenericResult Logged(IResultCode code, ILogger logger)
    {
        var failure = GenericResult.Failure(code);
        Log.Failed(logger, failure.CurrentMessage);
        return failure;
    }

    IGenericResult Assigned(IResultCode code, ILogger logger)
    {
        IGenericResult failure;
        failure = GenericResult.Failure(code);
        Log.Failed(logger, failure.CurrentMessage);
        return failure;
    }
}", "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AMessageLoggingCallAboutSomethingElseDoesNotLogTheFailureAndIsStillRefused()
    {
        await Verify(@"
class Test
{
    IGenericResult Elsewhere(IResultCode code, ILogger logger)
    {
        Log.Started(logger, ""work"");
        return {|FDW083:GenericResult.Failure(code)|};
    }

    IGenericResult OtherResult(IResultCode code, ILogger logger, IGenericResult other)
    {
        Log.Failed(logger, other.CurrentMessage);
        var failure = {|FDW083:GenericResult.Failure(code)|};
        return failure;
    }
}", "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AChainOfAnInnerResultWithNoLoggerIsRefusedAndWithTheLoggerIsSilent()
    {
        await Verify(@"
class Test
{
    IGenericResult NoLogger(IResultCode code, IGenericResult inner) => {|FDW083:GenericResult.Chain(code, inner)|};
    IGenericResult<int> TypedNoLogger(IResultCode code, IGenericResult inner, IResultDetails details) => {|FDW083:GenericResult<int>.Chain(code, inner, details)|};
    IGenericResult WithLogger(IResultCode code, IGenericResult inner, ILogger logger) => GenericResult.Chain(code, inner, logger);
    IGenericResult<int> TypedWithLogger(IResultCode code, IGenericResult inner, ILogger logger) => GenericResult<int>.Chain(code, inner, logger);
}", "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AChainWhoseInnerResultTheMethodPassesToAMessageLoggingMethodIsSilent()
    {
        await Verify(@"
class Test
{
    IGenericResult Logged(IResultCode code, IGenericResult inner, ILogger logger)
    {
        Log.Failed(logger, inner.CurrentMessage);
        return GenericResult.Chain(code, inner);
    }
}", "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AChainOfAFailureMadeInPlaceFromAMessageIsSilentButAChainOfAnotherResultIsStillRefused()
    {
        // FDW-9187: the message was made by a MessageLogging method, which wrote its line; the Chain adds a code and writes none.
        await Verify(@"
class Test
{
    IGenericResult FromAMessage(IResultCode code, Fdw.Messages.IGenericMessage why) => GenericResult.Chain(code, GenericResult.Failure(why));
    IGenericResult<int> TypedFromAMessage(IResultCode code, Fdw.Messages.IGenericMessage why) => GenericResult<int>.Chain(code, GenericResult<int>.Failure(why));
    IGenericResult FromAResult(IResultCode code, IGenericResult inner) => {|FDW083:GenericResult.Chain(code, inner)|};
}", "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AnInnerFailurePassedUpUnchangedIsNotAChainAndIsSilent()
    {
        await Verify(@"
class Test
{
    IGenericResult PassedUp(IGenericResult inner) => inner;
}", "true");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task WhereThePropertyIsFalseOrNotStatedNothingIsReported()
    {
        const string Source = @"
class Test
{
    IGenericResult Plain(IResultCode code) => GenericResult.Failure(code);
    IGenericResult Chained(IResultCode code, IGenericResult inner) => GenericResult.Chain(code, inner);
}";

        await Verify(Source, "false");
        await Verify(Source, null);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureInGeneratedCodeIsNotLookedAtEvenWhereThePropertyIsTrue()
    {
        await Verify(@"
[System.CodeDom.Compiler.GeneratedCode(""Fdw"", ""1.0"")]
class Test
{
    IGenericResult Plain(IResultCode code) => GenericResult.Failure(code);
    IGenericResult Chained(IResultCode code, IGenericResult inner) => GenericResult.Chain(code, inner);
}", "true");
    }
}
