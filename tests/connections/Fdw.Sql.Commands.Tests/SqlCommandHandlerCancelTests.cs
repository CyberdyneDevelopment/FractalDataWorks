using Fdw.Results;
using Fdw.Sql.Commands.Abstractions;
using Fdw.Sql.Commands.Abstractions.Results;
using Fdw.Sql.Workspace;
using Microsoft.Extensions.Logging;

namespace Fdw.Sql.Commands.Tests;

/// <summary>
/// FDW-6064: a command its caller cancelled comes back from the handler as a cancelled result (CommandExecutionCancelled, 10010, Warning), not as the
/// failure it was. A cancellation the caller did not ask for is a failure of the command. Every stand-in is strict.
/// </summary>
public sealed class SqlCommandHandlerCancelTests
{
    private static SqlCommandHandler HandlerWhoseTranslatorThrows(Exception thrown)
    {
        var translator = new Mock<ISqlCommandTranslator>(MockBehavior.Strict);
        translator
            .Setup(t => t.Execute(It.IsAny<ISqlCommand>(), It.IsAny<ISqlWorkspace>(), It.IsAny<ILogger>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(thrown);
        var registry = new Mock<ISqlTranslatorRegistry>(MockBehavior.Strict);
        registry.Setup(r => r.GetTranslator(It.IsAny<Type>())).Returns(Result<ISqlCommandTranslator>.Succeeded(translator.Object));
        return new SqlCommandHandler(new Mock<ISqlWorkspace>(MockBehavior.Strict).Object, registry.Object);
    }

    private static ISqlCommand Command()
    {
        var command = new Mock<ISqlCommand>(MockBehavior.Strict);
        command.Setup(c => c.Name).Returns("Query");
        return command.Object;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACommandItsCallerCancelledComesBackCancelled()
    {
        using var caller = new CancellationTokenSource();
        await caller.CancelAsync();

        var result = await HandlerWhoseTranslatorThrows(new OperationCanceledException(caller.Token)).Execute(Command(), caller.Token);

        result.IsCancelled.ShouldBeTrue();
        result.HasSucceeded(out _).ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
        // Why the message (FDW-8212): a 2.0 cancel keeps the cancelled code as its Code, and the domain's code gives its message.
        result.Messages.ShouldHaveSingleItem().Code.ShouldBe(SqlResultCodes.CommandExecutionCancelled.Code);
        SqlResultCodes.CommandExecutionCancelled.Severity.Name.ShouldBe("Warning");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACancellationTheCallerDidNotAskForIsAFailure()
    {
        var result = await HandlerWhoseTranslatorThrows(new OperationCanceledException("gave up on its own")).Execute(Command(), TestContext.Current.CancellationToken);

        result.IsCancelled.ShouldBeFalse();
        result.HasSucceeded(out _).ShouldBeFalse();
        result.Code.ShouldBeSameAs(SqlResultCodes.CommandExecutionFailed);
    }
}
