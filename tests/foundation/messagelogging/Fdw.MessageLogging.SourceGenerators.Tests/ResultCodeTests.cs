using System.Collections.Immutable;
using System.Reflection;
using Fdw.Messages;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.MessageLogging.Generators.Tests;

/// <summary>
/// Runs the generator over a declaration and checks the result code its message carries: the result code IS the number of the
/// message, so a stated EventId is carried as it is (FDW-5688). A method that states no EventId is refused (FDW081, FDW-3474), so no number
/// is made from its name: MessageDeclarationRefusalTests holds that case.
/// </summary>
public sealed class ResultCodeTests
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void AStatedEventIdIsTheResultCodeOfTheMessageTheMethodReturns()
    {
        var run = Run("EventId = 71101, Level = LogLevel.Error, Message = \"Failed {name}\"");

        run.GeneratorDiagnostics.ShouldBeEmpty();
        run.CompileErrors.ShouldBeEmpty();
        run.Generated.ShouldContain("71101");
        var message = run.Invoke();
        message.Code.ShouldBe("SAMPLE-71101");
        message.ShouldBeAssignableTo<IResultCodedMessage>().ResultCode.ShouldBe(71101);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void AStatedEventIdIsTheResultCodeOfTheClientMessageToo()
    {
        var run = Run("EventId = 21001, Level = LogLevel.Warning, Message = \"Refused {name}\", ClientMessage = \"{name} is not allowed\"");

        run.GeneratorDiagnostics.ShouldBeEmpty();
        run.CompileErrors.ShouldBeEmpty();
        var message = run.Invoke();
        message.ShouldBeAssignableTo<IClientMessage>().ClientText.ShouldBe("x is not allowed");
        message.ShouldBeAssignableTo<IResultCodedMessage>().ResultCode.ShouldBe(21001);
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    [InlineData(1)]
    [InlineData(540)]
    [InlineData(9727)]
    [InlineData(10000)]
    [InlineData(20000)]
    [InlineData(159999)]
    [InlineData(1000000)]
    public void AStatedEventIdIsCarriedAsItIsWhateverItsBand(int eventId)
    {
        var run = Run($"EventId = {eventId}, Level = LogLevel.Error, Message = \"Failed {{name}}\"");

        run.GeneratorDiagnostics.ShouldBeEmpty();
        run.Invoke().ShouldBeAssignableTo<IResultCodedMessage>().ResultCode.ShouldBe(eventId);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void AnEventIdStatedByAConstantIsCarriedToo()
    {
        var run = Run("EventId = Sample.SampleLog.FailedId, Level = LogLevel.Error, Message = \"Failed {name}\"", "public const int FailedId = 91003;");

        run.GeneratorDiagnostics.ShouldBeEmpty();
        run.CompileErrors.ShouldBeEmpty();
        run.Invoke().ShouldBeAssignableTo<IResultCodedMessage>().ResultCode.ShouldBe(91003);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void TheAttributeStatesOneNumberOnlyItsEventId()
    {
        typeof(MessageLoggingAttribute).GetProperty("ResultCode").ShouldBeNull();
        typeof(MessageLoggingAttribute).GetProperty("EventId").ShouldNotBeNull();
    }

    private static Outcome Run(string attributeArguments, string members = "")
    {
        var source = $$"""
            using Fdw.MessageLogging;
            using Fdw.Messages;
            using Microsoft.Extensions.Logging;

            namespace Sample;

            [MessageLoggingTypeCode("SAMPLE")]
            public static partial class SampleLog
            {
                {{members}}

                [MessageLogging({{attributeArguments}})]
                public static partial IGenericMessage Failed(ILogger logger, string name);
            }
            """;

        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .ToList();
        var compilation = CSharpCompilation.Create(
            "ResultCodeSample" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create(new LoggerMessageGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);

        var generated = driver.GetRunResult().GeneratedTrees.Select(tree => tree.ToString()).SingleOrDefault();
        return new Outcome(
            generatorDiagnostics,
            output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error && !generatorDiagnostics.Contains(diagnostic)).ToImmutableArray(),
            generated is null ? string.Empty : generated,
            output);
    }

    private sealed record Outcome(
        ImmutableArray<Diagnostic> GeneratorDiagnostics,
        ImmutableArray<Diagnostic> CompileErrors,
        string Generated,
        Compilation Output)
    {
        public IGenericMessage Invoke()
        {
            using var stream = new MemoryStream();
            var emitted = Output.Emit(stream);
            emitted.Success.ShouldBeTrue(string.Join(Environment.NewLine, emitted.Diagnostics));

            var method = Assembly.Load(stream.ToArray()).GetType("Sample.SampleLog")!.GetMethod("Failed")!;
            return (IGenericMessage)method.Invoke(null, [NullLogger.Instance, "x"])!;
        }
    }
}
