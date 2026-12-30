using Fdw.Messages;
using Fdw.Results.Abstractions;

namespace Fdw.Results.Tests.Steps;

/// <summary>The messages and codes the scenarios of the result unions are built from (FDW-8210).</summary>
internal static class UnionParts
{
    /// <summary>Makes a message with the code TEST-{number}.</summary>
    /// <param name="number">The number.</param>
    /// <param name="text">The text.</param>
    /// <returns>The message.</returns>
    public static IGenericMessage Message(int number, string text = "It happened") =>
        GenericMessage.Create(MessageSeverity.Error, text, $"TEST-{number}", "Tests", number);

    /// <summary>Makes a result code.</summary>
    /// <param name="number">The number, which is its id.</param>
    /// <param name="code">The code's full text.</param>
    /// <param name="isSuccess">Whether its severity is a success.</param>
    /// <returns>The code.</returns>
    public static IResultCode Code(int number, string code, bool isSuccess = false)
    {
        var severity = new Mock<IResultSeverity>();
        severity.Setup(s => s.IsSuccess).Returns(isSuccess);

        var made = new Mock<IResultCode>();
        made.Setup(c => c.Severity).Returns(severity.Object);
        made.Setup(c => c.Id).Returns(number);
        made.Setup(c => c.Code).Returns(code);
        made.Setup(c => c.Domain).Returns("Tests");
        made.Setup(c => c.FormatMessage(It.IsAny<IResultDetails?>())).Returns($"The text of {code}");
        return made.Object;
    }

}
