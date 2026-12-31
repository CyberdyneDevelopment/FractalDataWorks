using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Collections;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Web.RestEndpoints.EndpointTypeOptions;

/// <summary>
/// Base for a collection of declared endpoints, one collection per resource.
/// </summary>
/// <typeparam name="TBase">The option base every member of this collection derives from.</typeparam>
/// <remarks>
/// One collection per resource rather than per package: the endpoints over a resource are a CRUD
/// set, and the bases already say so through <c>ResourceName</c>. That granularity is what makes a
/// whole resource switchable in one move — skipping a resource takes its endpoints with it and
/// leaves its siblings alone.
///
/// A resource collection can in turn declare itself a member of its domain's collection, giving
/// three levels a host can switch at: one endpoint, one resource, or the whole domain. A child
/// declares the parent with <c>TypeOption</c> plus <c>TypeOptionName</c>; the parent declares
/// nothing and exposes each child as a <see cref="System.Type"/>.
///
/// Members register through a module initializer, not a static constructor — a call such as
/// <c>SomeEndpoints.ByName(name)</c> binds to an inherited static, and C# does not run the derived
/// type's static constructor for that. It is also what lets a host add its own <c>[TypeOption]</c>
/// to a collection it does not own: replacing a packaged endpoint is a <c>SkipRegistration</c> on
/// the original plus a member declared in the host's own assembly.
/// </remarks>
public abstract class EndpointTypeCollectionBase<TBase> : TypeCollectionBase<TBase, IEndpointTypeOption>, IEndpointTypeCollection, IAttachesAtStart
    where TBase : EndpointTypeOptionBase, IEndpointTypeOption
{
    private const string LogCategory = "Fdw.Web.RestEndpoints.EndpointRegistration";

    /// <summary>
    /// Gets the endpoints declared against this collection.
    /// </summary>
    /// <remarks>
    /// Abstract because <c>All()</c> is a generated static on the derived collection and this base
    /// cannot name it. Each concrete collection satisfies this with one line returning its own
    /// <c>All()</c> - the bridge between the generated static surface and the polymorphism a
    /// service type needs to cycle collections it does not name.
    /// </remarks>
    public abstract IEnumerable<IEndpointTypeOption> Members { get; }

    private readonly List<Type> _attachedAtStart = new();

    /// <summary>Gets the domain configuration providers this collection builds, which its Initialize builds and checks at start (FDW-8314).</summary>
    public IReadOnlyList<Type> AttachedAtStart => _attachedAtStart;

    /// <summary>
    /// Declares a domain configuration provider this collection builds in its own phase bodies, set from its constructor. Initialize builds it
    /// from the host, after the members' requirements and after its own and its members' Initialize, and fails with its first refusal when it cannot attach an
    /// implementation or cannot be built (FDW-8314). Analyzer FDW077 asks for the declaration wherever a collection builds a domain provider.
    /// </summary>
    /// <typeparam name="TDomainProvider">The service the provider is registered as.</typeparam>
    /// <remarks>A provider registered only on a condition is declared inside the Registration body, where it is registered, so it is asked for only when it was built.</remarks>
    protected void AttachesAtStart<TDomainProvider>()
        where TDomainProvider : class
    {
        _attachedAtStart.Add(typeof(TDomainProvider));
    }

    // ── The three registration methods, at collection level ─────────────────────────────────────
    // The same shape as the option's, for the same reason one level up: something a whole resource
    // needs — a shared validator, a typed client every one of its endpoints resolves — belongs
    // beside the resource rather than repeated in each member or hoisted into a host.
    //
    // The default bodies are NOT do-nothing. They cycle the members, which is the behaviour a
    // collection exists for; a resource that wants something extra replaces the body and calls
    // the cycle itself.

    /// <summary>Gets the body run during Configure.</summary>
    protected Func<IHostApplicationBuilder, Result<IHostApplicationBuilder>>? ConfigurationMethod { get; private set; }

    /// <summary>Gets the body run during Register.</summary>
    protected Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>>? RegistrationMethod { get; private set; }

    /// <summary>Gets the body run during Initialize.</summary>
    protected Func<IHost, ILoggerFactory?, Result<IHost>>? InitializationMethod { get; private set; }

    /// <summary>
    /// Gets or sets a value indicating whether this whole resource should be passed over.
    /// </summary>
    /// <remarks>
    /// The second of three levels. Set this and every member goes with it, without touching the
    /// members themselves — which is what makes "this resource is broken, turn it off, turn it back
    /// on when it is fixed" a single decision rather than one per endpoint.
    /// </remarks>

    /// <summary>Gets or sets a value indicating whether this whole resource is passed over.</summary>
    /// <remarks>Set this and every member goes with it, without touching the members themselves.</remarks>
    public bool SkipRegistration { get; set; }

    /// <summary>Gets the data store this collection's configuration rows live in.</summary>
    /// <remarks>Virtual so a resource that lives elsewhere says so, rather than the framework
    /// guessing from a name.</remarks>
    /// <summary>Gets the data store this collection's configuration rows live in.</summary>
    /// <remarks>Virtual so a resource that lives elsewhere says so, rather than the framework
    /// guessing from a name.</remarks>
    public virtual string DataStore => PlatformConnection.Name;

    /// <summary>Gets the schema within that store.</summary>
    public virtual string PathName => "web";

    /// <summary>Gets the table within that schema.</summary>
    public virtual string Container => Name;

    /// <summary>Gets or sets a value indicating whether Configure is switched off.</summary>
    /// <remarks>One flag per phase: they are switched off for different reasons, and a single
    /// flag named for one phase silently governing the other two says something false.</remarks>
    public bool SkipConfiguration { get; set; }

    /// <summary>Gets or sets a value indicating whether Initialize is switched off.</summary>
    public bool SkipInitialization { get; set; }

    /// <summary>Tracks each phase as not run, deferred, or run.</summary>
    /// <remarks>
    /// Three states rather than a flag per phase because a phase has three positions, not two: it
    /// has not run, it has been claimed by a host that will run it itself, or it has run. A bool
    /// cannot hold the middle one, and <c>defer</c> is exactly the middle one - which is why the
    /// parameter sat unread here while <see cref="Fdw.Services.Abstractions.IPhaseState"/> already
    /// existed for the collections that do honour it.
    /// </remarks>
    private IPhaseState _configure = PhaseStates.NotRun;
    private IPhaseState _register = PhaseStates.NotRun;
    private IPhaseState _initialize = PhaseStates.NotRun;

    /// <summary>Gets whether Configure has not run, is deferred, or has run.</summary>
    public IPhaseState ConfigureState => _configure;

    /// <summary>Gets whether Register has not run, is deferred, or has run.</summary>
    public IPhaseState RegisterState => _register;

    /// <summary>Gets whether Initialize has not run, is deferred, or has run.</summary>
    public IPhaseState InitializeState => _initialize;

    /// <summary>Gets a value indicating whether Configure has run.</summary>
    /// <remarks>A phase runs once, so a chained body cannot re-cycle members an earlier one
    /// already drove. A deferred phase reads false here: it has been claimed, not run.</remarks>
    public bool Configured => _configure.HasRun;

    /// <summary>Gets a value indicating whether Register has run.</summary>
    public bool Registered => _register.HasRun;

    /// <summary>Gets a value indicating whether Initialize has run.</summary>
    public bool Initialized => _initialize.HasRun;

    /// <summary>Sets the body run during Configure.</summary>
    /// <param name="method">The body.</param>
    public void Configuration(Func<IHostApplicationBuilder, Result<IHostApplicationBuilder>> method)
        => ConfigurationMethod = method;

    /// <summary>Runs <paramref name="method"/> after whatever is already chained.</summary>
    /// <remarks>Prefer this to <see cref="Configuration"/>, which assigns and so discards anything
    /// another contributor already chained. The member cycle is not at risk either way - it lives
    /// in the invoker, and this body runs alongside it rather than instead of it.</remarks>
    /// <param name="method">The body to run after.</param>
    public void AppendConfiguration(Func<IHostApplicationBuilder, Result<IHostApplicationBuilder>> method)
    {
        if (method is null)
        {
            return;
        }

        var existing = ConfigurationMethod;
        if (existing is null)
        {
            ConfigurationMethod = method;
            return;
        }

        ConfigurationMethod = (builder) =>
        {
            var result = existing(builder);
            return !result.HasSucceeded(out _) ? result : method(builder);
        };
    }

    /// <summary>Runs <paramref name="method"/> before whatever is already chained.</summary>
    /// <param name="method">The body to run first.</param>
    public void PrependConfiguration(Func<IHostApplicationBuilder, Result<IHostApplicationBuilder>> method)
    {
        if (method is null)
        {
            return;
        }

        var existing = ConfigurationMethod;
        if (existing is null)
        {
            ConfigurationMethod = method;
            return;
        }

        ConfigurationMethod = (builder) =>
        {
            var result = method(builder);
            return !result.HasSucceeded(out _) ? result : existing(builder);
        };
    }

    /// <summary>Sets the body run during Register.</summary>
    /// <param name="method">The body.</param>
    public void Registration(Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> method)
        => RegistrationMethod = method;

    /// <summary>Runs <paramref name="method"/> after whatever is already chained.</summary>
    /// <remarks>Prefer this to <see cref="Registration"/>, which assigns and so discards anything
    /// another contributor already chained. The member cycle is not at risk either way - it lives
    /// in the invoker, and this body runs alongside it rather than instead of it.</remarks>
    /// <param name="method">The body to run after.</param>
    public void AppendRegistration(Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> method)
    {
        if (method is null)
        {
            return;
        }

        var existing = RegistrationMethod;
        if (existing is null)
        {
            RegistrationMethod = method;
            return;
        }

        RegistrationMethod = (builder, loggerFactory) =>
        {
            var result = existing(builder, loggerFactory);
            return !result.HasSucceeded(out _) ? result : method(builder, loggerFactory);
        };
    }

    /// <summary>Runs <paramref name="method"/> before whatever is already chained.</summary>
    /// <param name="method">The body to run first.</param>
    public void PrependRegistration(Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> method)
    {
        if (method is null)
        {
            return;
        }

        var existing = RegistrationMethod;
        if (existing is null)
        {
            RegistrationMethod = method;
            return;
        }

        RegistrationMethod = (builder, loggerFactory) =>
        {
            var result = method(builder, loggerFactory);
            return !result.HasSucceeded(out _) ? result : existing(builder, loggerFactory);
        };
    }

    /// <summary>Sets the body run during Initialize.</summary>
    /// <param name="method">The body.</param>
    public void Initialization(Func<IHost, ILoggerFactory?, Result<IHost>> method)
        => InitializationMethod = method;

    /// <summary>Runs <paramref name="method"/> after whatever is already chained.</summary>
    /// <remarks>Prefer this to <see cref="Initialization"/>, which assigns and so discards anything
    /// another contributor already chained. The member cycle is not at risk either way - it lives
    /// in the invoker, and this body runs alongside it rather than instead of it.</remarks>
    /// <param name="method">The body to run after.</param>
    public void AppendInitialization(Func<IHost, ILoggerFactory?, Result<IHost>> method)
    {
        if (method is null)
        {
            return;
        }

        var existing = InitializationMethod;
        if (existing is null)
        {
            InitializationMethod = method;
            return;
        }

        InitializationMethod = (host, loggerFactory) =>
        {
            var result = existing(host, loggerFactory);
            return !result.HasSucceeded(out _) ? result : method(host, loggerFactory);
        };
    }

    /// <summary>Runs <paramref name="method"/> before whatever is already chained.</summary>
    /// <param name="method">The body to run first.</param>
    public void PrependInitialization(Func<IHost, ILoggerFactory?, Result<IHost>> method)
    {
        if (method is null)
        {
            return;
        }

        var existing = InitializationMethod;
        if (existing is null)
        {
            InitializationMethod = method;
            return;
        }

        InitializationMethod = (host, loggerFactory) =>
        {
            var result = method(host, loggerFactory);
            return !result.HasSucceeded(out _) ? result : existing(host, loggerFactory);
        };
    }

    /// <summary>
    /// Runs Configure for this resource: its own body if one was set, then every member not skipped.
    /// </summary>
    /// <param name="builder">The host builder.</param>
    /// <param name="loggerFactory">The host's logger factory, when one is available.</param>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
    /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    /// <returns>The builder, or the first failure encountered.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<IHostApplicationBuilder> Configure(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
    {
        if (!force && ((Configured && !ServiceTypePhaseForce.IsForced) || SkipConfiguration))
        {
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        }

        if (defer)
        {
            _configure = PhaseStates.Deferred;
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        }

        // The forced state is carried beside the members' calls for the length of this phase (FDW-9201): a member that has run runs again when the collection's phase was forced.
        using var forced = ServiceTypePhaseForce.Begin(force || ServiceTypePhaseForce.IsForced);

        _configure = PhaseStates.Ran;

        if (ConfigurationMethod is not null)
        {
            var own = ConfigurationMethod(builder);
            if (!own.HasSucceeded(out _))
            {
                return own;
            }
        }

        foreach (var member in Selected(Members))
        {
            var result = member.Configure(builder);
            if (!result.HasSucceeded(out _))
            {
                return result;
            }
        }

        return Result<IHostApplicationBuilder>.Succeeded(builder);
    }

    /// <summary>
    /// Runs Register for this resource: its own body if one was set, then every member not skipped.
    /// </summary>
    /// <param name="builder">The host builder.</param>
        /// <param name="loggerFactory">The logger factory, if the host has one yet.</param>
    /// <returns>The builder, or the first failure encountered.</returns>
    /// <remarks>
    /// This is the phase that reports itself. Register is the only one of the three that changes the
    /// container, so it is the only one where "what did this put in" is a question with an answer —
    /// and the answer is measured, as the service-descriptor delta across each call, rather than
    /// taken from what a body says it registers.
    /// </remarks>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
    /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<IHostApplicationBuilder> Register(
        IHostApplicationBuilder builder,
        ILoggerFactory? loggerFactory = null,
        bool force = false,
        bool defer = false)
    {
        var logger = loggerFactory?.CreateLogger(LogCategory).ForOwner<EndpointTypeCollectionBase<TBase>>() ?? NullLogger<EndpointTypeCollectionBase<TBase>>.Instance;

        if (!force && ((Registered && !ServiceTypePhaseForce.IsForced) || SkipRegistration))
        {
            EndpointRegistrationLog<EndpointTypeCollectionBase<TBase>>.GroupSkipped(logger, Name);
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        }

        if (defer)
        {
            _register = PhaseStates.Deferred;
            EndpointRegistrationLog<EndpointTypeCollectionBase<TBase>>.GroupDeferred(logger, Name, "Register");
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        }

        // The forced state is carried beside the members' calls for the length of this phase (FDW-9201): a member that has run runs again when the collection's phase was forced.
        using var forced = ServiceTypePhaseForce.Begin(force || ServiceTypePhaseForce.IsForced);

        _register = PhaseStates.Ran;

        var groupServiceCount = 0;
        if (RegistrationMethod is not null)
        {
            var beforeGroup = builder.Services.Count;
            var own = RegistrationMethod(builder, loggerFactory);
            if (!own.HasSucceeded(out _))
            {
                return own;
            }

            groupServiceCount = builder.Services.Count - beforeGroup;
        }

        var endpointCount = 0;

        foreach (var member in Members)
        {
            if (member.SkipRegistration)
            {
                EndpointRegistrationLog<EndpointTypeCollectionBase<TBase>>.EndpointSkipped(logger, Name, member.Name);
                continue;
            }

            var beforeMember = builder.Services.Count;
            var result = member.Register(builder, loggerFactory);
            if (!result.HasSucceeded(out _))
            {
                return result;
            }

            EndpointRegistrationLog<EndpointTypeCollectionBase<TBase>>.EndpointRegistered(
                logger,
                Name,
                member.Name,
                builder.Services.Count - beforeMember,
                member.EndpointType.Name);
            endpointCount++;
        }

        EndpointRegistrationLog<EndpointTypeCollectionBase<TBase>>.GroupRegistered(logger, Name, groupServiceCount, endpointCount);
        return Result<IHostApplicationBuilder>.Succeeded(builder);
    }

    /// <summary>
    /// Runs Initialize for this resource: its own body if one was set, then every member not skipped.
    /// </summary>
    /// <param name="host">The built host.</param>
        /// <param name="loggerFactory">The logger factory.</param>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
    /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    /// <returns>The host, or the first failure encountered.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<IHost> Initialize(
        IHost host,
        ILoggerFactory? loggerFactory = null,
        bool force = false,
        bool defer = false)
    {
        if (!force && ((Initialized && !ServiceTypePhaseForce.IsForced) || SkipInitialization))
        {
            return Result<IHost>.Succeeded(host);
        }

        if (defer)
        {
            _initialize = PhaseStates.Deferred;
            return Result<IHost>.Succeeded(host);
        }

        // The routed members' declared requirements, checked together before anything runs (FDW-4657): one failed result names every missing service, each once, so a host fixes them all in
        // one boot. A member the collection does not route (SkipRegistration) is not asked, and the member's own Initialize is not where this is done, so a replaced body is still covered.
        var required = ServiceRequirements.Check(host, loggerFactory, Selected(Members).OfType<IServiceRequirements>().SelectMany(member => member.Requirements), GetType().Name);
        if (!required.HasSucceeded(out _))
        {
            return required;
        }

        // The forced state is carried beside the members' calls for the length of this phase (FDW-9201): a member that has run runs again when the collection's phase was forced.
        using var forced = ServiceTypePhaseForce.Begin(force || ServiceTypePhaseForce.IsForced);

        _initialize = PhaseStates.Ran;

        if (InitializationMethod is not null)
        {
            var own = InitializationMethod(host, loggerFactory);
            if (!own.HasSucceeded(out _))
            {
                return own;
            }
        }

        foreach (var member in Selected(Members))
        {
            var result = member.Initialize(host, loggerFactory);
            if (!result.HasSucceeded(out _))
            {
                return result;
            }
        }

        // The domain providers this collection builds, built and asked for their attaches once its own Initialize and its members' have run, because a provider's factory may need what they set up (FDW-8314, FDW-8391).
        return DomainAttachments.Check(host, loggerFactory, _attachedAtStart, GetType().Name);
    }

    private static IEnumerable<IEndpointTypeOption> Selected(IEnumerable<IEndpointTypeOption>? members)
        => (members ?? []).Where(m => !m.SkipRegistration);
}
