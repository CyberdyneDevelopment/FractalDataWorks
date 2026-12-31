namespace Fdw.Analyzers.Tests;

/// <summary>
/// The source of the assembly a result-code test calls into: a message-logging class whose messages state their result codes, two
/// service interfaces whose members declare the codes they can return, and two ResultTypes options. It is compiled as its own
/// project, so what a rule reads from it, it reads from metadata (FDW-5476).
/// </summary>
/// <remarks>
/// A code is a number whose value divided by 10000 is its band. Within a band, 0 to 999 are the canonical codes and 1000 up are a
/// package's own (RESULTCODE-CATALOG.md), and the options of Fdw.Results are the bands 2 to 15. So 160001 is a canonical code of
/// band 16, which has no band option; 161001 is a package's own code of band 16; 170001 is a canonical code of band 17, and nothing
/// handles it.
/// </remarks>
internal static class ResultCodeSources
{
    public const string Library = """
        using Fdw.MessageLogging;
        using Fdw.Messages;
        using Fdw.Results;
        using Microsoft.Extensions.Logging;

        namespace Orders
        {
            public static class OrderLog
            {
                [MessageLogging(EventId = 21001, Level = LogLevel.Error, Message = "Refused")]
                public static IGenericMessage Refused(ILogger logger) => null;

                [MessageLogging(EventId = 22001, Level = LogLevel.Error, Message = "Missing")]
                public static IGenericMessage Missing(ILogger logger) => null;

                // A number below the failure floor: the message's own number all the same, but not a failure's.
                [MessageLogging(EventId = 3, Level = LogLevel.Error, Message = "Silent")]
                public static IGenericMessage Silent(ILogger logger) => null;

                // A message made by hand, with no number stated at all.
                public static IGenericMessage Plain(ILogger logger) => GenericMessage.Create(MessageSeverity.Error, "Plain", "PLAIN", "Orders");
            }

            // A message made by hand, as the messages of Fdw.Results are: the number is a public const of the type.
            public static class StatedRefusal
            {
                public const int ResultCode = 21777;

                public static IGenericMessage Message(string text) => null;
            }

            public interface IOrderService
            {
                [ReturnsResultCodes(21001, 22001)]
                Result<int> Place(string name);

                [ReturnsResultCodes(160001)]
                Result<int> Weird();

                Result<int> Undeclared();
            }

            public interface IOwnRangeService
            {
                [ReturnsResultCodes(161001)]
                Result<int> OwnRange();

                [ReturnsResultCodes(170001)]
                Result<int> Nowhere();
            }

            // The same calls on the 2.0 line, answering a Result (FDW-8212): ResultTypes' Process takes a Result, so a dispatch is handed one.
            public interface IOrderOperations
            {
                [ReturnsResultCodes(21001, 22001)]
                Result Place(string name);

                [ReturnsResultCodes(160001)]
                Result Weird();

                // A call that answers a value (FDW-8864): the cancel rules' fixtures check it as others check IOrderService.Place.
                [ReturnsResultCodes(21001, 22001)]
                Result<int> Count(string name);

                // A value that can hold null (FDW-8864, r739): its None answers yes to HasSucceeded, so `!x.HasSucceeded(...)` is a failure or a cancel.
                [ReturnsResultCodes(21001, 22001)]
                Result<string> Label(string name);
            }

            public interface IOwnRangeOperations
            {
                [ReturnsResultCodes(161001)]
                Result OwnRange();

                [ReturnsResultCodes(170001)]
                Result Nowhere();
            }

            [ResultCodeOption(160001)]
            public sealed class CanonicalOption : ResultTypeBase
            {
                // An option states its own answer (FDW-6063); this one answers as band 9 (Internal) does, as ProbeResultType in Fdw.Results.Tests.
                public override int HttpStatus => ResultCategories.ById(9).HttpStatus;

                public override string ClientMessage => ResultCategories.ById(9).ClientMessage;

                public override string ClientAction => ResultCategories.ById(9).ClientAction;

                public override bool IsRetryable => ResultCategories.ById(9).IsRetryable;

                public CanonicalOption()
                    : base(160001, "Canonical")
                {
                }

                public override Result<T> Process<T>(Result received, ResultContext context) => received.PassUp<T>();
            }

            [ResultCodeOption(161001)]
            public sealed class OwnRangeOption : ResultTypeBase
            {
                // An option states its own answer (FDW-6063); this one answers as band 9 (Internal) does, as ProbeResultType in Fdw.Results.Tests.
                public override int HttpStatus => ResultCategories.ById(9).HttpStatus;

                public override string ClientMessage => ResultCategories.ById(9).ClientMessage;

                public override string ClientAction => ResultCategories.ById(9).ClientAction;

                public override bool IsRetryable => ResultCategories.ById(9).IsRetryable;

                public OwnRangeOption()
                    : base(161001, "OwnRange")
                {
                }

                public override Result<T> Process<T>(Result received, ResultContext context) => received.PassUp<T>();
            }
        }
        """;
}
