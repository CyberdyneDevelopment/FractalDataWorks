using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Collections;
using Fdw.Results;
using Fdw.ServiceTypes.Tests.TestDoubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Fdw.ServiceTypes.Tests;

/// <summary>
/// FDW-9201: a collection phase run with <c>force</c> runs that phase of every option again, for the length of that phase and no longer. Before, the collection ran again and its options
/// did not (an option that has run returns at once), so a second composition in one process, on a new builder, registered nothing and still reported success.
/// </summary>
/// <remarks>
/// Each test closes over its OWN interface, because the state a collection keeps is static on its generic base and is therefore per closed generic; sharing one would make these tests
/// order-dependent, which is the fault they guard.
/// </remarks>
public class ForcedPhaseTests
{
    public interface IRegisterCase : IServiceTypeRegistration;
    public interface IUnforcedCase : IServiceTypeRegistration;
    public interface IConfigureCase : IServiceTypeRegistration;
    public interface IInitializeCase : IServiceTypeRegistration;
    public interface IReplacedCase : IServiceTypeRegistration;
    public interface IScopeCase : IServiceTypeRegistration;
    public interface IThrowingCase : IServiceTypeRegistration;
    public interface IOuterCase : IServiceTypeRegistration;
    public interface IInnerCase : IServiceTypeRegistration;
    public interface INestedOuterCase : IServiceTypeRegistration;
    public interface INestedInnerCase : IServiceTypeRegistration;

    public abstract class OptionBase;

    private sealed class RegisterCollection : ServiceTypeCollectionBase<OptionBase, IRegisterCase>;
    private sealed class UnforcedCollection : ServiceTypeCollectionBase<OptionBase, IUnforcedCase>;
    private sealed class ConfigureCollection : ServiceTypeCollectionBase<OptionBase, IConfigureCase>;
    private sealed class InitializeCollection : ServiceTypeCollectionBase<OptionBase, IInitializeCase>;
    private sealed class ReplacedCollection : ServiceTypeCollectionBase<OptionBase, IReplacedCase>
    { public static IServiceTypeRegistration[] Members => Options; }
    private sealed class ScopeCollection : ServiceTypeCollectionBase<OptionBase, IScopeCase>;
    private sealed class ThrowingCollection : ServiceTypeCollectionBase<OptionBase, IThrowingCase>;
    private sealed class OuterCollection : ServiceTypeCollectionBase<OptionBase, IOuterCase>;
    private sealed class InnerCollection : ServiceTypeCollectionBase<OptionBase, IInnerCase>;
    private sealed class NestedOuterCollection : ServiceTypeCollectionBase<OptionBase, INestedOuterCase>;
    private sealed class NestedInnerCollection : ServiceTypeCollectionBase<OptionBase, INestedInnerCase>;

    /// <summary>What an option's service is: one marker per option, so a builder says which options registered into it.</summary>
    private sealed record Marker(string Option);

    /// <summary>An option that registers a marker when it registers, and notes each phase that runs.</summary>
    private sealed class FirstOption : ServiceTypeBase<ITestService, TestServiceFactory, TestConfiguration>
    {
        public FirstOption(List<string> ran)
            : base("First", "Services:First", "First", "The first option", "Testing")
        {
            Configuration(builder => Noted(ran, "First.Configure", builder));
            Registration((builder, loggerFactory) =>
            {
                builder.Services.AddSingleton(new Marker("First"));
                return Noted(ran, "First.Register", builder);
            });
            Initialization((host, loggerFactory) =>
            {
                ran.Add("First.Initialize");
                return GenericResult<IHost>.Success(host);
            });
        }
    }

    /// <summary>An option that registers a marker and then registers another collection, with no force argument: the shape of a domain that registers the collection of its parts.</summary>
    private sealed class NestingOption : ServiceTypeBase<ITestService, TestServiceFactory, TestConfiguration>
    {
        public NestingOption()
            : base("Nesting", "Services:Nesting", "Nesting", "An option that registers another collection", "Testing")
        {
            Registration((builder, loggerFactory) =>
            {
                builder.Services.AddSingleton(new Marker("Nesting"));
                var inner = ServiceTypeCollectionBase<OptionBase, INestedInnerCase>.Register(builder, loggerFactory);
                if (inner.IsFailure)
                    return inner;

                return GenericResult<IHostApplicationBuilder>.Success(builder);
            });
        }
    }

    /// <summary>The second option of every collection, closing the base the same way as the first (their identities differ by type).</summary>
    private sealed class SecondOption : ServiceTypeBase<ITestService, TestServiceFactory, TestConfiguration>
    {
        public SecondOption(List<string> ran)
            : base("Second", "Services:Second", "Second", "The second option", "Testing")
        {
            Configuration(builder => Noted(ran, "Second.Configure", builder));
            Registration((builder, loggerFactory) =>
            {
                builder.Services.AddSingleton(new Marker("Second"));
                return Noted(ran, "Second.Register", builder);
            });
            Initialization((host, loggerFactory) =>
            {
                ran.Add("Second.Initialize");
                return GenericResult<IHost>.Success(host);
            });
        }
    }

