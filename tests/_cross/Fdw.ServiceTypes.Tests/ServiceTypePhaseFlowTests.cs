using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Fdw.ServiceTypes.Tests.TestDoubles;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fdw.ServiceTypes.Tests;

/// <summary>
/// The numbers the phase lines report belong to the flow that ran the phase and to the collection pass it ran in, not to the process (FDW-9236).
/// </summary>
/// <remarks>
/// Each test closes over its own interfaces, because the funcs are static on a generic base and are therefore per closed generic. Neither test touches a phase
/// before it starts its tasks, so each task makes its own flow state: a flow state made on the test's own flow would be shared by the tasks started from it.
/// </remarks>
public class ServiceTypePhaseFlowTests
{
    public interface IFlowOneCase : IServiceTypeRegistration;
    public interface IFlowTwoCase : IServiceTypeRegistration;
    public interface IFlowOuterCase : IServiceTypeRegistration;
    public interface IFlowInnerCase : IServiceTypeRegistration;

    public abstract class OptionBase;

    private sealed class FlowOneCollection : ServiceTypeCollectionBase<OptionBase, IFlowOneCase>;
    private sealed class FlowTwoCollection : ServiceTypeCollectionBase<OptionBase, IFlowTwoCase>;
    private sealed class FlowOuterCollection : ServiceTypeCollectionBase<OptionBase, IFlowOuterCase>;
    private sealed class FlowInnerCollection : ServiceTypeCollectionBase<OptionBase, IFlowInnerCase>;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task TwoCollectionsSweptAtOnceEachReadTheirOwnNumbers()
    {
        var logOne = new CapturingLoggerFactory();
        var logTwo = new CapturingLoggerFactory();
        using var bothInside = new Barrier(2);
        var met = true;

        ServiceTypeCollectionBase<OptionBase, IFlowOneCase>.Registration((builder, loggerFactory) => Sweep(builder, loggerFactory, bothInside, ref met));
        ServiceTypeCollectionBase<OptionBase, IFlowTwoCase>.Registration((builder, loggerFactory) => Sweep(builder, loggerFactory, bothInside, ref met));

        var one = Task.Run(() => ServiceTypeCollectionBase<OptionBase, IFlowOneCase>.Register(NewBuilder(), logOne), TestContext.Current.CancellationToken);
        var two = Task.Run(() => ServiceTypeCollectionBase<OptionBase, IFlowTwoCase>.Register(NewBuilder(), logTwo), TestContext.Current.CancellationToken);
        var results = await Task.WhenAll(one, two);

        met.ShouldBeTrue();
        results.ShouldAllBe(result => result.IsSuccess);

        // Each pass is the first collection of its own flow, and its options are #1 and #2 of the collection that swept them.
        logOne.Messages.ShouldContain(m => m.Contains("(collection #1)", StringComparison.Ordinal) && m.Contains("IFlowOneCase", StringComparison.Ordinal));
        logTwo.Messages.ShouldContain(m => m.Contains("(collection #1)", StringComparison.Ordinal) && m.Contains("IFlowTwoCase", StringComparison.Ordinal));
        OptionLines(logOne).ShouldBe(["option #1 in IFlowOneCase", "option #2 in IFlowOneCase"]);
        OptionLines(logTwo).ShouldBe(["option #1 in IFlowTwoCase", "option #2 in IFlowTwoCase"]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void ACollectionReachedInsideAnotherPassLeavesTheOuterPassItsOwnNumbersAndName()
    {
        var log = new CapturingLoggerFactory();

        ServiceTypeCollectionBase<OptionBase, IFlowInnerCase>.Registration((builder, loggerFactory) =>
        {
            new TestServiceType().Register(builder, loggerFactory);
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });
        ServiceTypeCollectionBase<OptionBase, IFlowOuterCase>.Registration((builder, loggerFactory) =>
        {
            new TestServiceType().Register(builder, loggerFactory);
            var inner = ServiceTypeCollectionBase<OptionBase, IFlowInnerCase>.Register(builder, loggerFactory);
            new AlternateTestServiceType().Register(builder, loggerFactory);
            return inner.IsSuccess ? GenericResult<IHostApplicationBuilder>.Success(builder) : inner;
        });

        ServiceTypeCollectionBase<OptionBase, IFlowOuterCase>.Register(NewBuilder(), log).IsSuccess.ShouldBeTrue();

        // The inner collection numbers its own option from #1; the outer's second option is #2 of the outer, not #1 of the inner.
        OptionLines(log).ShouldBe(["option #1 in IFlowOuterCase", "option #1 in IFlowInnerCase", "option #2 in IFlowOuterCase"]);
    }

    private static IGenericResult<IHostApplicationBuilder> Sweep(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory, Barrier bothInside, ref bool met)
    {
        // Neither pass goes on until both are inside their collection, so the two passes overlap.
        if (!bothInside.SignalAndWait(TimeSpan.FromSeconds(30)))
            met = false;

        new TestServiceType().Register(builder, loggerFactory);
        new AlternateTestServiceType().Register(builder, loggerFactory);
        return GenericResult<IHostApplicationBuilder>.Success(builder);
    }

    // The "option #n in <collection>" part of each option's running line, in the order the lines were written.
    private static string[] OptionLines(CapturingLoggerFactory log)
        => [.. log.Messages
            .Where(m => m.Contains("running", StringComparison.Ordinal) && m.Contains("(option #", StringComparison.Ordinal))
            .Select(m =>
            {
                var start = m.IndexOf("option #", StringComparison.Ordinal);
                return m[start..m.IndexOf(')', start)];
            })];

    private static IHostApplicationBuilder NewBuilder() => new Mock<IHostApplicationBuilder>().Object;

    /// <summary>Records every formatted message, from any thread, in the order written.</summary>
    private sealed class CapturingLoggerFactory : ILoggerFactory
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public string[] Messages => [.. _messages];

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(_messages);

        public void AddProvider(ILoggerProvider provider) { }

        public void Dispose() { }

        private sealed class CapturingLogger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => messages.Enqueue(formatter(state, exception));
        }
    }
}
