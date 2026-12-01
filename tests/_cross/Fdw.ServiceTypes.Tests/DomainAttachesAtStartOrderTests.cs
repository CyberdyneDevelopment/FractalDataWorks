using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fdw.ServiceTypes.Tests;

/// <summary>
/// FDW-8391: the start check of the domain providers a collection and its options declare (FDW-8314) asks only the options whose Register ran, and asks after the collection's Initialize func.
/// </summary>
/// <remarks>
/// Each test closes over its OWN interface, as ServiceRequirementsTests does: the funcs and the phase state are static on a generic base, so per closed generic.
/// </remarks>
public class DomainAttachesAtStartOrderTests
{
    public interface IUnselected : IServiceTypeRegistration;
    public interface ISelected : IServiceTypeRegistration;
    public interface INeedsState : IServiceTypeRegistration;
    public interface IStateNeverSet : IServiceTypeRegistration;

    public abstract class OptionBase;

    // The domain provider an option declares: a domain that attaches without refusing.
    public interface IStartDomain : IDomainConfigurationProvider;

    // What the factory of the domain provider needs and the collection's Initialize func sets up, as SqlTenantConfiguration needs the tenant row the Sql option's Initialize attaches.
    public sealed class Prepared
    {
        public bool Ready { get; set; }
    }

    private sealed class UnselectedCollection : ServiceTypeCollectionBase<OptionBase, IUnselected>;
    private sealed class SelectedCollection : ServiceTypeCollectionBase<OptionBase, ISelected>;
    private sealed class NeedsStateCollection : ServiceTypeCollectionBase<OptionBase, INeedsState>;
    private sealed class StateNeverSetCollection : ServiceTypeCollectionBase<OptionBase, IStateNeverSet>;

    private sealed class Option : IServiceTypeRegistration, IAttachesAtStart
    {
        public Option(string name, bool registered)
        {
            Name = name;
            Registered = registered;
        }

        public Guid Id { get; } = Guid.NewGuid();
        public string Name { get; }
        public string DisplayName => Name;
        public string Description => Name;
        public string Category => "NotCategorized";
        public string DataStore => "PlatformConfiguration";
        public string PathName => "cfg";
        public string Container => Name;

        // Whether this option's Register ran: an option the collection holds but never registered declares a provider it never registered.
        public bool Registered { get; }

        public IReadOnlyList<Type> AttachedAtStart { get; } = [typeof(IStartDomain)];

        public IGenericResult<IHostApplicationBuilder> Configure(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
            => GenericResult<IHostApplicationBuilder>.Success(builder);

        public IGenericResult<IHostApplicationBuilder> Register(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
            => GenericResult<IHostApplicationBuilder>.Success(builder);

        public IGenericResult<IHost> Initialize(IHost host, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
            => GenericResult<IHost>.Success(host);
    }

    private static IStartDomain Domain()
    {
        var domain = new Mock<IStartDomain>();
        domain.Setup(provider => provider.AttachedImplementations()).Returns(GenericResult.Success());
        return domain.Object;
    }

    private static IHost Host(Action<IServiceCollection>? register = null)
    {
        var services = new ServiceCollection();
        register?.Invoke(services);
        var host = new Mock<IHost>();
        host.Setup(built => built.Services).Returns(services.BuildServiceProvider());
        return host.Object;
    }

    private static string[] Codes(IGenericResult<IHost> result) => result.Messages.Select(message => message.Code ?? string.Empty).ToArray();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AnOptionWhoseRegisterDidNotRunIsNotAskedForTheProviderItDeclares()
    {
        UnselectedCollection.RegisterMember(new Option("Unselected", registered: false));

        var result = ServiceTypeCollectionBase<OptionBase, IUnselected>.Initialize(Host());

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AnOptionWhoseRegisterRanIsAskedForTheProviderItDeclaresAndTheHostThatLacksItIsRefused()
    {
        SelectedCollection.RegisterMember(new Option("Selected", registered: true));

        var result = ServiceTypeCollectionBase<OptionBase, ISelected>.Initialize(Host());

        result.IsFailure.ShouldBeTrue();
        Codes(result).ShouldContain("ABSTRACTIONS3-11066");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AProviderWhoseFactoryNeedsWhatTheInitializeFuncSetsUpIsBuiltAfterTheFunc()
    {
        NeedsStateCollection.RegisterMember(new Option("NeedsState", registered: true));
        ServiceTypeCollectionBase<OptionBase, INeedsState>.Initialization((host, loggerFactory) =>
        {
            host.Services.GetRequiredService<Prepared>().Ready = true;
            return GenericResult<IHost>.Success(host);
        });

        var result = ServiceTypeCollectionBase<OptionBase, INeedsState>.Initialize(Host(services =>
        {
            services.AddSingleton<Prepared>();
            services.AddSingleton(provider => provider.GetRequiredService<Prepared>().Ready ? Domain() : throw new InvalidOperationException("The state the Initialize func sets up is not there yet."));
        }));

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void AProviderWhoseFactoryNeedsStateNothingSetsUpIsStillRefusedWithTheProviderNamed()
    {
        StateNeverSetCollection.RegisterMember(new Option("StateNeverSet", registered: true));

        var result = ServiceTypeCollectionBase<OptionBase, IStateNeverSet>.Initialize(Host(services =>
        {
            services.AddSingleton<Prepared>();
            services.AddSingleton(provider => provider.GetRequiredService<Prepared>().Ready ? Domain() : throw new InvalidOperationException("The state is not there."));
        }));

        result.IsFailure.ShouldBeTrue();
        Codes(result).ShouldContain("ABSTRACTIONS3-11067");
    }
}
