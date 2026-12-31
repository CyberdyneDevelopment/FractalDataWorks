using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Fdw.ServiceTypes;
using Fdw.ServiceTypes.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Shouldly;
using Xunit;
using Fdw.Results;
using Fdw.Services.Registration.Tests.TestDoubles;

namespace Fdw.Services.Registration.Tests;

/// <summary>
/// Tests for <see cref="PlatformServices"/> and <see cref="PlatformServiceEntry"/>. Each test resets
/// the process-global registry first via <see cref="PlatformServices.ResetForTesting"/> — this static
/// registry is a one-time, freeze-once bootstrap structure by design (see its own remarks), so tests
/// must explicitly return it to the unfrozen, empty state rather than relying on any built-in isolation.
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "CoreFramework")]
[Collection("PlatformServicesRegistry")]
public sealed class PlatformServicesTests : IDisposable
{
    public PlatformServicesTests() => PlatformServices.ResetForTesting();

    public void Dispose() => PlatformServices.ResetForTesting();

    private sealed class CallCounter
    {
        public int InitializeCalls { get; private set; }
        public int ConfigureCalls { get; private set; }
        public int RegisterCalls { get; private set; }

        public ServiceTypeCollectionDescriptor Descriptor(string category, Type collectionType) => new(
            category,
            collectionType,
            (builder, _, _, _) => { ConfigureCalls++; return Result<IHostApplicationBuilder>.Succeeded(builder); },
            (builder, _, _, _) => { RegisterCalls++; return Result<IHostApplicationBuilder>.Succeeded(builder); },
            (host, _, _, _) => { InitializeCalls++; return Result<IHost>.Succeeded(host); });
    }