    private static IGenericResult<IHostApplicationBuilder> Noted(List<string> ran, string phase, IHostApplicationBuilder builder)
    {
        ran.Add(phase);
        return GenericResult<IHostApplicationBuilder>.Success(builder);
    }

    // A builder that holds its own collection, so what an option registers into it can be read back; nothing else of the builder is used by a phase.
    private static IHostApplicationBuilder NewBuilder()
    {
        var builder = new Mock<IHostApplicationBuilder>();
        builder.SetupGet(b => b.Services).Returns(new ServiceCollection());
        return builder.Object;
    }

    private static IHost NewHost()
    {
        var host = new Mock<IHost>();
        host.SetupGet(h => h.Services).Returns(new ServiceCollection().BuildServiceProvider());
        return host.Object;
    }

    private static IEnumerable<string> MarkersIn(IHostApplicationBuilder builder)
        => builder.Services.Select(descriptor => descriptor.ImplementationInstance).OfType<Marker>().Select(marker => marker.Option).Order(StringComparer.Ordinal);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ASecondRegisterWithForceAddsEveryOptionsServicesToTheNewBuilderToo()
    {
        var ran = new List<string>();
        RegisterCollection.RegisterMember(new FirstOption(ran));
        RegisterCollection.RegisterMember(new SecondOption(ran));
        var first = NewBuilder();
        var second = NewBuilder();

        ServiceTypeCollectionBase<OptionBase, IRegisterCase>.Register(first).IsSuccess.ShouldBeTrue();
        ServiceTypeCollectionBase<OptionBase, IRegisterCase>.Register(second, force: true).IsSuccess.ShouldBeTrue();

        MarkersIn(first).ShouldBe(["First", "Second"]);
        MarkersIn(second).ShouldBe(["First", "Second"], "a forced collection phase must force its options, or the new builder is left with none of their services");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ASecondRegisterWithoutForceStillDoesNothing()
    {
        var ran = new List<string>();
        UnforcedCollection.RegisterMember(new FirstOption(ran));
        UnforcedCollection.RegisterMember(new SecondOption(ran));
        var first = NewBuilder();
        var second = NewBuilder();

        ServiceTypeCollectionBase<OptionBase, IUnforcedCase>.Register(first);
        ServiceTypeCollectionBase<OptionBase, IUnforcedCase>.Register(second);

        MarkersIn(first).ShouldBe(["First", "Second"]);
        MarkersIn(second).ShouldBeEmpty("nothing changes when force is false");
        ran.Count(phase => phase.EndsWith(".Register", StringComparison.Ordinal)).ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ASecondConfigureWithForceRunsEveryOptionsConfigureAgain()
    {
        var ran = new List<string>();
        ConfigureCollection.RegisterMember(new FirstOption(ran));
        ConfigureCollection.RegisterMember(new SecondOption(ran));

        ServiceTypeCollectionBase<OptionBase, IConfigureCase>.Configure(NewBuilder());
        ServiceTypeCollectionBase<OptionBase, IConfigureCase>.Configure(NewBuilder());
        ran.AsEnumerable().ShouldBe(["First.Configure", "Second.Configure"], "without force the second run does nothing");

        ServiceTypeCollectionBase<OptionBase, IConfigureCase>.Configure(NewBuilder(), force: true);
        ran.AsEnumerable().ShouldBe(["First.Configure", "Second.Configure", "First.Configure", "Second.Configure"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ASecondInitializeWithForceRunsEveryOptionsInitializeAgain()
    {
        var ran = new List<string>();
        InitializeCollection.RegisterMember(new FirstOption(ran));
        InitializeCollection.RegisterMember(new SecondOption(ran));
        var host = NewHost();

        ServiceTypeCollectionBase<OptionBase, IInitializeCase>.Initialize(host);
        ServiceTypeCollectionBase<OptionBase, IInitializeCase>.Initialize(host);
        ran.AsEnumerable().ShouldBe(["First.Initialize", "Second.Initialize"], "without force the second run does nothing");

        ServiceTypeCollectionBase<OptionBase, IInitializeCase>.Initialize(host, force: true);
        ran.AsEnumerable().ShouldBe(["First.Initialize", "Second.Initialize", "First.Initialize", "Second.Initialize"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACollectionThatReplacedItsRegisterBodyAndLoopsOverItsOptionsItselfSeesTheForce()
    {
        var ran = new List<string>();
        ReplacedCollection.RegisterMember(new FirstOption(ran));
        ReplacedCollection.RegisterMember(new SecondOption(ran));
        var seen = new List<bool>();

        // The shape several domains write: a body of its own that registers its services and then calls each option by hand, with no force argument.
        ServiceTypeCollectionBase<OptionBase, IReplacedCase>.Registration((builder, loggerFactory) =>
        {
            seen.Add(ServiceTypePhaseForce.IsForced);
            foreach (var option in ReplacedCollection.Members)
            {
                var registered = option.Register(builder, loggerFactory);
                if (registered.IsFailure)
                    return registered;
            }

            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });
        var first = NewBuilder();
        var second = NewBuilder();

        ServiceTypeCollectionBase<OptionBase, IReplacedCase>.Register(first);
        ServiceTypeCollectionBase<OptionBase, IReplacedCase>.Register(second, force: true);

        seen.AsEnumerable().ShouldBe([false, true]);
        MarkersIn(first).ShouldBe(["First", "Second"]);
        MarkersIn(second).ShouldBe(["First", "Second"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheForcedStateIsNotVisibleOnceThePhaseHasReturned()
    {
        var ran = new List<string>();
        var during = new List<bool>();
        ScopeCollection.RegisterMember(new FirstOption(ran));
        ServiceTypeCollectionBase<OptionBase, IScopeCase>.AppendRegistration((builder, loggerFactory) =>
        {
            during.Add(ServiceTypePhaseForce.IsForced);
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });
        ServiceTypePhaseForce.IsForced.ShouldBeFalse("no phase is running");

        ServiceTypeCollectionBase<OptionBase, IScopeCase>.Register(NewBuilder());
        ServiceTypePhaseForce.IsForced.ShouldBeFalse();
        ServiceTypeCollectionBase<OptionBase, IScopeCase>.Register(NewBuilder(), force: true);
        ServiceTypePhaseForce.IsForced.ShouldBeFalse("the scope that set it has ended");

        during.AsEnumerable().ShouldBe([false, true]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheForcedStateIsNotVisibleAfterAPhaseThatThrew()
    {
        ThrowingCollection.RegisterMember(new FirstOption([]));
        ServiceTypeCollectionBase<OptionBase, IThrowingCase>.AppendRegistration((_, _) => throw new InvalidOperationException("the body threw"));

        var result = ServiceTypeCollectionBase<OptionBase, IThrowingCase>.Register(NewBuilder(), force: true);

        result.IsFailure.ShouldBeTrue("a body that throws is turned into a failed result by the phase");
        ServiceTypePhaseForce.IsForced.ShouldBeFalse("a failed or thrown phase gives the state back too");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void APhaseRunWithoutForceInsideAForcedOneIsForcedAndGivesTheForcedStateBack()
    {
        var innerSaw = new List<bool>();
        var afterInner = new List<bool>();
        InnerCollection.RegisterMember(new FirstOption([]));
        OuterCollection.RegisterMember(new FirstOption([]));
        ServiceTypeCollectionBase<OptionBase, IInnerCase>.AppendRegistration((builder, loggerFactory) =>
        {
            innerSaw.Add(ServiceTypePhaseForce.IsForced);
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });
        ServiceTypeCollectionBase<OptionBase, IOuterCase>.AppendRegistration((builder, loggerFactory) =>
        {
            ServiceTypeCollectionBase<OptionBase, IInnerCase>.Register(builder, loggerFactory);
            afterInner.Add(ServiceTypePhaseForce.IsForced);
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });

        ServiceTypeCollectionBase<OptionBase, IOuterCase>.Register(NewBuilder(), force: true);

        innerSaw.AsEnumerable().ShouldBe([true], "a phase a forced phase runs is forced too");
        afterInner.AsEnumerable().ShouldBe([true], "the outer phase is still forced when the inner one has ended");
        ServiceTypePhaseForce.IsForced.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACollectionRegisteredByAnOptionOfAForcedCollectionGivesTheSecondBuilderItsServices()
    {
        var ran = new List<string>();
        NestedInnerCollection.RegisterMember(new FirstOption(ran));
        NestedOuterCollection.RegisterMember(new NestingOption());
        var first = NewBuilder();
        var second = NewBuilder();

        // The option calls the inner collection with no force argument, as a domain that registers the collection of its parts does.
        ServiceTypeCollectionBase<OptionBase, INestedOuterCase>.Register(first).IsSuccess.ShouldBeTrue();
        ServiceTypeCollectionBase<OptionBase, INestedOuterCase>.Register(second, force: true).IsSuccess.ShouldBeTrue();

        MarkersIn(first).ShouldBe(["First", "Nesting"]);
        MarkersIn(second).ShouldBe(["First", "Nesting"], "the inner collection a forced option registers is forced too, or the new builder is left without its options' services");
    }
}
