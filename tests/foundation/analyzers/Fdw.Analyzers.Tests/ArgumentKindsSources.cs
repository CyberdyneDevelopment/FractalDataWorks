namespace Fdw.Analyzers.Tests;

/// <summary>
/// The source of the assembly the argument-kind tests call into (FDW-6170): two logged messages, a collection of named result codes that
/// publishes its numbers, and three members that each return what they were handed: a message, a result code, and a name looked up in the
/// collection. Compiled as its own project, so what a rule reads from it, it reads from another assembly.
/// </summary>
internal static class ArgumentKindsSources
{
    public const string Header = """
        using Fdw.Messages;
        using Fdw.Results;
        using Fdw.Results.Abstractions;
        using Microsoft.Extensions.Logging;
        using Kinds;

        """;

    public const string Library = """
        using Fdw.Collections.Attributes;
        using Fdw.MessageLogging;
        using Fdw.Messages;
        using Fdw.Results;
        using Fdw.Results.Abstractions;
        using Microsoft.Extensions.Logging;

        [assembly: DeclaredTypeOptionId(typeof(Kinds.KindResultCodes), "Refused", Id = "21001")]
        [assembly: DeclaredTypeOptionId(typeof(Kinds.KindResultCodes), "Missing", Id = "22001")]

        namespace Kinds
        {
            public static class KindLog
            {
                [MessageLogging(EventId = 21001, Level = LogLevel.Error, Message = "Refused")]
                public static IGenericMessage Refused(ILogger logger) => null!;

                [MessageLogging(EventId = 22001, Level = LogLevel.Error, Message = "Missing")]
                public static IGenericMessage Missing(ILogger logger) => null!;
            }

            public abstract class KindCodeCollection
            {
                public static IResultCode ByName(string name) => null!;
            }

            public abstract class KindResultCodes : KindCodeCollection
            {
            }

            public static class Refusals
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
        }
        """;
}
