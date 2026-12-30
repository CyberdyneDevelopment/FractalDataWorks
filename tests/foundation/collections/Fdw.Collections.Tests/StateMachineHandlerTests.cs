using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.StateCollections;

namespace Fdw.Collections.Tests;

/// <summary>A transition handler that fails does not undo the transition, and its messages are on the transition's success (FDW-10707).</summary>
public sealed class StateMachineHandlerTests
{
    /// <summary>A state of the machine under test.</summary>
    public interface ITestState : IStateOption<ITestState>;

    private static Mock<ITestState> State(string name, params ITestState[] next)
    {
        var state = new Mock<ITestState>();
        state.Setup(s => s.Name).Returns(name);
        state.Setup(s => s.CanProgressTo).Returns(next);
        state.Setup(s => s.OnEnter(It.IsAny<IStateContext<ITestState>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        state.Setup(s => s.OnExit(It.IsAny<IStateContext<ITestState>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        return state;
    }

    private static IStateTransitionHandler<ITestState> Handler(Result answer)
    {
        var handler = new Mock<IStateTransitionHandler<ITestState>>();
        handler.Setup(h => h.Handle(It.IsAny<IStateTransition<ITestState>>(), It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        return handler.Object;
    }

    private static async Task<(Result Answer, bool Moved)> Progress(params IStateTransitionHandler<ITestState>[] handlers)
    {
        var target = State("Closed").Object;
        var context = new Mock<IStateContext<ITestState>>();
        context.Setup(c => c.CurrentState).Returns(State("Open", target).Object);
        context.Setup(c => c.CorrelationId).Returns(new Guid("aaaaaaaa-0000-0000-0000-000000000001"));
        context.Setup(c => c.TransitionHandlers).Returns(handlers);
        context.Setup(c => c.PersistState(target, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        var machine = new StateMachine<ITestState>(context.Object);

        var answer = await machine.ProgressTo(target, TestContext.Current.CancellationToken);

        return (answer, ReferenceEquals(machine.CurrentState, target));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task AHandlerThatFailsIsOnTheSuccessOfTheTransition()
    {
        var (answer, moved) = await Progress(
            Handler(Failure.From(new GenericMessage(MessageSeverity.Error, "the audit row was not written", "TEST-71000", "Test"))),
            Handler(Result.Succeeded()));

        answer.IsSuccess.ShouldBeTrue(answer.CurrentMessage);
        moved.ShouldBeTrue();
        answer.Messages.Select(message => message.Code).ShouldBe(["TEST-71000"]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ATransitionWhoseHandlersSucceedCarriesNoMessage()
    {
        var (answer, _) = await Progress(Handler(Result.Succeeded()));

        answer.IsSuccess.ShouldBeTrue(answer.CurrentMessage);
        answer.Messages.ShouldBeEmpty();
    }
}