    [Fact]
    public void AddReturnsNewEntry()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));

        entry.CategoryName.ShouldBe("Widget");
        entry.Initialized.ShouldBeFalse();
    }

    [Fact]
    public void AddWithSameCategoryAndSameCollectionTypeIsIdempotent()
    {
        var counter = new CallCounter();
        var first = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));
        var second = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));

        second.ShouldBeSameAs(first);
    }

    [Fact]
    public void AddWithSameCategoryButDifferentCollectionTypeThrows()
    {
        var counter = new CallCounter();
        PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));

        Should.Throw<InvalidOperationException>(() =>
            PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(int))));
    }

    [Fact]
    public void AddAfterFreezeThrows()
    {
        var counter = new CallCounter();
        PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));
        PlatformServices.Entries(); // triggers freeze

        Should.Throw<InvalidOperationException>(() =>
            PlatformServices.Add("Gadget", counter.Descriptor("Gadget", typeof(int))));
    }

    [Fact]
    public void EntriesKeepRegistrationOrderAndDoNotReorderThemselves()
    {
        var counter = new CallCounter();
        PlatformServices.Add("Second", counter.Descriptor("Second", typeof(string)));
        PlatformServices.Add("First", counter.Descriptor("First", typeof(int)));

        var entries = PlatformServices.Entries();
        entries[0].CategoryName.ShouldBe("Second");
        entries[1].CategoryName.ShouldBe("First");
    }

    [Fact]
    public void DeferExcludesDomainFromPassesButKeepsEntryDotWalkDrivable()
    {
        var included = new CallCounter();
        var deferred = new CallCounter();
        PlatformServices.Add("Included", included.Descriptor("Included", typeof(string)));
        var deferredEntry = PlatformServices.Add("Declared", deferred.Descriptor("Declared", typeof(int)));

        // Claiming the phase without running it: nothing has executed yet.
        deferredEntry.Register(Host.CreateApplicationBuilder(), defer: true);
        deferredEntry.Initialize(Host.CreateApplicationBuilder().Build(), defer: true);
        deferred.RegisterCalls.ShouldBe(0);
        deferred.InitializeCalls.ShouldBe(0);

        var builder = Host.CreateApplicationBuilder();

        // Configure first, as a host does: it is what leaves the marker that Initialize requires (FDW-4640).
        PlatformServices.Configure(builder);
        PlatformServices.Register(builder);
        PlatformServices.Initialize(builder.Build());

        // The included domain runs in the pass; the deferred domain is skipped by it.
        included.RegisterCalls.ShouldBe(1);
        included.InitializeCalls.ShouldBe(1);
        deferred.RegisterCalls.ShouldBe(0);
        deferred.InitializeCalls.ShouldBe(0);

        // A deferred phase RUNS on the next explicit call — this is what distinguishes it from a phase
        // that has already run, which the pass skips identically but an explicit call no-ops.
        deferredEntry.Register(Host.CreateApplicationBuilder());
        deferred.RegisterCalls.ShouldBe(1);

        // And it is now Ran, so a further call does nothing.
        deferredEntry.Register(Host.CreateApplicationBuilder());
        deferred.RegisterCalls.ShouldBe(1);
    }

    [Fact]
    public void EntryConfigureIsIdempotent()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));

        entry.Configure(EmptyHostApplicationBuilder());
        entry.Configure(EmptyHostApplicationBuilder());

        counter.ConfigureCalls.ShouldBe(1);
        entry.Configured.ShouldBeTrue();
    }

    [Fact]
    public void ConfigurePassSkipsAlreadyManuallyConfiguredEntry()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));

        entry.Configure(EmptyHostApplicationBuilder());
        PlatformServices.Configure(EmptyHostApplicationBuilder());

        counter.ConfigureCalls.ShouldBe(1);
    }

    [Fact]
    public void EntryInitializeIsIdempotent()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));

        entry.Initialize(EmptyHost());
        entry.Initialize(EmptyHost());

        counter.InitializeCalls.ShouldBe(1);
        entry.Initialized.ShouldBeTrue();
    }

    [Fact]
    public void EntryRegisterIsIdempotent()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));

        entry.Register(Host.CreateApplicationBuilder());
        entry.Register(Host.CreateApplicationBuilder());

        counter.RegisterCalls.ShouldBe(1);
        entry.Registered.ShouldBeTrue();
    }

    [Fact]
    public void RegisterPassSkipsAlreadyManuallyRegisteredEntry()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));

        // Manual, dot-walked register (mirrors PlatformServices.Widget?.Register(...) usage).
        entry.Register(Host.CreateApplicationBuilder());
        counter.RegisterCalls.ShouldBe(1);

        PlatformServices.Register(Host.CreateApplicationBuilder());

        // Register pass must not re-run the already-registered entry.
        counter.RegisterCalls.ShouldBe(1);
    }

    [Fact]
    public void InitializeSkipsAlreadyManuallyInitializedEntry()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));

        // Manual, dot-walked initialize (mirrors PlatformServices.Widget?.Initialize(...) usage).
        entry.Initialize(EmptyHost());
        counter.InitializeCalls.ShouldBe(1);

        PlatformServices.Initialize(EmptyHost());

        // Initialize must not re-run the already-initialized entry.
        counter.InitializeCalls.ShouldBe(1);
    }

    [Fact]
    public void InitializeRunsEveryEntryExactlyOnceInGroupOrder()
    {
        var counterA = new CallCounter();
        var counterB = new CallCounter();
        PlatformServices.Add("B", counterB.Descriptor("B", typeof(string)));
        PlatformServices.Add("A", counterA.Descriptor("A", typeof(int)));

        PlatformServices.Initialize(EmptyHost());

        counterA.InitializeCalls.ShouldBe(1);
        counterB.InitializeCalls.ShouldBe(1);
    }

    [Fact]
    public void ConfigureAndRegisterInvokeEveryEntry()
    {
        var counter = new CallCounter();
        PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));

        PlatformServices.Configure(EmptyHostApplicationBuilder());
        PlatformServices.Register(Host.CreateApplicationBuilder());

        counter.ConfigureCalls.ShouldBe(1);
        counter.RegisterCalls.ShouldBe(1);
    }

    // ── Phase-delegate replacement (author-variant selection; keyset stays frozen) ──────────────────────

    [Fact]
    public void RegistrationReplacesDescriptorRegisterDelegate()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));
        var replacementRan = 0;
        entry.Registration((builder, _) => { replacementRan++; return Result<IHostApplicationBuilder>.Succeeded(builder); });

        entry.Register(Host.CreateApplicationBuilder());

        replacementRan.ShouldBe(1);
        counter.RegisterCalls.ShouldBe(0); // descriptor default did NOT run
        entry.Registered.ShouldBeTrue();
    }

    [Fact]
    public void EntryInitializeRunsInSystemContextAndRestoresThePreviousOne()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));
        var host = EmptyHost();
        var accessor = host.Services.GetRequiredService<IAuthenticationContextAccessor>();
        var previous = accessor.Current;
        bool? systemDuringInitialize = null;
        entry.Initialization((h, _) =>
        {
            systemDuringInitialize = accessor.Current?.IsSystemContext;
            return Result<IHost>.Succeeded(h);
        });

        entry.Initialize(host);

        systemDuringInitialize.ShouldBe(true);
        accessor.Current.ShouldBeSameAs(previous);
    }

    [Fact]
    public void EntryRegisterAddsTheAuthenticationContextAccessor()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));
        var builder = Host.CreateApplicationBuilder();

        entry.Register(builder);

        builder.Build().Services.GetService<IAuthenticationContextAccessor>().ShouldNotBeNull();
    }

    [Fact]
    public void InitializationReplacesDescriptorInitializeDelegate()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));
        var replacementRan = 0;
        entry.Initialization((host, _) => { replacementRan++; return Result<IHost>.Succeeded(host); });

        entry.Initialize(EmptyHost());

        replacementRan.ShouldBe(1);
        counter.InitializeCalls.ShouldBe(0);
        entry.Initialized.ShouldBeTrue();
    }

    [Fact]
    public void ConfigurationReplacesDescriptorConfigureDelegate()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));
        var replacementRan = 0;
        entry.Configuration((builder, _) => { replacementRan++; return Result<IHostApplicationBuilder>.Succeeded(builder); });

        entry.Configure(EmptyHostApplicationBuilder());

        replacementRan.ShouldBe(1);
        counter.ConfigureCalls.ShouldBe(0);
    }

    [Fact]
    public void WithoutAReplacementTheDescriptorDefaultRunsVerbatim()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));

        entry.Configure(EmptyHostApplicationBuilder());
        entry.Register(Host.CreateApplicationBuilder());
        entry.Initialize(EmptyHost());

        counter.ConfigureCalls.ShouldBe(1);
        counter.RegisterCalls.ShouldBe(1);
        counter.InitializeCalls.ShouldBe(1);
    }

    [Fact]
    public void RegistrationAfterRegisterHasRunThrows()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));
        entry.Register(Host.CreateApplicationBuilder());

        Should.Throw<InvalidOperationException>(() => entry.Registration((builder, _) => Result<IHostApplicationBuilder>.Succeeded(builder)));
    }

    [Fact]
    public void InitializationAfterInitializeHasRunThrows()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));
        entry.Initialize(EmptyHost());

        Should.Throw<InvalidOperationException>(() => entry.Initialization((host, _) => Result<IHost>.Succeeded(host)));
    }

    [Fact]
    public void ConfigurationAfterConfigureHasRunThrows()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));
        entry.Configure(EmptyHostApplicationBuilder());

        Should.Throw<InvalidOperationException>(() => entry.Configuration((b, _) => Result<IHostApplicationBuilder>.Succeeded(b)));
    }

    [Fact]
    public void RegisterPassUsesTheSelectedReplacement()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));
        var replacementRan = 0;
        entry.Registration((builder, _) => { replacementRan++; return Result<IHostApplicationBuilder>.Succeeded(builder); });

        PlatformServices.Register(Host.CreateApplicationBuilder());

        replacementRan.ShouldBe(1);
        counter.RegisterCalls.ShouldBe(0);
    }

    [Fact]
    public void ConfigurePassUsesTheSelectedReplacement()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));
        var replacementRan = 0;
        entry.Configuration((builder, _) => { replacementRan++; return Result<IHostApplicationBuilder>.Succeeded(builder); });

        PlatformServices.Configure(Host.CreateApplicationBuilder());

        replacementRan.ShouldBe(1);
        counter.ConfigureCalls.ShouldBe(0);
    }

    [Fact]
    public void InitializePassUsesTheSelectedReplacement()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));
        var replacementRan = 0;
        entry.Initialization((host, _) => { replacementRan++; return Result<IHost>.Succeeded(host); });

        PlatformServices.Initialize(EmptyHost());

        replacementRan.ShouldBe(1);
        counter.InitializeCalls.ShouldBe(0);
    }

    [Fact]
    public void ReplacementReturnsSameEntryForFluentChaining()
    {
        var counter = new CallCounter();
        var entry = PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));

        entry.Registration((builder, _) => Result<IHostApplicationBuilder>.Succeeded(builder)).ShouldBeSameAs(entry);
    }

    // ── A cancelled domain (FDW-6067: a cancel is not a failure) ─────────────────────────────────────────

    [Fact]
    public void RegisterAnswersACancelledDomainsCancelAndDoesNotCountItAFailure()
    {
        var counter = new CallCounter();
        PlatformServices.Add("Cancelling", Cancelling("Cancelling", typeof(int)));
        PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));
        using var logs = new CapturingLoggerProvider();
        using var factory = LoggerFactory.Create(logging => logging.AddProvider(logs));

        var phase = PlatformServices.Register(Host.CreateApplicationBuilder(), factory);

        phase.HasSucceeded(out _).ShouldBeFalse();
        phase.IsFailure.ShouldBeFalse();
        phase.Code.ShouldNotBeNull().Id.ShouldBe(10010);
        counter.RegisterCalls.ShouldBe(1);
        logs.Messages.ShouldContain(line => line.Contains("Register was cancelled at domain 'Cancelling'", StringComparison.Ordinal));
        logs.Messages.ShouldNotContain(line => line.Contains("FAILED at domain", StringComparison.Ordinal));
        logs.Messages.ShouldNotContain(line => line.Contains("domain(s) failing", StringComparison.Ordinal));
    }

    [Fact]
    public void ConfigureAnswersACancelledDomainsCancelAndDoesNotCountItAFailure()
    {
        var counter = new CallCounter();
        PlatformServices.Add("Cancelling", Cancelling("Cancelling", typeof(int)));
        PlatformServices.Add("Widget", counter.Descriptor("Widget", typeof(string)));
        using var logs = new CapturingLoggerProvider();
        using var factory = LoggerFactory.Create(logging => logging.AddProvider(logs));

        var phase = PlatformServices.Configure(EmptyHostApplicationBuilder(), factory);

        phase.HasSucceeded(out _).ShouldBeFalse();
        phase.IsFailure.ShouldBeFalse();
        phase.Code.ShouldNotBeNull().Id.ShouldBe(10010);
        counter.ConfigureCalls.ShouldBe(1);
        logs.Messages.ShouldContain(line => line.Contains("Configure was cancelled at domain 'Cancelling'", StringComparison.Ordinal));
        logs.Messages.ShouldNotContain(line => line.Contains("FAILED at domain", StringComparison.Ordinal));
        logs.Messages.ShouldNotContain(line => line.Contains("domain(s) failing", StringComparison.Ordinal));
    }

    [Fact]
    public void RegisterAnswersAFailureThatFollowsACancelNotTheCancel()
    {
        PlatformServices.Add("Cancelling", Cancelling("Cancelling", typeof(int)));
        PlatformServices.Add("Failing", new ServiceTypeCollectionDescriptor(
            "Failing",
            typeof(long),
            (builder, _, _, _) => Result<IHostApplicationBuilder>.Succeeded(builder),
            (_, _, _, _) => Failure.From(ServiceTypeResultCodes.ByName("CollectionPhaseFailed")),
            (host, _, _, _) => Result<IHost>.Succeeded(host)));
        using var logs = new CapturingLoggerProvider();
        using var factory = LoggerFactory.Create(logging => logging.AddProvider(logs));

        var phase = PlatformServices.Register(Host.CreateApplicationBuilder(), factory);

        phase.HasSucceeded(out _).ShouldBeFalse();
        phase.IsFailure.ShouldBeTrue();
        phase.Code.ShouldNotBeNull().Id.ShouldBe(61011);
        logs.Messages.ShouldContain(line => line.Contains("Register was cancelled at domain 'Cancelling'", StringComparison.Ordinal));
        logs.Messages.ShouldContain(line => line.Contains("FAILED at domain 'Failing'", StringComparison.Ordinal));
        logs.Messages.ShouldNotContain(line => line.Contains("FAILED at domain 'Cancelling'", StringComparison.Ordinal));
    }

    // A domain whose Configure and Register answer cancelled, as a domain does when the host's token is cancelled mid-phase.
    private static ServiceTypeCollectionDescriptor Cancelling(string category, Type collectionType) => new(
        category,
        collectionType,
        (_, _, _, _) => Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IHostApplicationBuilder>(),
        (_, _, _, _) => Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IHostApplicationBuilder>(),
        (host, _, _, _) => Result<IHost>.Succeeded(host));

    // A host as the platform's Register phase leaves it: every such host carries the
    // authentication-context accessor, which Initialize elevates through, and the marker Configure leaves so that Initialize knows the lifetimes were validated.
    private static IHost EmptyHost()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();
        builder.Services.AddSingleton<ContainerValidation>();
        return builder.Build();
    }

    private static HostApplicationBuilder EmptyHostApplicationBuilder() => Host.CreateApplicationBuilder();
}
