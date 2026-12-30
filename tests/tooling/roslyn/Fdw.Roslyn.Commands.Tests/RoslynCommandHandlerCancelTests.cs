using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Roslyn.Commands.Abstractions;
using Fdw.Roslyn.Commands.Abstractions.Results;
using Fdw.Roslyn.Commands.Tests.TestDoubles;
using Fdw.Workspace.Roslyn;
using Microsoft.CodeAnalysis;

namespace Fdw.Roslyn.Commands.Tests;

/// <summary>
/// FDW-6066: a command its caller cancelled comes back from the Roslyn handler as a cancelled result (CommandExecutionCancelled, 10010, Warning),
/// not as the failure it was (91000). A cancellation the caller did not ask for is a failure of the command (CommandExecutionFailed). Both
/// Execute paths are covered. Every stand-in is strict.
/// </summary>
public sealed class RoslynCommandHandlerCancelTests
{
    private static Mock<IRoslynWorkspace> Workspace()
    {
        var workspace = new Mock<IRoslynWorkspace>(MockBehavior.Strict);
        workspace.SetupGet(w => w.CurrentSolution).Returns(new AdhocWorkspace().CurrentSolution);
        return workspace;
    }

    private static RoslynCommandHandler GenericHandlerWhoseTranslatorThrows(Exception thrown)
    {
        var translator = new Mock<IRoslynCommandTranslator<IRoslynCommand, IRoslynCommandResult>>(MockBehavior.Strict);
        translator
            .Setup(t => t.Translate(It.IsAny<IRoslynCommand>(), It.IsAny<Solution>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(thrown);
        var registry = new Mock<ITranslatorRegistry>(MockBehavior.Strict);
        registry
            .Setup(r => r.GetTranslator<IRoslynCommand, IRoslynCommandResult>())
            .Returns(Result<IRoslynCommandTranslator<IRoslynCommand, IRoslynCommandResult>>.Succeeded(translator.Object));
        return new RoslynCommandHandler(Workspace().Object, registry.Object);
    }

    private static RoslynCommandHandler HandlerWhoseTranslatorThrows(IRoslynCommand command, Exception thrown)
    {
        var translator = new Mock<IRoslynCommandTranslator>(MockBehavior.Strict);
        translator
            .Setup(t => t.Execute(command, It.IsAny<Solution>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(thrown);
        var registry = new Mock<ITranslatorRegistry>(MockBehavior.Strict);
        registry
            .Setup(r => r.GetTranslator(command.GetType()))
            .Returns(Result<IRoslynCommandTranslator>.Succeeded(translator.Object));
        return new RoslynCommandHandler(Workspace().Object, registry.Object);
    }

    private static void ShouldBeTheCommandsCancel(Result result)
    {
        result.IsCancelled.ShouldBeTrue();
        result.IsSuccess.ShouldBeFalse();
        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
        // Why the message (FDW-8212): a 2.0 cancel keeps the cancelled code as its Code, and the domain's code gives its message.
        result.Messages.ShouldHaveSingleItem().Code.ShouldBe(RoslynResultCodes.ByName("CommandExecutionCancelled").Code);
        RoslynResultCodes.ByName("CommandExecutionCancelled").Severity.Name.ShouldBe("Warning");
    }

    private static void ShouldBeAFailureOfTheCommand(Result result)
    {
        result.IsCancelled.ShouldBeFalse();
        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldNotBeNull();
        result.Code.Name.ShouldBe("CommandExecutionFailed");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task AGenericCommandItsCallerCancelledComesBackCancelled()
    {
        using var caller = new CancellationTokenSource();
        await caller.CancelAsync();

        var result = await GenericHandlerWhoseTranslatorThrows(new OperationCanceledException(caller.Token))
            .Execute<IRoslynCommand, IRoslynCommandResult>(new FakeRoslynCommand(), caller.Token);

        ShouldBeTheCommandsCancel(result.WithoutValue());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task AGenericCommandsCancellationTheCallerDidNotAskForIsAFailure()
    {
        var result = await GenericHandlerWhoseTranslatorThrows(new OperationCanceledException("gave up on its own"))
            .Execute<IRoslynCommand, IRoslynCommandResult>(new FakeRoslynCommand(), TestContext.Current.CancellationToken);

        ShouldBeAFailureOfTheCommand(result.WithoutValue());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task ACommandItsCallerCancelledComesBackCancelled()
    {
        using var caller = new CancellationTokenSource();
        await caller.CancelAsync();
        var command = new FakeRoslynCommand();

        var result = await HandlerWhoseTranslatorThrows(command, new OperationCanceledException(caller.Token)).Execute(command, caller.Token);

        ShouldBeTheCommandsCancel(result.WithoutValue());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task ACommandsCancellationTheCallerDidNotAskForIsAFailure()
    {
        var command = new FakeRoslynCommand();

        var result = await HandlerWhoseTranslatorThrows(command, new OperationCanceledException("gave up on its own"))
            .Execute(command, TestContext.Current.CancellationToken);

        ShouldBeAFailureOfTheCommand(result.WithoutValue());
    }
}
