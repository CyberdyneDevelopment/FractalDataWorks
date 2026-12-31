using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Results;
using Fdw.ServiceTypes.Logging;
using Fdw.ServiceTypes.Results;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Abstractions;

namespace Fdw.Collections;

/// <summary>
/// Base class for ServiceType collections: the registry of a domain's options, and the three
/// registration phases over them.
/// </summary>
/// <typeparam name="TBase">The base type for all options in this collection.</typeparam>
/// <typeparam name="TInterface">The interface that all options implement.</typeparam>
/// <remarks>
/// The registry itself is typed to <see cref="IServiceTypeRegistration"/>, not <typeparamref name="TInterface"/>:
/// an option implements its collection's NON-generic marker (e.g. <c>IConnectionType</c>) plus its own
/// closed generic form, so requiring the collection's generic TInterface here would reject every option.
/// The generated lookups cast Options to TInterface where the typed view is actually needed.
/// </remarks>
/// <remarks>
/// <para>
/// Modelled on <c>PlatformServices</c>: a registry filled by <c>[ModuleInitializer]</c> as each option's
/// assembly loads, frozen on first read, with the three phases as aggregate static entry points.
/// </para>
/// <para>
/// Static state on a generic base is per-closed-generic, so every collection gets its own registry and
/// its own funcs — the statics closed over <c>ConnectionTypeBase</c> are a different set from those
/// closed over any other domain's base. That is what lets one base serve every collection.
/// </para>
/// </remarks>
public abstract class ServiceTypeCollectionBase<TBase, TInterface>
    where TBase : class
    where TInterface : class, IServiceTypeRegistration
{
    private static readonly object _gate = new();

    // Pre-freeze staging. Written only by [ModuleInitializer] RegisterMember() calls, which the CLR
    // guarantees complete before Main() and thus before anything can trigger the freeze.
    private static readonly List<IServiceTypeRegistration> _pending = new();

    // Why keyed on the option's type and not its Id: members are service types (Guid ids) and endpoint
    // collections (int ids), and both ids are derived from the option's type, so the type is the one key
    // they share. One registration per option type is what the check has always meant.
    private static readonly HashSet<Type> _registeredTypes = new();

    private static IServiceTypeRegistration[] _frozenOptions = Array.Empty<IServiceTypeRegistration>();
    private static volatile bool _frozen;

    /// <summary>
    /// Gets the concrete collection type's own name, when the generator supplied one.
    /// </summary>
    /// <remarks>
    /// Statics are not polymorphic in C#, so code running here in the shared base has no way to ask
    /// "which derived class called me" -- <c>typeof(TInterface).Name</c> is the only name this class
    /// can compute on its own, and for a collection whose TBase and TInterface are the same shared
    /// marker (e.g. Endpoints closes both over IEndpointTypeCollection), that name says nothing about
    /// which concrete collection is actually running. <c>ServiceTypeCollectionGenerator</c>
    /// closes the gap by emitting a field initializer into the generated partial that calls
    /// <see cref="RegisterCollectionTypeName"/> with the concrete class's own name -- field
    /// initializers run for every partial declaration of a type, so this is set before the type's own
    /// static constructor (and so before any phase can run) regardless of which file declares it.
    /// </remarks>
    protected static string? CollectionTypeName { get; private set; }

    /// <summary>
    /// Records this collection's own concrete type name. Called from a source-generated field
    /// initializer -- see <see cref="CollectionTypeName"/> for why that is the only place that can
    /// hand the base class this information.
    /// </summary>
    /// <param name="name">The concrete collection class's own name.</param>
    /// <returns><paramref name="name"/>, so the call can be a field initializer expression.</returns>
    protected static string RegisterCollectionTypeName(string name)
    {
        CollectionTypeName = name;
        return name;
    }

    /// <summary>
    /// Gets the label every phase log line names itself by: the concrete collection's own name
    /// alongside the shared interface it collects, or just the interface name when no concrete name
    /// was registered (a collection whose generator predates this, or one built by hand).
    /// </summary>
    private static string CollectionName => CollectionTypeName is { Length: > 0 } concrete
        ? $"{concrete} ({typeof(TInterface).Name})"
        : typeof(TInterface).Name;

    /// <summary>
    /// Gets or sets a value indicating whether this collection's real membership is tracked by a
    /// sibling collection instead of its own native <c>[TypeOption]</c>/<c>[ServiceTypeOption]</c>
    /// surface.
    /// </summary>
    /// <remarks>
    /// A collection whose members live in other packages cannot declare this collection as their
    /// parent (a <c>[TypeOption]</c> parent/child pair emits a partial class onto the parent, and a
    /// partial cannot span assemblies) -- it joins a plain <c>TypeCollection</c> instead and this
    /// collection's own phase bodies read that TypeCollection's <c>All()</c>. For a collection built
    /// this way, <see cref="Options"/> is empty forever, by design, not because a package reference is
    /// missing -- so <see cref="ServiceTypeLog{T}.CollectionPhaseNoOptions"/>'s warning is never
    /// informative here and would fire on every single run. Set this from the collection's static
    /// constructor to log <see cref="ServiceTypeLog{T}.CollectionPhaseMembersElsewhere"/> instead.
    /// </remarks>
    protected static bool NativeMembersUnused { get; set; }

    /// <summary>
    /// Adds an option to this collection. Called from a generated <c>[ModuleInitializer]</c> before <c>Main</c>:
    /// by the collection's own assembly for the options declared beside it, and by the HOST's generated
    /// initializer for options in the assemblies the host references. The host's initializer exists only when the
    /// host references <c>Fdw.Registration.SourceGenerators</c>; without it a referenced package registers nothing.
    /// </summary>
    /// <param name="option">The option to register.</param>
    public static void RegisterMember(IServiceTypeRegistration option)
    {
        lock (_gate)
        {
            if (!_registeredTypes.Add(option.GetType()))
                return;

            if (_frozen)
            {
                _registeredTypes.Remove(option.GetType());
                throw new InvalidOperationException(
                    $"The {typeof(TInterface).Name} collection was already read; registering '{option.Name}' now would be invisible to it.");
            }

            _pending.Add(option);
        }
    }

    /// <summary>Gets every registered option, freezing the collection on first call.</summary>
    protected static IServiceTypeRegistration[] Options
    {
        get
        {
            EnsureFrozen();
            return _frozenOptions;
        }
    }

    private static void EnsureFrozen()
    {
        if (_frozen)
            return;

        lock (_gate)
        {
            if (_frozen)
                return;

            _frozenOptions = _pending.ToArray();
            _frozen = true;
        }
    }

    // ── Configure, Register, Initialize ─────────────────────────────────────────────────────────
    // Each is a func holding the body, a gerund that replaces it, and a verb that invokes it.
    //
    // The defaults are set HERE, in the declaration, so a func is never null and the verb never has to
    // guard. They are static lambdas over static members, which a static field initializer may do —
    // an instance initializer could not, because a lambda touching Options would capture `this`.
    //
    // Each default calls the same method on every option in this collection.


    private static Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> _configurationFunc
        = static (builder, loggerFactory) =>
        {
            foreach (var option in Options)
            {
                var result = option.Configure(builder, loggerFactory);
                if (result.IsFailure || result.IsCancelled)
                    return Stop<IHostApplicationBuilder>(loggerFactory, "Configure", option, result.WithoutValue());
            }

            return Result<IHostApplicationBuilder>.Succeeded(builder);
        };

    private static Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> _registerFunc
        = static (builder, loggerFactory) =>
        {
            foreach (var option in Options)
            {
                var result = option.Register(builder, loggerFactory);
                if (result.IsFailure || result.IsCancelled)
                    return Stop<IHostApplicationBuilder>(loggerFactory, "Register", option, result.WithoutValue());
            }

            return Result<IHostApplicationBuilder>.Succeeded(builder);
        };

    private static Func<IHost, ILoggerFactory?, Result<IHost>> _initializationFunc
        = static (host, loggerFactory) =>
        {
            foreach (var option in Options)
            {
                var result = option.Initialize(host, loggerFactory);
                if (result.IsFailure || result.IsCancelled)
                    return Stop<IHost>(loggerFactory, "Initialize", option, result.WithoutValue());
            }

            return Result<IHost>.Succeeded(host);
        };

    // Why a cancel stops the phase too (FDW-8864, r739 FDW072): a cancelled option is passed up as its cancel, not run past to the next option.
    [ReturnsResultCodes(91010)]
    [ReturnsCodesOfArgument(nameof(unsuccessful))]
    private static Result<T> Stop<T>(
        ILoggerFactory? loggerFactory,
        string phase,
        IServiceTypeRegistration option,
        Result unsuccessful)
    {
        ServiceTypeLog<ServiceTypeCollectionBase<TBase, TInterface>>.CollectionPhaseStopped(
            loggerFactory?.CreateLogger(typeof(TInterface)).ForOwner<ServiceTypeCollectionBase<TBase, TInterface>>() ?? NullLogger<ServiceTypeCollectionBase<TBase, TInterface>>.Instance,
            CollectionName, phase, option.Name, unsuccessful.CurrentMessage ?? string.Empty);

        return unsuccessful.PassUp<T>();
    }

    // ── Which body is installed ─────────────────────────────────────────────────────────────────
    // Set by the gerund setters, read by the invokers, so each phase can say at Info whether the
    // framework's body or an application's replacement is the one about to run.
    //

    /// <summary>Gets a value indicating whether an application replaced this collection's Configure body.</summary>
    protected static bool ConfigurationIsCustom { get; private set; }

    /// <summary>Gets a value indicating whether an application replaced this collection's Register body.</summary>
    protected static bool RegistrationIsCustom { get; private set; }

    /// <summary>Gets a value indicating whether an application replaced this collection's Initialize body.</summary>
    protected static bool InitializationIsCustom { get; private set; }

    /// <summary>Gets this collection's Configure body.</summary>
    /// <summary>Gets a value indicating whether Configure has run.</summary>
    /// <remarks>
    /// Per closed generic, like everything else static here: each collection tracks its own phases,
    /// and a phase runs once so that a chained body cannot re-cycle members an earlier one already did.
    /// </remarks>
    private static IPhaseState _configure = PhaseStates.NotRun;
    private static IPhaseState _register = PhaseStates.NotRun;
    private static IPhaseState _initialize = PhaseStates.NotRun;

    /// <summary>Gets whether Configure has not run, is deferred, or has run.</summary>
    public static IPhaseState ConfigureState => _configure;

    /// <summary>Gets whether Register has not run, is deferred, or has run.</summary>
    public static IPhaseState RegisterState => _register;

    /// <summary>Gets whether Initialize has not run, is deferred, or has run.</summary>
    public static IPhaseState InitializeState => _initialize;

    /// <summary>Gets a value indicating whether Configure has run.</summary>
    public static bool Configured => _configure.HasRun;

    /// <summary>Gets a value indicating whether Register has run.</summary>
    public static bool Registered => _register.HasRun;

    /// <summary>Gets a value indicating whether Initialize has run.</summary>
    public static bool Initialized => _initialize.HasRun;

    /// <summary>Gets this collection's Configure body.</summary>
    protected static Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> ConfigurationFunc => _configurationFunc;

    /// <summary>Gets this collection's Register body.</summary>
    protected static Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> RegisterFunc => _registerFunc;

    // The services this collection itself needs registered (FDW-4588), set from the concrete collection's static constructor beside its phase bodies.
    private static readonly List<ServiceRequirement> _requirements = new();

    /// <summary>
    /// Declares a service this collection needs registered. Its Initialize fails, with <paramref name="message"/>, when the built host has no registration for it (FDW-4588).
    /// </summary>
    /// <typeparam name="TRequired">The service that must be registered.</typeparam>
    /// <param name="message">The coded message for the service being absent: the collection's own <c>[MessageLogging]</c> method, passed as a method group.</param>
    /// <remarks>
    /// The check is wrapped around whatever Initialize body is current, so a host that replaces, appends or prepends a body is still checked. It asks the container whether a registration
    /// exists and never resolves the service, so it does not depend on the order the domains registered or initialized in. The options this collection holds declare their own requirements the same way
    /// (<c>ServiceTypeBase.Requires</c>), and a requirement of an option that was never attached is never asked for.
    /// </remarks>
    protected static void Requires<TRequired>(Func<ILogger<ServiceRequirement>, IGenericMessage> message)
    {
        lock (_gate)
            _requirements.Add(new ServiceRequirement(typeof(TRequired), message));
    }

    // The services this collection needs registered only while a condition holds (FDW-9498), set from the concrete collection's static constructor.
    private static readonly List<(Func<IHost, bool> Applies, ServiceRequirement Requirement)> _conditionalRequirements = new();

    /// <summary>
    /// Declares a service this collection needs registered only while <paramref name="applies"/> holds, such as a part of the collection a host can leave out (FDW-9498). Its Initialize
    /// fails, with <paramref name="message"/>, when the condition holds and the built host has no registration for the service; when the condition does not hold the service is not asked for.
    /// </summary>
    /// <typeparam name="TRequired">The service that must be registered while the condition holds.</typeparam>
    /// <param name="applies">Whether the requirement applies, asked when Initialize runs: read from what the collection's Register did or from the options it declares.</param>
    /// <param name="message">The coded message for the service being absent: the collection's own <c>[MessageLogging]</c> method, passed as a method group.</param>
    /// <remarks>It is checked with the requirements <see cref="Requires{TRequired}"/> declares, around whatever Initialize body is current, so a host that replaces a body is still checked.</remarks>
    protected static void RequiresWhen<TRequired>(Func<bool> applies, Func<ILogger<ServiceRequirement>, IGenericMessage> message)
    {
        lock (_gate)
            _conditionalRequirements.Add((_ => applies(), new ServiceRequirement(typeof(TRequired), message)));
    }

    /// <summary>
    /// Declares a service this collection needs registered only while <paramref name="applies"/> holds for the host being initialized (FDW-9929). Its Initialize fails, with
    /// <paramref name="message"/>, when the condition holds for that host and it has no registration for the service; when the condition does not hold the service is not asked for.
    /// </summary>
    /// <typeparam name="TRequired">The service that must be registered while the condition holds.</typeparam>
    /// <param name="applies">Whether the requirement applies to this host, asked when Initialize runs: read from what this host's own Register put in its services, never from a flag the last Register left in the process, which another host built in the same process can change.</param>
    /// <param name="message">The coded message for the service being absent: the collection's own <c>[MessageLogging]</c> method, passed as a method group.</param>
    /// <remarks>It is checked with the requirements <see cref="Requires{TRequired}"/> declares, around whatever Initialize body is current, so a host that replaces a body is still checked.</remarks>
    protected static void RequiresWhen<TRequired>(Func<IHost, bool> applies, Func<ILogger<ServiceRequirement>, IGenericMessage> message)
    {
        lock (_gate)
            _conditionalRequirements.Add((applies, new ServiceRequirement(typeof(TRequired), message)));
    }

    // The body Initialize runs: the declared requirements first, then the current Initialize func, then the declared domain providers built and their attaches asked for (FDW-8314,
    // FDW-8391). The providers are asked after the func because a provider's factory may need what the func sets up, and only of the options whose Register ran.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result<IHost> CheckRequirementsThenInitialize(IHost host, ILoggerFactory? loggerFactory)
    {
        ServiceRequirement[] own;
        (Func<IHost, bool> Applies, ServiceRequirement Requirement)[] conditional;
        lock (_gate)
        {
            own = _requirements.ToArray();
            conditional = _conditionalRequirements.ToArray();
        }

        var checkedHost = ServiceRequirements.Check(
            host,
            loggerFactory,
            own.Concat(conditional.Where(declared => declared.Applies(host)).Select(declared => declared.Requirement))
                .Concat(Options.OfType<IServiceRequirements>().SelectMany(option => option.Requirements)),
            CollectionName);
        if (!checkedHost.HasSucceeded(out _))
            return checkedHost;

        var initialized = _initializationFunc(host, loggerFactory);
        if (!initialized.HasSucceeded(out _))
            return initialized;

        Type[] ownDomains;
        lock (_gate)
            ownDomains = _attachedAtStart.ToArray();

        var attached = DomainAttachments.Check(host, loggerFactory, ownDomains.Concat(Options.OfType<IAttachesAtStart>().Where(option => option.Registered).SelectMany(option => option.AttachedAtStart)), CollectionName);
        return !attached.HasSucceeded(out _) ? attached : initialized;
    }

    // The domain configuration providers this collection itself builds (FDW-8314), set from the concrete collection's static constructor beside its phase bodies.
    private static readonly List<Type> _attachedAtStart = new();

    /// <summary>
    /// Declares a domain configuration provider this collection builds in its own phase bodies. Initialize builds it from the host, after the
    /// requirements and after the Initialize body, and fails with its first refusal when it cannot attach an implementation or cannot be built (FDW-8314, FDW-8391).
    /// </summary>
    /// <typeparam name="TDomainProvider">The service the provider is registered as.</typeparam>
    /// <remarks>
    /// The options this collection holds declare their own the same way (<c>ServiceTypeBase.AttachesAtStart</c>), and an option that was never
    /// attached, or whose Register did not run, is not asked. Analyzer FDW077 asks for the declaration wherever a collection builds a domain provider.
    /// A provider registered only on a condition is declared inside the Registration body, where it is registered, so it is asked for only when it was built.
    /// </remarks>
    protected static void AttachesAtStart<TDomainProvider>()
        where TDomainProvider : class
    {
        lock (_gate)
            _attachedAtStart.Add(typeof(TDomainProvider));
    }

    /// <summary>Gets this collection's Initialize body.</summary>
    protected static Func<IHost, ILoggerFactory?, Result<IHost>> InitializationFunc => _initializationFunc;


    /// <summary>Runs <paramref name="method"/> after whatever is already chained.</summary>
    /// <remarks>
    /// Prefer this to <see cref="Configuration"/>, which assigns and so discards the member cycle this
    /// collection starts with, along with anything another contributor added.
    /// </remarks>
    /// <param name="method">The body to run after.</param>
    public static void AppendConfiguration(Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> method)
    {
        if (method is null)
        {
            return;
        }

        var existing = _configurationFunc;
        _configurationFunc = (builder, loggerFactory) =>
        {
            var result = existing(builder, loggerFactory);
            return !result.HasSucceeded(out _) ? result : method(builder, loggerFactory);
        };
    }

    /// <summary>Runs <paramref name="method"/> before whatever is already chained.</summary>
    /// <param name="method">The body to run first.</param>
    public static void PrependConfiguration(Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> method)
    {
        if (method is null)
        {
            return;
        }

        var existing = _configurationFunc;
        _configurationFunc = (builder, loggerFactory) =>
        {
            var result = method(builder, loggerFactory);
            return !result.HasSucceeded(out _) ? result : existing(builder, loggerFactory);
        };
    }

    /// <summary>Replaces this collection's Configure body. Call before Configure runs.</summary>
    /// <param name="method">The replacement delegate.</param>
    public static void Configuration(Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> method)
    {
        _configurationFunc = method;
        ConfigurationIsCustom = true;
    }


    /// <summary>Runs <paramref name="method"/> after whatever is already chained.</summary>
    /// <remarks>
    /// Prefer this to <see cref="Registration"/>, which assigns and so discards the member cycle this
    /// collection starts with, along with anything another contributor added.
    /// </remarks>
    /// <param name="method">The body to run after.</param>
    public static void AppendRegistration(Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> method)
    {
        if (method is null)
        {
            return;
        }

        var existing = _registerFunc;
        _registerFunc = (builder, loggerFactory) =>
        {
            var result = existing(builder, loggerFactory);
            return !result.HasSucceeded(out _) ? result : method(builder, loggerFactory);
        };
    }

    /// <summary>Runs <paramref name="method"/> before whatever is already chained.</summary>
    /// <param name="method">The body to run first.</param>
    public static void PrependRegistration(Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> method)
    {
        if (method is null)
        {
            return;
        }

        var existing = _registerFunc;
        _registerFunc = (builder, loggerFactory) =>
        {
            var result = method(builder, loggerFactory);
            return !result.HasSucceeded(out _) ? result : existing(builder, loggerFactory);
        };
    }

    /// <summary>Replaces this collection's Register body. Call before Register runs.</summary>
    /// <param name="method">The replacement delegate.</param>
    public static void Registration(Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> method)
    {
        _registerFunc = method;
        RegistrationIsCustom = true;
    }


    /// <summary>Runs <paramref name="method"/> after whatever is already chained.</summary>
    /// <remarks>
    /// Prefer this to <see cref="Initialization"/>, which assigns and so discards the member cycle this
    /// collection starts with, along with anything another contributor added.
    /// </remarks>
    /// <param name="method">The body to run after.</param>
    public static void AppendInitialization(Func<IHost, ILoggerFactory?, Result<IHost>> method)
    {
        if (method is null)
        {
            return;
        }

        var existing = _initializationFunc;
        _initializationFunc = (host, loggerFactory) =>
        {
            var result = existing(host, loggerFactory);
            return !result.HasSucceeded(out _) ? result : method(host, loggerFactory);
        };
    }

    /// <summary>Runs <paramref name="method"/> before whatever is already chained.</summary>
    /// <param name="method">The body to run first.</param>
    public static void PrependInitialization(Func<IHost, ILoggerFactory?, Result<IHost>> method)
    {
        if (method is null)
        {
            return;
        }

        var existing = _initializationFunc;
        _initializationFunc = (host, loggerFactory) =>
        {
            var result = method(host, loggerFactory);
            return !result.HasSucceeded(out _) ? result : existing(host, loggerFactory);
        };
    }

    /// <summary>Replaces this collection's Initialize body. Call before Initialize runs.</summary>
    /// <param name="method">The replacement delegate.</param>
    public static void Initialization(Func<IHost, ILoggerFactory?, Result<IHost>> method)
    {
        _initializationFunc = method;
        InitializationIsCustom = true;
    }

    /// <summary>Binds each option's configuration.</summary>
    /// <param name="builder">The host application builder.</param>
    /// <param name="loggerFactory">The host's logger factory, when one is available.</param>
    /// <returns>The builder, for chaining.</returns>
    /// <remarks>
    /// The <c>xxxTypes</c> class this is called on — <c>ConnectionTypes</c>, <c>SecretManagerTypes</c>
    /// and the rest — is written by <c>ServiceTypeCollectionGenerator</c> from the
    /// <c>[ServiceTypeCollection]</c> attribute, not by hand. <c>ConnectionTypes.Configure(builder)</c>
    /// binds to this inherited static; the generated part supplies the registry contents and the typed
    /// lookups.
    /// </remarks>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
    /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<IHostApplicationBuilder> Configure(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
    {
        if (!force && !ServiceTypePhaseForce.IsForced && _configure.HasRun)
        {
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        }

        if (defer)
        {
            _configure = PhaseStates.Deferred;
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        }

        var phaseResult = RunPhase(builder, loggerFactory, "Configure", force, ConfigurationIsCustom,
            ServiceTypePhaseSequence.Configure, _configurationFunc);
        if (phaseResult.IsFailure)
        {
            return phaseResult;
        }

        _configure = PhaseStates.Ran;
        return phaseResult;
    }

    /// <summary>Each option registers its factory and configuration provider.</summary>
    /// <param name="builder">The host application builder.</param>
    /// <param name="loggerFactory">The host's logger factory, when one is available.</param>
    /// <returns>The builder, for chaining.</returns>
    /// <remarks>
    /// The <c>xxxTypes</c> class this is called on is written by <c>ServiceTypeCollectionGenerator</c>
    /// from the <c>[ServiceTypeCollection]</c> attribute, not by hand. Where that attribute names a
    /// <c>ProviderType</c>, the generated part registers the provider into DI around this call, so the
    /// provider is wired whether or not an application replaced the option collect.
    /// </remarks>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
        /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<IHostApplicationBuilder> Register(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
    {
        if (!force && !ServiceTypePhaseForce.IsForced && _register.HasRun)
        {
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        }

        if (defer)
        {
            _register = PhaseStates.Deferred;
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        }

        var phaseResult = RunPhase(builder, loggerFactory, "Register", force, RegistrationIsCustom,
            ServiceTypePhaseSequence.Register, _registerFunc);
        if (phaseResult.IsFailure)
        {
            return phaseResult;
        }

        _register = PhaseStates.Ran;
        return phaseResult;
    }

    /// <summary>Post-Build initialization.</summary>
    /// <param name="host">The built host. Its <c>Services</c> is the provider this phase used to take.</param>
    /// <param name="loggerFactory">The host's logger factory, when one is available.</param>
    /// <returns>The host, for chaining.</returns>
    /// <remarks>
    /// The <c>xxxTypes</c> class this is called on is written by <c>ServiceTypeCollectionGenerator</c>
    /// from the <c>[ServiceTypeCollection]</c> attribute, not by hand.
    /// </remarks>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
        /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<IHost> Initialize(IHost host, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
    {
        if (!force && !ServiceTypePhaseForce.IsForced && _initialize.HasRun)
        {
            return Result<IHost>.Succeeded(host);
        }

        if (defer)
        {
            _initialize = PhaseStates.Deferred;
            return Result<IHost>.Succeeded(host);
        }

        var phaseResult = RunPhase(host, loggerFactory, "Initialize", force, InitializationIsCustom,
            ServiceTypePhaseSequence.Initialize, CheckRequirementsThenInitialize);
        if (phaseResult.IsFailure)
        {
            return phaseResult;
        }

        _initialize = PhaseStates.Ran;
        return phaseResult;
    }

    [ReturnsResultCodes(61011)]
    [ReturnsCodesOfArgument(nameof(body))]
    private static Result<T> RunPhase<T>(
        T subject,
        ILoggerFactory? loggerFactory,
        string phase,
        bool force,
        bool isCustom,
        ServiceTypePhaseSequence sequence,
        Func<T, ILoggerFactory?, Result<T>> body)
    {
        var logger = loggerFactory?.CreateLogger(typeof(TInterface)).ForOwner<ServiceTypeCollectionBase<TBase, TInterface>>()
            ?? NullLogger<ServiceTypeCollectionBase<TBase, TInterface>>.Instance;
        using var pass = sequence.BeginCollection(CollectionName, out var position);
        var implementation = isCustom ? "custom" : "default";

        if (isCustom)
            ServiceTypeLog<ServiceTypeCollectionBase<TBase, TInterface>>.CollectionPhaseCustom(logger, CollectionName, phase, position, ServiceTypeLog<ServiceTypeCollectionBase<TBase, TInterface>>.PhaseDocumentation);
        else
            ServiceTypeLog<ServiceTypeCollectionBase<TBase, TInterface>>.CollectionPhaseDefault(logger, CollectionName, phase, position, ServiceTypeLog<ServiceTypeCollectionBase<TBase, TInterface>>.PhaseDocumentation);

        try
        {
            // The forced state is carried beside the body for its length (FDW-9201): the defaults hand it to the options, and a replaced or wrapped body reads it from the same place.
            // A phase run inside a forced one stays forced, as the endpoint collection base and ServiceTypeBase read it: a forced phase exists so a second builder gets every service again.
            using var forced = ServiceTypePhaseForce.Begin(force || ServiceTypePhaseForce.IsForced);
            var result = body(subject, loggerFactory);

            if (result.HasSucceeded(out _))
            {
                if (Options.Length == 0)
                {
                    if (NativeMembersUnused)
                        ServiceTypeLog<ServiceTypeCollectionBase<TBase, TInterface>>.CollectionPhaseMembersElsewhere(logger, CollectionName, phase, position);
                    else
                        ServiceTypeLog<ServiceTypeCollectionBase<TBase, TInterface>>.CollectionPhaseNoOptions(logger, CollectionName, phase, position);
                }
                else
                    ServiceTypeLog<ServiceTypeCollectionBase<TBase, TInterface>>.CollectionPhaseSucceeded(logger, CollectionName, phase, position, Options.Length);
            }

            return result;
        }
        catch (Exception ex)
        {
            ServiceTypeLog<ServiceTypeCollectionBase<TBase, TInterface>>.CollectionPhaseFailed(logger, ex, CollectionName, phase, position, implementation);
            return Failure.From(ServiceTypeResultCodes.ByName("CollectionPhaseFailed"), logger,
                ResultDetails.Create("CollectionName", CollectionName)
                    .With("Phase", phase)
                    .With("Sequence", position)
                    .With("Implementation", implementation)
                    .With("ErrorMessage", ex.Message));
        }
    }
}
