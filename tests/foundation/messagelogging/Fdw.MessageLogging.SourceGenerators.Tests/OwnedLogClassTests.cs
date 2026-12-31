using System.Reflection;
using Fdw.Messages;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace Fdw.MessageLogging.Generators.Tests;

/// <summary>
/// A Log class that is generic over the class that logs through it (FDW-9710): the generator writes its methods, the compiler refuses another
/// class's logger, and the line it writes keeps its event id, level, text, result code and category.
/// </summary>
public sealed class OwnedLogClassTests
{
    private const string Source = """
        using Fdw.MessageLogging;
        using Fdw.Messages;
        using Microsoft.Extensions.Logging;

        namespace Sample;

        [MessageLoggingTypeCode("SAMPLE")]
        public static partial class StoreLog<T>
        {
            [MessageLogging(EventId = 31000, Level = LogLevel.Warning, Message = "No {name}")]
            public static partial IGenericMessage Missing(ILogger<T> logger, string name);
        }

        public class Store(ILogger<Store> logger)
        {
            public IGenericMessage Read() => StoreLog<Store>.Missing(logger, "x");
        }

        public sealed class DiskStore(ILogger<DiskStore> logger) : Store(logger);

        public sealed class Reader(ILogger<Reader> logger)
        {
            public IGenericMessage Read() => StoreLog<Reader>.Missing(logger, "x");
        }
        """;

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    [InlineData("Sample.Store")]
    [InlineData("Sample.DiskStore")]
    [InlineData("Sample.Reader")]
    public void TheLineKeepsItsEventIdLevelTextResultCodeAndCategory(string owner)
    {
        var run = GeneratorHarness.Run(Source);
        run.Diagnostics.ShouldBeEmpty();

        using var stream = new MemoryStream();
        var emitted = run.Compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        emitted.Success.ShouldBeTrue(string.Join(Environment.NewLine, emitted.Diagnostics));
        var type = Assembly.Load(stream.ToArray()).GetType(owner, throwOnError: true)!;

        using var factory = new RecordingLoggerFactory();
        var logger = Activator.CreateInstance(typeof(Logger<>).MakeGenericType(type), factory);
        var message = type.GetMethod("Read")!.Invoke(Activator.CreateInstance(type, logger), null);

        message.ShouldBeAssignableTo<IResultCodedMessage>().ShouldNotBeNull().ResultCode.ShouldBe(31000);
        message.ShouldBeAssignableTo<IGenericMessage>().ShouldNotBeNull().Code.ShouldBe("SAMPLE-31000");
        factory.Lines.AsEnumerable().ShouldBe([new RecordedLine(owner, 31000, LogLevel.Warning, "No x")]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void AnotherClassesLoggerDoesNotCompile()
    {
        var run = GeneratorHarness.Run(Source + """

            public sealed class Wrong(ILogger<Wrong> logger)
            {
                public IGenericMessage Read() => StoreLog<Store>.Missing(logger, "x");
            }
            """);

        run.Diagnostics.ShouldBeEmpty();
        run.Compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(diagnostic => diagnostic.Id)
            .ShouldBe(["CS1503"]);
    }
}
