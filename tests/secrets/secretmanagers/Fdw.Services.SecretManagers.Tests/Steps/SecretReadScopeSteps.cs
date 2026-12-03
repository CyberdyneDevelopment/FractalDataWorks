using System.Collections.Concurrent;
using Reqnroll;

namespace Fdw.Services.SecretManagers.Tests.Steps;

/// <summary>The steps of SecretReadScope.feature (FDW-8574).</summary>
/// <remarks>The mark flows with asynchronous work, so each When does its whole read in one method and keeps only what it saw.</remarks>
[Binding]
internal sealed class SecretReadScopeSteps
{
    private readonly ConcurrentDictionary<string, Guid> _ids = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _inner = new(StringComparer.Ordinal);
    private int? _refusedAt;
    private bool _reachedEnd;
    private bool[] _mayGoOn = [];
    private bool _markRemains;

    [When("a secret is read through the secret managers {string}")]
    public async Task ReadThrough(string chain) => await Read(chain.Split(", "), 0);

    [When("a read of the secret manager {string} succeeds, and it is read again")]
    public async Task ReadSucceedsThenAgain(string name) => await ReadTwice(name, () => Task.CompletedTask);

    [When("a read of the secret manager {string} throws, and it is read again")]
    public async Task ReadThrowsThenAgain(string name) => await ReadTwice(name, () => throw new InvalidOperationException("The read failed."));

    [When("a read of the secret manager {string} is cancelled, and it is read again")]
    public async Task ReadIsCancelledThenAgain(string name) => await ReadTwice(name, () => throw new OperationCanceledException());

    [When("the secret manager {string} is read twice side by side")]
    public async Task ReadSideBySide(string name)
    {
        // Why each waits for the other: neither read ends before both have entered, so they really overlap.
        TaskCompletionSource[] entered = [new(TaskCreationOptions.RunContinuationsAsynchronously), new(TaskCreationOptions.RunContinuationsAsynchronously)];
        async Task<bool> ReadOnce(int self)
        {
            await Task.Yield();
            var mayGoOn = SecretReadScope.TryEnter(Id(name), out var scope);
            using (scope)
            {
                entered[self].SetResult();
                await entered[1 - self].Task.WaitAsync(TimeSpan.FromSeconds(30));
                return mayGoOn;
            }
        }

        _mayGoOn = await Task.WhenAll(ReadOnce(0), ReadOnce(1));
    }

    [When("the secret manager {string} reads {string} and {string} side by side")]
    public async Task ReadsSideBySideInside(string name, string first, string second)
    {
        SecretReadScope.TryEnter(Id(name), out var scope).ShouldBeTrue();
        using (scope)
            await Task.WhenAll(Inner(first), Inner(second));
    }

    [When("a scope of the secret manager {string} is disposed again after {string} was entered again")]
    public void DisposedAgain(string name, string again)
    {
        SecretReadScope.TryEnter(Id(name), out var first).ShouldBeTrue();
        first.Dispose();
        SecretReadScope.TryEnter(Id(again), out var second).ShouldBeTrue();
        using (second)
        {
            first.Dispose();
            _markRemains = !SecretReadScope.TryEnter(Id(again), out _);
        }
    }

    [Then("the read is refused at number {int}")]
    public void RefusedAt(int number)
    {
        _refusedAt.ShouldBe(number);
        _reachedEnd.ShouldBeFalse();
    }

    [Then("the read goes to the end")]
    public void ReachedEnd()
    {
        _refusedAt.ShouldBeNull();
        _reachedEnd.ShouldBeTrue();
    }

    [Then("both reads of it may go on")]
    public void BothMayGoOn() => _mayGoOn.ShouldBe([true, true]);

    [Then("only the read of {string} is refused")]
    public void OnlyRefused(string name)
    {
        _inner.Count.ShouldBe(2);
        _inner.Where(read => !read.Value).Select(read => read.Key).ShouldBe([name]);
    }

    [Then("{string} is still marked as being read")]
    public void StillMarked(string name)
    {
        _ids.ContainsKey(name).ShouldBeTrue();
        _markRemains.ShouldBeTrue();
    }

    private Guid Id(string name) => _ids.GetOrAdd(name, _ => Guid.CreateVersion7());

    private async Task Read(string[] chain, int place)
    {
        if (place == chain.Length)
        {
            _reachedEnd = true;
            return;
        }

        if (!SecretReadScope.TryEnter(Id(chain[place]), out var scope))
        {
            _refusedAt = place + 1;
            return;
        }

        using (scope)
        {
            await Task.Yield();
            await Read(chain, place + 1);
        }
    }

    private async Task ReadTwice(string name, Func<Task> read)
    {
        var first = SecretReadScope.TryEnter(Id(name), out var scope);
        try
        {
            using (scope)
            {
                await Task.Yield();
                await read();
            }
        }
        catch (Exception ended) when (ended is InvalidOperationException or OperationCanceledException)
        {
            // The scenario is about the mark that is left after a read ends this way.
        }

        var second = SecretReadScope.TryEnter(Id(name), out var again);
        again?.Dispose();
        _mayGoOn = [first, second];
    }

    private async Task Inner(string name)
    {
        await Task.Yield();
        _inner[name] = SecretReadScope.TryEnter(Id(name), out var scope);
        scope?.Dispose();
    }
}
