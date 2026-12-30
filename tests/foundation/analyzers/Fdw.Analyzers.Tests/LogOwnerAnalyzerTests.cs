using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW087 and FDW088 (FDW-9710): a Log class is generic over the class that logs through it, and its owner is a class.
/// </summary>
public sealed class LogOwnerAnalyzerTests : ResultCodeAnalyzerTestBase<LogOwnerAnalyzer>
{
    // The generator does not run here, so each Log class writes the half of its method that the generator makes.
    private const string Usings = """
        using Fdw.MessageLogging;
        using Fdw.Messages;
        using Microsoft.Extensions.Logging;

        """;

    private const string OwnedLog = """

        public static partial class StoreLog<T>
        {
            [MessageLogging(EventId = 31000, Level = LogLevel.Warning, Message = "No {name}")]
            public static partial IGenericMessage Missing(ILogger<T> logger, string name);

            public static partial IGenericMessage Missing(ILogger<T> logger, string name) => null!;
        }

        public interface IStore;
        public class Store : IStore;
        public sealed class DiskStore : Store;
        public sealed class Reader;
        """;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task ALogClassGenericOverItsOwnerIsSilent() => Run(OwnedLog);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task APlainLoggerReports() => Run("""
        public static partial class StoreLog
        {
            [MessageLogging(EventId = 31000, Level = LogLevel.Warning, Message = "No {name}")]
            public static partial IGenericMessage Missing(ILogger {|FDW087:logger|}, string name);

            public static partial IGenericMessage Missing(ILogger logger, string name) => null!;
        }
        """);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task APlainLoggerInAGenericLogClassReports() => Run("""
        public static partial class StoreLog<T>
        {
            [MessageLogging(EventId = 31000, Level = LogLevel.Warning, Message = "No {name}")]
            public static partial IGenericMessage Missing(ILogger {|FDW087:logger|}, string name);

            public static partial IGenericMessage Missing(ILogger logger, string name) => null!;
        }
        """);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public Task TheLoggerOfOneFixedClassReports() => Run("""
        public sealed class Store;

        public static partial class StoreLog
        {
            [MessageLogging(EventId = 31000, Level = LogLevel.Warning, Message = "No {name}")]
            public static partial IGenericMessage Missing(ILogger<Store> {|FDW087:logger|}, string name);

            public static partial IGenericMessage Missing(ILogger<Store> logger, string name) => null!;
        }
        """);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public Task AMethodThatIsNotALogMethodIsSilent() => Run("""
        public static class Helper
        {
            public static void Write(ILogger logger) { }
        }
        """);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task TheOwnersOwnLoggerAndADerivedClassesLoggerAreTaken() => Run(OwnedLog + """

        public static class Uses
        {
            public static void Own(ILogger<Store> logger) => StoreLog<Store>.Missing(logger, "a");
            public static void Derived(ILogger<DiskStore> logger) => StoreLog<Store>.Missing(logger, "a");
            public static void Handed<TOwner>(ILogger<TOwner> logger) => StoreLog<TOwner>.Missing(logger, "a");
        }
        """);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task AnotherClassesLoggerDoesNotCompile() => Run(OwnedLog + """

        public static class Uses
        {
            public static void Other(ILogger<Reader> logger) => StoreLog<Store>.Missing({|CS1503:logger|}, "a");
            public static void Plain(ILogger logger) => StoreLog<Store>.Missing({|CS1503:logger|}, "a");
        }
        """);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task ObjectAndAnInterfaceAsTheOwnerReport() => Run(OwnedLog + """

        public static class Uses
        {
            public static void Any(ILogger<Reader> logger) => {|FDW088:StoreLog<object>.Missing|}(logger, "a");
            public static void Contract(ILogger<Store> logger) => {|FDW088:StoreLog<IStore>.Missing|}(logger, "a");
            public static System.Func<ILogger<object>, string, IGenericMessage> Group() => {|FDW088:StoreLog<object>.Missing|};
        }
        """);

    // Both rules ship disabled until the Log classes are generic.
    private static Task Run(string source) => Verify(Usings + source, LogOwnerAnalyzer.PlainLoggerDiagnosticId, LogOwnerAnalyzer.OwnerDiagnosticId);
}
