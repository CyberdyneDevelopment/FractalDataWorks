using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Fdw.LogOwners.Tests;

/// <summary>
/// The rewrite that gives each Log class its owner (FDW-9710), over projects that compile: which type each logger gets, which owner each call writes, that the
/// result compiles, and what is listed for a person.
/// </summary>
public sealed class LogOwnerRunTests : IDisposable
{
    private const string Usings = """
        using System;
        using Fdw.MessageLogging;
        using Fdw.Messages;
        using Microsoft.Extensions.Logging;
        using Microsoft.Extensions.Logging.Abstractions;

        """;

    private const string Log = Usings + """
        /// <summary>The messages of the store.</summary>
        public static class StoreLog
        {
            public const int MissingId = 31000;

            /// <summary>Nothing has the name.</summary>
            /// <param name="logger">The logger.</param>
            /// <param name="name">The name.</param>
            [MessageLogging(EventId = MissingId, Level = LogLevel.Warning, Message = "No {name}")]
            public static IGenericMessage Missing(ILogger logger, string name) => null!;
        }
        """;

    // What a package declares that was converted before: its Log class, a base class, a class and a method, each with an owner for its logger.
    private const string Package = Usings + """
        public static class DiskLog<T>
        {
            [MessageLogging(EventId = 31001, Level = LogLevel.Warning, Message = "Full {name}")]
            public static IGenericMessage Full(ILogger<T> logger, string name) => null!;
        }

        public abstract class DiskBase(ILogger<DiskBase> logger)
        {
            protected ILogger<DiskBase> Logger { get; } = logger;
        }

        public sealed class Disk(ILogger<Disk> logger)
        {
            public ILogger<Disk> Logger { get; } = logger;
        }

        public static class Disks
        {
            public static void Open<TOwner>(ILogger<TOwner> logger, string name) => DiskLog<TOwner>.Full(logger, name);
        }
        """;

    private readonly AdhocWorkspace _workspace = new();
    private readonly List<MetadataReference> _packages = [];

