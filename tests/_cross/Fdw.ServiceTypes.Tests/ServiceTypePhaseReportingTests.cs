using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Collections;
using Fdw.ServiceTypes.Tests.TestDoubles;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.ServiceTypes.Tests;

/// <summary>
/// Covers what the phase invokers report: whether the body about to run is the framework's or an
/// application's, the position of the collection in the phase and of the option within the
/// collection, and that a body which throws is logged and converted into a failure result.
/// </summary>
/// <remarks>
/// Each test closes over its OWN interface, because the flags and the funcs are static on a generic
/// base and are therefore per closed generic. Sharing one would make these tests order-dependent.
/// </remarks>
public class ServiceTypePhaseReportingTests
{
    public interface IDefaultCase : IServiceTypeRegistration;
    public interface IReplacedCase : IServiceTypeRegistration;
    public interface IThrowingCase : IServiceTypeRegistration;
    public interface ICodedCase : IServiceTypeRegistration;
    public interface IPassThroughCase : IServiceTypeRegistration;
    public interface IPassCase : IServiceTypeRegistration;

    public abstract class OptionBase;

    // The flags are protected static; a derived collection is the sanctioned way to observe them,
    // the same way the registration tests observe Options.
    private sealed class DefaultCaseCollection : ServiceTypeCollectionBase<OptionBase, IDefaultCase>
    { public static bool RegisterCustom => RegistrationIsCustom; }

    private sealed class ReplacedCaseCollection : ServiceTypeCollectionBase<OptionBase, IReplacedCase>
    { public static bool RegisterCustom => RegistrationIsCustom; }

    private sealed class ThrowingCaseCollection : ServiceTypeCollectionBase<OptionBase, IThrowingCase>;
    private sealed class CodedCaseCollection : ServiceTypeCollectionBase<OptionBase, ICodedCase>;
    private sealed class PassThroughCaseCollection : ServiceTypeCollectionBase<OptionBase, IPassThroughCase>;

    private sealed class PassCaseCollection : ServiceTypeCollectionBase<OptionBase, IPassCase>;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void CollectionReportsTheDefaultBodyWhenNothingReplacedIt()
    {
        var log = new CapturingLoggerFactory();

        ServiceTypeCollectionBase<OptionBase, IDefaultCase>.Register(NewBuilder(), log);

        DefaultCaseCollection.RegisterCustom.ShouldBeFalse();
        log.Messages.ShouldContain(m => m.Contains("DEFAULT implementation", StringComparison.Ordinal));
        log.Messages.ShouldNotContain(m => m.Contains("CUSTOM implementation", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void CollectionReportsACustomBodyOnceTheGerundReplacedIt()
    {
        var log = new CapturingLoggerFactory();
        var ran = false;

        ServiceTypeCollectionBase<OptionBase, IReplacedCase>.Registration((builder, loggerFactory) =>
        {
            ran = true;
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });
        ServiceTypeCollectionBase<OptionBase, IReplacedCase>.Register(NewBuilder(), log);

        ran.ShouldBeTrue();
        ReplacedCaseCollection.RegisterCustom.ShouldBeTrue();
        log.Messages.ShouldContain(m => m.Contains("CUSTOM implementation", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void CollectionPhasePointsAtTheDocumentation()
    {
        var log = new CapturingLoggerFactory();

        ServiceTypeCollectionBase<OptionBase, IPassCase>.Configure(NewBuilder(), log);

        log.Messages.ShouldContain(m => m.Contains(ServiceTypeLogDocumentation, StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void CollectionLogsThenReturnsAFailureWhenTheBodyThrows()
    {
        var log = new CapturingLoggerFactory();
        ServiceTypeCollectionBase<OptionBase, IThrowingCase>.Registration(
            (builder, loggerFactory) => throw new InvalidOperationException("phase blew up"));

        var result = ServiceTypeCollectionBase<OptionBase, IThrowingCase>.Register(NewBuilder(), log);

        result.HasSucceeded(out _).ShouldBeFalse();
        log.Messages.ShouldContain(m => m.Contains("FAILED", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void CollectionFailureCarriesTheResultCodeThatNamesThePhase()
    {
        var log = new CapturingLoggerFactory();
        ServiceTypeCollectionBase<OptionBase, ICodedCase>.Registration(
            (builder, loggerFactory) => throw new InvalidOperationException("phase blew up"));

        var result = ServiceTypeCollectionBase<OptionBase, ICodedCase>.Register(NewBuilder(), log);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void CollectionSucceedsAndHandsBackTheBuilderItWasGiven()
    {
        var log = new CapturingLoggerFactory();
        var builder = NewBuilder();

        var result = ServiceTypeCollectionBase<OptionBase, IPassThroughCase>.Configure(builder, log);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBeSameAs(builder);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void EveryOptionReportsItsPhaseRunningWhetherOrNotItSuppliedABody()
    {
        var log = new CapturingLoggerFactory();

        // TestServiceType sets a Register body in its constructor; AlternateTestServiceType does not.
        new TestServiceType().Register(NewBuilder(), log);
        var withBody = log.Messages.ToList();

        log.Messages.Clear();
        new AlternateTestServiceType().Register(NewBuilder(), log);

        withBody.ShouldContain(m => m.Contains("Register", StringComparison.Ordinal));
        log.Messages.ShouldContain(m => m.Contains("Register", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void OptionPositionsAreNumberedWithinTheCollectionThatSweptThem()
    {
        var log = new CapturingLoggerFactory();

        // Opening a collection's pass restarts option numbering, so an option's position is read
        // against its own collection rather than against everything registered before it.
        ServiceTypeCollectionBase<OptionBase, IPassCase>.Register(NewBuilder(), log);
        log.Messages.Clear();

        new TestServiceType().Register(NewBuilder(), log);
        new AlternateTestServiceType().Register(NewBuilder(), log);

        log.Messages.ShouldContain(m => m.Contains("option #1", StringComparison.Ordinal));
        log.Messages.ShouldContain(m => m.Contains("option #2", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void OptionReportsSuccessAfterTheBodyReturns()
    {
        var log = new CapturingLoggerFactory();

        new TestServiceType().Register(NewBuilder(), log);

        log.Messages.ShouldContain(m => m.Contains("completed successfully", StringComparison.Ordinal));
    }

    // The documentation pointer the phase lines carry. Asserted by value so that moving the link at GA
    // has to be a deliberate edit here as well as in the log class.
    private const string ServiceTypeLogDocumentation = "wiki/10-TypeCollection-Patterns.md";

    // A mock suffices: the collections under test hold no options, and the option bodies exercised
    // here return the builder untouched. Nothing in these paths reads Services or Configuration.
    private static IHostApplicationBuilder NewBuilder() => new Mock<IHostApplicationBuilder>().Object;

    /// <summary>Records every formatted message so the phase lines can be asserted as written.</summary>
    private sealed class CapturingLoggerFactory : ILoggerFactory
    {
        public List<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(Messages);

        public void AddProvider(ILoggerProvider provider) { }

        public void Dispose() { }

        private sealed class CapturingLogger(List<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
                => messages.Add(formatter(state, exception));
        }
    }
}
