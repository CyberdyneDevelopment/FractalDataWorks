using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Flow;

namespace Fdw.Services.Etl.Tests.Flow;

/// <summary>Tests for a component that reaches its start after the run was stopped (FDW-10590): it does not run, and its stage is not opened.</summary>
public sealed class FlowStoppedStartTests
{
    private readonly FlowExecutor _sut = new();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ALaterStageDoesNotStartWhenTheFirstStageHasFailedAndEndedBeforeItsComponentWaits()
    {
        var firstEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Why a change of context: the observer sets the value on the thread that then sets the first component's completion, and the value goes back when
        // that thread leaves the component's method. The observer itself is told before the completion is set, so its call alone would be too early.
        var ending = new AsyncLocal<bool>(change =>
        {
            if (change is { ThreadContextChanged: true, PreviousValue: true, CurrentValue: false })
            {
                firstEnded.TrySetResult();
            }
        });
        var opened = new List<int>();
        var stages = new Stages(opened.Add, stage => ending.Value = stage == 1);
        var failing = new ScriptedComponent(
            "boom", [], ["output"], (_, _) => Task.FromResult<IGenericResult>(GenericResult.Failure(new GenericMessage("no"))));

        // The executor reads the component's name on the thread that starts the components, before the component waits for the first stage.
        var later = new HeldComponent("later", () => opened.Contains(1), firstEnded.Task);

        var outcome = await _sut.Execute(Staged(failing, later), new FlowRunOptions { LinkCapacity = 2, Stages = stages }, TestContext.Current.CancellationToken);

        outcome.Result.IsFailure.ShouldBeTrue();
        outcome.Report.ShouldNotBeNull().FailedComponent.ShouldBe("boom");
        opened.ShouldBe([1]);
        later.Ran.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AComponentDoesNotRunWhenTheRunIsCancelledWhileItsStageIsOpened()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var stages = new Stages(_ => cancel.Cancel(), _ => { });
        var only = new HeldComponent("only", () => false, Task.CompletedTask);

        var outcome = await _sut.Execute(Staged(only), new FlowRunOptions { LinkCapacity = 2, Stages = stages }, cancel.Token);

        outcome.Result.IsFailure.ShouldBeTrue();
        outcome.Result.CurrentMessage.ShouldNotBeNull().ShouldContain("cancelled");
        only.Ran.ShouldBeFalse();
    }

    // Each component in a stage of its own, in order, with its output linked to nothing.
    private static FlowGraph Staged(params IFlowComponent[] components)
        => new(
            components,
            [],
            [.. components.Select(component => new FlowDroppedOutput(component.Name, "output"))],
            [.. components.Select((component, index) => new FlowStage(component.Name, index + 1))]);

    // An observer whose two calls a test writes inline; each is done when it returns.
    private sealed class Stages(Action<int> starting, Action<int> ended) : IFlowStageObserver
    {
        public Task StageStarting(int stage, CancellationToken cancellationToken = default)
        {
            starting(stage);
            return Task.CompletedTask;
        }

        public Task StageEnded(FlowStageEnd end, CancellationToken cancellationToken = default)
        {
            ended(end.Stage);
            return Task.CompletedTask;
        }
    }

    // A component whose name is given only when a task has completed, from the moment the test says so, and which notes that it ran.
    private sealed class HeldComponent(string name, Func<bool> held, Task until) : IFlowComponent
    {
        public string Name => !held() || until.Wait(TimeSpan.FromSeconds(30))
            ? name
            : throw new TimeoutException($"The component '{name}' was held for 30 seconds: the first stage did not end.");

        public IReadOnlyList<string> Inputs => [];

        public IReadOnlyList<string> Outputs => ["output"];

        public bool Ran { get; private set; }

        public Task<IGenericResult> Run(IFlowPorts ports, CancellationToken cancellationToken = default)
        {
            Ran = true;
            return Task.FromResult<IGenericResult>(GenericResult.Success());
        }
    }
}