    public void Dispose() => _workspace.Dispose();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task TheLogClassTakesATypeParameterAndDocumentsIt()
    {
        var (_, text) = await Rewrite(Log);

        Assert.Contains("public static class StoreLog<T>", text, StringComparison.Ordinal);
        Assert.Contains("Missing(ILogger<T> logger, string name)", text, StringComparison.Ordinal);
        Assert.Contains("/// <typeparam name=\"T\">The class that logs.</typeparam>", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AClassThatHoldsAPlainLoggerOwnsItAndWritesItself()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public sealed class Store
            {
                private readonly ILogger _logger;

                public Store(ILogger? logger) => _logger = logger ?? NullLogger.Instance;

                public IGenericMessage Read() => StoreLog.Missing(_logger, "a");
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("private readonly ILogger<Store> _logger;", text, StringComparison.Ordinal);
        Assert.Contains("public Store(ILogger<Store>? logger) => _logger = logger ?? NullLogger<Store>.Instance;", text, StringComparison.Ordinal);
        Assert.Contains("StoreLog<Store>.Missing(_logger, \"a\")", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ABaseClassOwnsTheLoggerItsDerivedClassesHandIt()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public abstract class StoreBase(ILogger logger)
            {
                protected ILogger Logger { get; } = logger;
            }

            public sealed class DiskStore(ILogger<DiskStore> logger) : StoreBase(logger)
            {
                public IGenericMessage Read() => StoreLog.Missing(Logger, "a");
            }

            public sealed class MemoryStore(ILogger<MemoryStore> logger) : StoreBase(logger);
            """);

        Assert.Empty(result.Left);
        Assert.Contains("class StoreBase(ILogger<StoreBase> logger)", text, StringComparison.Ordinal);
        Assert.Contains("protected ILogger<StoreBase> Logger", text, StringComparison.Ordinal);
        Assert.Contains("StoreLog<StoreBase>.Missing(Logger, \"a\")", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AnObjectItsBuilderHandsALoggerKeepsTheBuildersCategory()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public sealed class Store(ILogger<Store> logger)
            {
                public IGenericMessage Read() => new Reader(logger).Read();
            }

            internal sealed class Reader(ILogger logger)
            {
                public IGenericMessage Read() => StoreLog.Missing(logger, "a");
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("class Reader(ILogger<Store> logger)", text, StringComparison.Ordinal);
        Assert.Contains("StoreLog<Store>.Missing(logger, \"a\")", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AStaticHelperWithCallersOfDifferentClassesTakesTheOwnerFromItsArgument()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            internal static class Names
            {
                /// <summary>Refuses a name.</summary>
                /// <param name="logger">The logger.</param>
                internal static IGenericMessage Refuse(ILogger logger) => StoreLog.Missing(logger, "a");
            }

            public sealed class Store(ILogger<Store> logger)
            {
                public IGenericMessage Read() => Names.Refuse(logger);
            }

            public sealed class Reader(ILogger<Reader> logger)
            {
                public IGenericMessage Read() => Names.Refuse(logger);
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("Refuse<TOwner>(ILogger<TOwner> logger) => StoreLog<TOwner>.Missing(logger, \"a\")", text, StringComparison.Ordinal);
        Assert.Contains("/// <typeparam name=\"TOwner\">The class whose logger is passed.</typeparam>", text, StringComparison.Ordinal);
        Assert.Contains("Names.Refuse(logger);", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task APrivateHelperOfOneClassTakesThatClassesLogger()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public sealed class Store(ILogger<Store> logger)
            {
                public IGenericMessage Read() => Refuse(logger);

                private static IGenericMessage Refuse(ILogger log) => StoreLog.Missing(log, "a");
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("Refuse(ILogger<Store> log) => StoreLog<Store>.Missing(log, \"a\")", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AnInterfacesMethodKeepsAPlainLoggerAndEachClassThatImplementsItLogsAsItself()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public interface IStep
            {
                IGenericMessage Go(ILogger logger);
            }

            public sealed class First : IStep
            {
                public IGenericMessage Go(ILogger logger) => StoreLog.Missing(logger, "a");
            }

            public sealed class Store(ILogger<Store> logger)
            {
                public IGenericMessage Read(IStep step) => step.Go(logger);
            }

            public sealed class Reader(ILogger<Reader> logger)
            {
                public IGenericMessage Read(IStep step) => step.Go(logger);
            }
            """);

        Assert.Empty(result.Left);
        Assert.Equal(2, text.Split("IGenericMessage Go(ILogger logger)").Length - 1);
        Assert.Contains("StoreLog<First>.Missing(logger.ForOwner<First>(), \"a\")", text, StringComparison.Ordinal);
        Assert.Equal(2, text.Split("step.Go(logger);").Length - 1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AnOverriddenMethodKeepsAPlainLogger()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public abstract class StepBase
            {
                public abstract IGenericMessage Go(ILogger logger);
            }

            public sealed class First : StepBase
            {
                public override IGenericMessage Go(ILogger logger) => StoreLog.Missing(logger, "a");
            }

            public sealed class Store(ILogger<Store> logger)
            {
                public IGenericMessage Read(StepBase step) => step.Go(logger);
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("public abstract IGenericMessage Go(ILogger logger);", text, StringComparison.Ordinal);
        Assert.Contains("override IGenericMessage Go(ILogger logger) => StoreLog<First>.Missing(logger.ForOwner<First>(), \"a\")", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ClassesOfOneGenericBaseWithDifferentTypesShareNoOwner()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public abstract class EndpointBase<TRequest>;

            internal static class Names
            {
                internal static IGenericMessage Refuse(ILogger logger) => StoreLog.Missing(logger, "a");
            }

            public sealed class Store(ILogger<Store> logger) : EndpointBase<int>
            {
                public IGenericMessage Read() => Names.Refuse(logger);
            }

            public sealed class Reader(ILogger<Reader> logger) : EndpointBase<string>
            {
                public IGenericMessage Read() => Names.Refuse(logger);
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("Refuse<TOwner>(ILogger<TOwner> logger)", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AStaticClassLogsAsTheClassWhoseLoggerItReads()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public interface IRun
            {
                ILogger Logger { get; }
            }

            public sealed class Run(ILogger logger) : IRun
            {
                public ILogger Logger { get; } = logger;
            }

            internal static class Names
            {
                internal static IGenericMessage Refuse(Run run) => StoreLog.Missing(run.Logger, "a");
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("StoreLog<Run>.Missing(run.Logger.ForOwner<Run>(), \"a\")", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ANullLoggerInAStaticHelperHasTheOwnerTheHelperIsGiven()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            internal static class Names
            {
                internal static IGenericMessage Refuse(ILogger logger) => StoreLog.Missing(logger, "a");

                internal static IGenericMessage Quiet(ILogger logger, bool isKnown) =>
                    isKnown ? StoreLog.Missing(NullLogger.Instance, "b") : Refuse(isKnown ? logger : NullLogger.Instance);
            }

            public sealed class Store(ILogger<Store> logger)
            {
                public IGenericMessage Read() => Names.Quiet(logger, true);
            }

            public sealed class Reader(ILogger<Reader> logger)
            {
                public IGenericMessage Read() => Names.Quiet(logger, true);
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("StoreLog<TOwner>.Missing(NullLogger<TOwner>.Instance, \"b\")", text, StringComparison.Ordinal);
        Assert.Contains("Refuse(isKnown ? logger : NullLogger<TOwner>.Instance)", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ALoggerOfATestsOwnIsHandedOver()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public sealed class Lines : ILogger
            {
                public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

                public bool IsEnabled(LogLevel logLevel) => true;

                public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                {
                }
            }

            public sealed class StoreTests
            {
                public IGenericMessage Read()
                {
                    var lines = new Lines();
                    return StoreLog.Missing(lines, "a");
                }
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("StoreLog<StoreTests>.Missing(lines.ForOwner<StoreTests>(), \"a\")", text, StringComparison.Ordinal);
    }

    // Moq reads the matcher of an expression: a call after it is one it refuses when the test runs.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AnArgumentMatcherTakesTheOwnerInItsOwnTypeArgument()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public static class It
            {
                public static T IsAny<T>() => default!;
            }

            public sealed class Store
            {
                public IGenericMessage Read(ILogger logger) => StoreLog.Missing(logger, "a");
            }

            public sealed class StoreTests
            {
                public System.Linq.Expressions.Expression<Func<Store, IGenericMessage>> Setup() => store => store.Read(It.IsAny<ILogger>());
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("store.Read(It.IsAny<ILogger<Store>>())", text, StringComparison.Ordinal);
        Assert.DoesNotContain("IsAny<ILogger>", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Tool")]
    public async Task AHelperOfAnotherProjectIsFollowedToo()
    {
        var (result, text) = await Rewrite(
            Log + """

            public static class Names
            {
                public static IGenericMessage Refuse(ILogger logger) => StoreLog.Missing(logger, "a");
            }
            """,
            Usings + """
            public sealed class Store(ILogger<Store> logger)
            {
                public IGenericMessage Read() => Names.Refuse(logger);
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("Refuse<TOwner>(ILogger<TOwner> logger)", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Tool")]
    public async Task AConstantOfALogClassIsReadThroughTheClassThatReadsIt()
    {
        var (_, text) = await Rewrite(Log, """
            public sealed class Store
            {
                public int Id => StoreLog.MissingId;
            }
            """);

        Assert.Contains("StoreLog<Store>.MissingId", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ALoggerWithACategoryInTextIsListedAndLeft()
    {
        var (_, result) = await Run(Log, Usings + """
            public static class Start
            {
                public static IGenericMessage Go(ILoggerFactory factory)
                {
                    ILogger logger = factory.CreateLogger("Start");
                    return StoreLog.Missing(logger, "a");
                }
            }
            """);

        Assert.Contains(result.Left, line => line.Contains("factory.CreateLogger(\"Start\")", StringComparison.Ordinal));
        Assert.Contains(result.Left, line => line.Contains("StoreLog: its logger has no owner", StringComparison.Ordinal));
        Assert.NotEmpty(result.Errors);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ALoggerThatReachesNoLogClassStaysPlain()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public static class Answers
            {
                public static void Note(ILogger logger) => logger.LogInformation("a");
            }

            public sealed class Store(ILogger logger)
            {
                public void Read() => Answers.Note(logger);
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("public static void Note(ILogger logger)", text, StringComparison.Ordinal);
        Assert.Contains("class Store(ILogger logger)", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AnObjectThatUnrelatedClassesBuildLogsAsItselfAndIsHandedTheirLogger()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public sealed class Reader(ILogger? logger)
            {
                private readonly ILogger _logger = logger ?? NullLogger.Instance;

                public IGenericMessage Read() => StoreLog.Missing(_logger, "a");
            }

            public sealed class Store(ILogger<Store> logger)
            {
                public IGenericMessage Read() => new Reader(logger).Read();
            }

            public sealed class Shelf(ILogger<Shelf>? logger)
            {
                public IGenericMessage Read() => new Reader(logger).Read();
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("class Reader(ILogger<Reader>? logger)", text, StringComparison.Ordinal);
        Assert.Contains("new Reader(logger.ForOwner<Reader>()).Read()", text, StringComparison.Ordinal);
        Assert.Contains("new Reader(logger?.ForOwner<Reader>()).Read()", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AnInterfacesLoggerStaysPlainAndTheClassThatLogsWithItOwnsTheLine()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public interface IContext
            {
                ILogger Logger { get; }
            }

            public sealed class First(ILogger<First> logger) : IContext
            {
                public ILogger Logger { get; } = logger;
            }

            public sealed class Second(ILogger<Second> logger) : IContext
            {
                public ILogger Logger { get; } = logger;
            }

            public sealed class Step
            {
                public IGenericMessage Go(IContext context) => StoreLog.Missing(context.Logger, "a");
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("StoreLog<Step>.Missing(context.Logger.ForOwner<Step>(), \"a\")", text, StringComparison.Ordinal);
        Assert.Equal(3, text.Split("ILogger Logger { get; }").Length - 1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ACallThatWritesTypeArgumentsOrPassesNoLoggerWritesTheOwnerToo()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public static class Answers
            {
                public static T? Of<T>(ILogger logger)
                {
                    StoreLog.Missing(logger, "a");
                    return default;
                }

                public static void Note(string name, ILogger? logger = null) => StoreLog.Missing(logger ?? NullLogger.Instance, name);
            }

            public sealed class Store(ILogger<Store> logger)
            {
                public int Read()
                {
                    Answers.Note("a");
                    Answers.Note("b", null);
                    Answers.Note("c", NullLogger.Instance);
                    return Answers.Of<int>(logger);
                }
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("StoreLog<TOwner>.Missing(logger ?? NullLogger<TOwner>.Instance, name)", text, StringComparison.Ordinal);
        Assert.Contains("Answers.Note<Store>(\"a\")", text, StringComparison.Ordinal);
        Assert.Contains("Answers.Note<Store>(\"b\", null)", text, StringComparison.Ordinal);
        Assert.Contains("Answers.Note(\"c\", NullLogger<Store>.Instance)", text, StringComparison.Ordinal);
        Assert.Contains("Answers.Of<int, Store>(logger)", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ALogMethodPassedAsADelegateHasTheOwnerTheDelegateIsCalledWith()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public sealed class Requirement(Func<ILogger<Requirement>, string, IGenericMessage> message)
            {
                public IGenericMessage Check(ILogger<Requirement> logger) => message(logger, "a");
            }

            public sealed class Store
            {
                public Requirement Needs() => new(StoreLog.Missing);
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("new(StoreLog<Requirement>.Missing)", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ALoggerFactoryKeepsTheTypeItsInterfaceDeclares()
    {
        var (result, text) = await Rewrite(Log, Usings + """
            public sealed class Factory(ILogger logger) : ILoggerFactory
            {
                public ILogger CreateLogger(string categoryName) => logger;

                public void AddProvider(ILoggerProvider provider) => StoreLog.Missing(CreateLogger("a"), "a");

                public void Dispose()
                {
                }
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("public ILogger CreateLogger(string categoryName)", text, StringComparison.Ordinal);
        Assert.Contains("StoreLog<Factory>.Missing(CreateLogger(\"a\").ForOwner<Factory>(), \"a\")", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ACallOfAPackagesLogClassWritesItsOwner()
    {
        Restore(Package);

        var (result, text) = await Rewrite(Usings + """
            public sealed class Store(ILogger? logger)
            {
                private readonly ILogger _logger = logger ?? NullLogger.Instance;

                public IGenericMessage Read() => DiskLog.Full(_logger, "a");
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("private readonly ILogger<Store> _logger = logger ?? NullLogger<Store>.Instance;", text, StringComparison.Ordinal);
        Assert.Contains("DiskLog<Store>.Full(_logger, \"a\")", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AClassThatDerivesFromAPackagesClassHandsItItsOwnLogger()
    {
        Restore(Package);

        var (result, text) = await Rewrite(Usings + """
            public sealed class Store(ILogger? logger) : DiskBase(logger ?? NullLogger.Instance);

            public sealed class OldStore : DiskBase
            {
                public OldStore(ILogger logger)
                    : base(logger)
                {
                }
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("class Store(ILogger<Store>? logger) : DiskBase(logger ?? NullLogger<Store>.Instance);", text, StringComparison.Ordinal);
        Assert.Contains("public OldStore(ILogger<OldStore> logger)", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ALoggerPassedToAPackagesClassIsHandedOverToIt()
    {
        Restore(Package);

        var (result, text) = await Rewrite(Usings + """
            public sealed class Store(ILogger logger, ILogger<Store> own)
            {
                public Disk First() => new Disk(logger);

                public Disk Second() => new(own);

                public Disk Third() => new(NullLogger.Instance);
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("new Disk(logger.ForOwner<Disk>())", text, StringComparison.Ordinal);
        Assert.Contains("new(own.ForOwner<Disk>())", text, StringComparison.Ordinal);
        Assert.Contains("new(NullLogger<Disk>.Instance)", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task APackagesMethodIsGivenTheClassThatCallsIt()
    {
        Restore(Package);

        var (result, text) = await Rewrite(Usings + """
            public interface IStep
            {
                void Run(ILogger logger);
            }

            public sealed class Step(ILogger held) : IStep
            {
                public void Run(ILogger logger) => Disks.Open(logger, "a");

                public void RunOwn() => Disks.Open(held, "a");
            }
            """);

        Assert.Empty(result.Left);
        Assert.Contains("Disks.Open(logger.ForOwner<Step>(), \"a\")", text, StringComparison.Ordinal);
        Assert.Contains("class Step(ILogger<Step> held) : IStep", text, StringComparison.Ordinal);
        Assert.Contains("Disks.Open(held, \"a\")", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ASecondRunChangesNothing()
    {
        var (result, _) = await Rewrite(Log, Usings + """
            public sealed class Store(ILogger logger)
            {
                public IGenericMessage Read() => StoreLog.Missing(logger, "a");
            }
            """);

        var again = await LogOwnerRun.Run(result.Solution, _ => { }, TestContext.Current.CancellationToken);

        Assert.Equal((0, 0), (again.Loggers, again.Calls));
    }

    private static List<MetadataReference> Platform() =>
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path))];

    // Compiles a package and gives it to each project of the test.
    private void Restore(string package)
    {
        using var image = new MemoryStream();
        var made = CSharpCompilation.Create(
            "Package",
            [CSharpSyntaxTree.ParseText(package, new CSharpParseOptions(LanguageVersion.Preview), cancellationToken: TestContext.Current.CancellationToken)],
            Platform(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable)).Emit(image, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(made.Success, string.Join("\n", made.Diagnostics));
        _packages.Add(MetadataReference.CreateFromImage(image.ToArray()));
    }

    // Runs the rewrite and checks that what it made compiles.
    private async Task<(LogOwnerResult Result, string Text)> Rewrite(params string[] projects)
    {
        var (text, result) = await Run(projects);
        Assert.Empty(result.Errors);
        return (result, text);
    }

    private async Task<(string Text, LogOwnerResult Result)> Run(params string[] projects)
    {
        List<MetadataReference> references = [.. Platform(), .. _packages];
        var earlier = new List<ProjectId>();
        foreach (var text in projects)
        {
            var name = "Project" + earlier.Count;
            var id = ProjectId.CreateNewId(name);
            _workspace.AddProject(ProjectInfo.Create(
                id,
                VersionStamp.Create(),
                name,
                name,
                LanguageNames.CSharp,
                compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable),
                parseOptions: new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Parse),
                metadataReferences: references,
                projectReferences: earlier.Select(other => new ProjectReference(other)).ToList()));
            _workspace.AddDocument(DocumentInfo.Create(
                DocumentId.CreateNewId(id),
                name + ".cs",
                filePath: "/" + name + ".cs",
                loader: TextLoader.From(TextAndVersion.Create(Microsoft.CodeAnalysis.Text.SourceText.From(text), VersionStamp.Create()))));
            earlier.Add(id);
        }

        var result = await LogOwnerRun.Run(_workspace.CurrentSolution, _ => { }, TestContext.Current.CancellationToken);
        var texts = new List<string>();
        foreach (var document in result.Solution.Projects.SelectMany(project => project.Documents))
        {
            texts.Add((await document.GetTextAsync(TestContext.Current.CancellationToken)).ToString());
        }

        return (string.Join("\n", texts), result);
    }
}
