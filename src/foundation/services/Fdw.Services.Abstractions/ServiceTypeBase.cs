using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Fdw.Abstractions;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Configuration;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.ServiceTypes.Logging;
using Fdw.ServiceTypes.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.ServiceTypes;

/// <summary>
/// Base class for every service type option. A service type declares what its kind IS — the service,
/// factory and configuration types — and carries the three methods that register it.
/// </summary>
/// <typeparam name="TService">The service interface or class type.</typeparam>
/// <typeparam name="TFactory">The factory type for creating service instances.</typeparam>
/// <typeparam name="TConfiguration">The configuration type for the service.</typeparam>
/// <remarks>
/// Three generic parameters, and no tier above or below them: a provider fills its own factory
/// registry, so an option never needs a typed provider parameter to hand one to.
/// </remarks>
public abstract class ServiceTypeBase<TService, TFactory, TConfiguration>
    : GuidTypeOptionBase<IServiceType<Guid>>,
      IServiceType<Guid, TService, TFactory, TConfiguration>,
      IServiceType,
      IDeclaresDefaults,
      IServiceRequirements,
      IAttachesAtStart
    where TService : IGenericService
    where TConfiguration : class, IGenericConfiguration
    where TFactory : IServiceFactory<TService, TConfiguration>
{
    /// <summary>Gets the name of this service type — its discriminator within the collection.</summary>
    [TypeLookup("ByName")]
    public new string Name => base.Name;

    /// <summary>Gets the service interface implementations must satisfy.</summary>
    // Not a [TypeLookup]: every option in a collection shares one ServiceType, so a 1:1 lookup collides.
    public Type ServiceType => typeof(TService);

    /// <summary>Gets the factory type for creating service instances.</summary>
    public Type FactoryType => typeof(TFactory);

    /// <summary>Gets the configuration type this service reads.</summary>
    public Type ConfigurationType => typeof(TConfiguration);

    /// <summary>Gets the tuning defaults this type declares for its configuration, by property name (FDW-3823); none unless a domain or type declares them.</summary>
    /// <remarks>
    /// Why a virtual member and not a constructor parameter: the generated NotFound sentinel calls the base constructor and can only pass
    /// null for a parameter it cannot default (FDW-2931); a virtual member keeps this empty answer for it.
    /// </remarks>
    public virtual IReadOnlyDictionary<string, object> DeclaredDefaults => NoDeclaredDefaults;

    private static readonly IReadOnlyDictionary<string, object> NoDeclaredDefaults = new Dictionary<string, object>(StringComparer.Ordinal);

    /// <summary>The connection this type's configuration is read from.</summary>
    /// <remarks>
    /// Read from the host's declaration each time it is asked for, not captured when the option is built: an option is
    /// constructed by a module initializer, before any host has read its <c>configurationSchema.json</c>, so there is no
    /// name to capture yet. Each base passes the holder it reads (<c>PlatformConnection</c>, <c>ServerConnection</c>,
    /// <c>AuthConnection</c>); a type that passes none has no connection of its own and this is empty.
    /// </remarks>
    public string DataStore => _dataStore is null ? string.Empty : _dataStore();

    private readonly Func<string>? _dataStore;

    /// <inheritdoc />
    /// <remarks>
    /// Named PathName and not Path: a member called Path shadows <see cref="System.IO.Path"/> inside
    /// the declaring type, so <c>Path.Combine(...)</c> there resolves to this string and fails to
    /// compile in a way that reads as nonsense.
    /// </remarks>
    public string PathName { get; }

    /// <inheritdoc />
    public string Container { get; }

    // ── The three registration methods ──────────────────────────────────────────────────────────
    // Each one is a func holding the body, a gerund that sets it, and a method that invokes it. The
    // author of a service type sets its funcs in the constructor; a host can replace one afterwards.
    //
    // Defaults are set HERE, in the declaration, so a func is never null and the invoker never guards.
    //

    private IPhaseState _configure = PhaseStates.NotRun;
    private IPhaseState _register = PhaseStates.NotRun;
    private IPhaseState _initialize = PhaseStates.NotRun;

    private readonly List<ServiceRequirement> _requirements = new();

    /// <summary>Gets the services this service type needs registered (FDW-4588).</summary>
    public IReadOnlyList<ServiceRequirement> Requirements => _requirements;

    /// <summary>
    /// Declares a service this service type needs registered, set from its constructor. Its collection's Initialize fails, with <paramref name="message"/>, when the built host has no registration
    /// for it (FDW-4588).
    /// </summary>
    /// <typeparam name="TRequired">The service that must be registered.</typeparam>
    /// <param name="message">The coded message for the service being absent: a <c>[MessageLogging]</c> method, passed as a method group.</param>
    /// <remarks>
    /// Why on the option and not the collection: a host that never attached this option is not asked for the service. The requirement stays with the option when a host replaces its Initialization body.
    /// </remarks>
    protected void Requires<TRequired>(Func<ILogger<ServiceRequirement>, IGenericMessage> message)
    {
        _requirements.Add(new ServiceRequirement(typeof(TRequired), message));
    }

    private readonly List<Type> _attachedAtStart = new();

    /// <summary>Gets the domain configuration providers this service type builds, which its collection builds and checks at start (FDW-8314).</summary>
    public IReadOnlyList<Type> AttachedAtStart => _attachedAtStart;

    /// <summary>
    /// Declares a domain configuration provider this service type builds, set from its constructor. Its collection's Initialize builds it from the
    /// host, after the collection's own Initialize body, and fails with the provider's first refusal when it cannot attach an implementation, or when it cannot be built (FDW-8314).
    /// </summary>
    /// <typeparam name="TDomainProvider">The service the provider is registered as.</typeparam>
    /// <remarks>
    /// Why: a domain attaches its implementations where its provider is built, mostly inside a registration factory that cannot return the attach's
    /// result. Without this a refused attach is found only at the domain's first save or read. Analyzer FDW077 asks for the declaration wherever a
    /// service type builds a domain provider. Like <see cref="Requires{TRequired}"/>, it is not asked of a host that never attached this option, nor when this option's Register did not run.
    /// A provider registered only on a condition is declared inside the Registration body, where it is registered, so it is asked for only when it was built.
    /// </remarks>
    protected void AttachesAtStart<TDomainProvider>()
        where TDomainProvider : class
    {
        _attachedAtStart.Add(typeof(TDomainProvider));
    }

    /// <summary>Gets whether Configure has not run, is deferred, or has run.</summary>
    /// <remarks>
    /// A phase runs once. Idempotence is what makes chaining safe: a body appended by one contributor
    /// cannot re-run what an earlier one already did, however many times a phase is invoked.
    /// </remarks>
    public IPhaseState ConfigureState => _configure;

    /// <summary>Gets whether Register has not run, is deferred, or has run.</summary>
    public IPhaseState RegisterState => _register;

    /// <summary>Gets whether Initialize has not run, is deferred, or has run.</summary>
    public IPhaseState InitializeState => _initialize;

    /// <summary>Gets a value indicating whether Configure has run.</summary>
    public bool Configured => _configure.HasRun;

    /// <summary>Gets a value indicating whether Register has run.</summary>
    public bool Registered => _register.HasRun;

    /// <summary>Gets a value indicating whether Initialize has run.</summary>
    public bool Initialized => _initialize.HasRun;


    /// <summary>
    /// Sets the body this service type runs during Configure — the phase that binds settings from configuration, before any service is registered.
    /// </summary>
    /// <remarks>
    /// This is the call a <c>[Implementation]</c> or <c>[ServiceTypeCollection]</c> class makes, and
    /// the only one it should need. A phase holds one body and the class declaring the phase owns that
    /// body outright, so setting it states what this service type contributes rather than overwriting
    /// somebody's work. Reach for <see cref="AppendConfiguration"/> or <see cref="PrependConfiguration"/> only from
    /// OUTSIDE the declaring class, to customise a service type this code did not author — used from
    /// inside it, they are STC001.
    /// </remarks>
    /// <param name="method">The body this phase runs.</param>
    public void Configuration(Func<IHostApplicationBuilder, Result<IHostApplicationBuilder>> method)
    {
        if (method is null)
        {
            ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.PhaseBodyNull(NullLogger<ServiceTypeBase<TService, TFactory, TConfiguration>>.Instance, Name, "Configure", nameof(method));
            return;
        }

        ConfigurationMethod = method;
    }

    /// <summary>
    /// Runs <paramref name="method"/> after the body already installed, for adding to a service type
    /// declared somewhere else.
    /// </summary>
    /// <remarks>
    /// Use this from OUTSIDE the declaring class — a host or package extending a service type it did not
    /// author, which cannot edit that type's own body and must not silently drop it. Inside the class that
    /// declares the phase it is an error (STC001): the class owns its phase, so it says what it contributes
    /// with <see cref="Configuration"/>, and where it genuinely needs another func to run too, it captures that
    /// func in a local and calls it at the point in the body where it belongs — visible, ordered, and
    /// debuggable, rather than nested behind a call that reads as though nothing else is there.
    /// </remarks>
    /// <param name="method">The body to run after the one already installed.</param>
    public void AppendConfiguration(Func<IHostApplicationBuilder, Result<IHostApplicationBuilder>> method)
    {
        if (method is null)
        {
            ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.PhaseBodyNull(NullLogger<ServiceTypeBase<TService, TFactory, TConfiguration>>.Instance, Name, "Configure", nameof(method));
            return;
        }

        var existing = ConfigurationMethod;
        ConfigurationMethod = (builder) =>
        {
            var result = existing(builder);
            return !result.HasSucceeded(out _) ? result : method(builder);
        };
    }

    /// <summary>
    /// Runs <paramref name="method"/> before the body already installed, for adding to a service type
    /// declared somewhere else.
    /// </summary>
    /// <remarks>
    /// The ordering counterpart to <see cref="AppendConfiguration"/>, and governed by the same rule: use it from
    /// OUTSIDE the declaring class, where the added wiring has to be in place before that type's own body
    /// runs. Inside the class that declares the phase it is an error (STC001), and from a base class in the
    /// middle of the chain it is STC002 — a base prepending here leaves every derived type unable to set its
    /// own body without silently discarding this one. Wiring that every option of a domain needs belongs in
    /// the collection's Register, where the option set is already in hand.
    /// </remarks>
    /// <param name="method">The body to run before the one already installed.</param>
    public void PrependConfiguration(Func<IHostApplicationBuilder, Result<IHostApplicationBuilder>> method)
    {
        if (method is null)
        {
            ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.PhaseBodyNull(NullLogger<ServiceTypeBase<TService, TFactory, TConfiguration>>.Instance, Name, "Configure", nameof(method));
            return;
        }

        var existing = ConfigurationMethod;
        ConfigurationMethod = (builder) =>
        {
            var result = method(builder);
            return !result.HasSucceeded(out _) ? result : existing(builder);
        };
    }

    /// <summary>
    /// Sets the body this service type runs during Register — the phase that puts services into the container, before the host is built.
    /// </summary>
    /// <remarks>
    /// This is the call a <c>[Implementation]</c> or <c>[ServiceTypeCollection]</c> class makes, and
    /// the only one it should need. A phase holds one body and the class declaring the phase owns that
    /// body outright, so setting it states what this service type contributes rather than overwriting
    /// somebody's work. Reach for <see cref="AppendRegistration"/> or <see cref="PrependRegistration"/> only from
    /// OUTSIDE the declaring class, to customise a service type this code did not author — used from
    /// inside it, they are STC001.
    /// </remarks>
    /// <param name="method">The body this phase runs.</param>
    /// <param name="filePath">Compiler-supplied path of the file this call is written in; do not pass it.</param>
    /// <param name="lineNumber">Compiler-supplied line this call is written on; do not pass it.</param>
    /// <param name="memberName">Compiler-supplied name of the member this call is written in; do not pass it.</param>
    public void Registration(
        Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> method,
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0,
        [CallerMemberName] string memberName = "")
    {
        if (method is null)
        {
            ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.PhaseBodyNull(NullLogger<ServiceTypeBase<TService, TFactory, TConfiguration>>.Instance, Name, "Register", nameof(method));
            return;
        }

        _registrationSegments = 1;
        var origin = Origin(filePath, lineNumber, memberName);
        RegistrationMethod = (builder, loggerFactory) =>
            RunRegistrationSegment(builder, loggerFactory, method, origin);
    }

    /// <summary>
    /// Runs <paramref name="method"/> after the body already installed, for adding to a service type
    /// declared somewhere else.
    /// </summary>
    /// <remarks>
    /// Use this from OUTSIDE the declaring class — a host or package extending a service type it did not
    /// author, which cannot edit that type's own body and must not silently drop it. Inside the class that
    /// declares the phase it is an error (STC001): the class owns its phase, so it says what it contributes
    /// with <see cref="Registration"/>, and where it genuinely needs another func to run too, it captures that
    /// func in a local and calls it at the point in the body where it belongs — visible, ordered, and
    /// debuggable, rather than nested behind a call that reads as though nothing else is there.
    /// </remarks>
    /// <param name="method">The body to run after the one already installed.</param>
    /// <param name="filePath">Compiler-supplied path of the file this call is written in; do not pass it.</param>
    /// <param name="lineNumber">Compiler-supplied line this call is written on; do not pass it.</param>
    /// <param name="memberName">Compiler-supplied name of the member this call is written in; do not pass it.</param>
    public void AppendRegistration(
        Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> method,
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0,
        [CallerMemberName] string memberName = "")
    {
        if (method is null)
        {
            ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.PhaseBodyNull(NullLogger<ServiceTypeBase<TService, TFactory, TConfiguration>>.Instance, Name, "Register", nameof(method));
            return;
        }

        _registrationSegments++;
        var origin = Origin(filePath, lineNumber, memberName);
        var existing = RegistrationMethod;
        RegistrationMethod = (builder, loggerFactory) =>
        {
            var result = existing(builder, loggerFactory);
            return !result.HasSucceeded(out _) ? result : RunRegistrationSegment(builder, loggerFactory, method, origin);
        };
    }

    /// <summary>
    /// Runs <paramref name="method"/> before the body already installed, for adding to a service type
    /// declared somewhere else.
    /// </summary>
    /// <remarks>
    /// The ordering counterpart to <see cref="AppendRegistration"/>, and governed by the same rule: use it from
    /// OUTSIDE the declaring class, where the added wiring has to be in place before that type's own body
    /// runs. Inside the class that declares the phase it is an error (STC001), and from a base class in the
    /// middle of the chain it is STC002 — a base prepending here leaves every derived type unable to set its
    /// own body without silently discarding this one. Wiring that every option of a domain needs belongs in
    /// the collection's Register, where the option set is already in hand.
    /// </remarks>
    /// <param name="method">The body to run before the one already installed.</param>
    /// <param name="filePath">Compiler-supplied path of the file this call is written in; do not pass it.</param>
    /// <param name="lineNumber">Compiler-supplied line this call is written on; do not pass it.</param>
    /// <param name="memberName">Compiler-supplied name of the member this call is written in; do not pass it.</param>
    public void PrependRegistration(
        Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> method,
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0,
        [CallerMemberName] string memberName = "")
    {
        if (method is null)
        {
            ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.PhaseBodyNull(NullLogger<ServiceTypeBase<TService, TFactory, TConfiguration>>.Instance, Name, "Register", nameof(method));
            return;
        }

        _registrationSegments++;
        var origin = Origin(filePath, lineNumber, memberName);
        var existing = RegistrationMethod;
        RegistrationMethod = (builder, loggerFactory) =>
        {
            var result = RunRegistrationSegment(builder, loggerFactory, method, origin);
            return !result.HasSucceeded(out _) ? result : existing(builder, loggerFactory);
        };
    }

    /// <summary>
    /// Sets the body this service type runs during Initialize — the phase that runs against the built host, where the container can be resolved from.
    /// </summary>
    /// <remarks>
    /// This is the call a <c>[Implementation]</c> or <c>[ServiceTypeCollection]</c> class makes, and
    /// the only one it should need. A phase holds one body and the class declaring the phase owns that
    /// body outright, so setting it states what this service type contributes rather than overwriting
    /// somebody's work. Reach for <see cref="AppendInitialization"/> or <see cref="PrependInitialization"/> only from
    /// OUTSIDE the declaring class, to customise a service type this code did not author — used from
    /// inside it, they are STC001.
    /// </remarks>
    /// <param name="method">The body this phase runs.</param>
    /// <param name="filePath">Compiler-supplied path of the file this call is written in; do not pass it.</param>
    /// <param name="lineNumber">Compiler-supplied line this call is written on; do not pass it.</param>
    /// <param name="memberName">Compiler-supplied name of the member this call is written in; do not pass it.</param>
    public void Initialization(
        Func<IHost, ILoggerFactory?, Result<IHost>> method,
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0,
        [CallerMemberName] string memberName = "")
    {
        if (method is null)
        {
            ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.PhaseBodyNull(NullLogger<ServiceTypeBase<TService, TFactory, TConfiguration>>.Instance, Name, "Initialize", nameof(method));
            return;
        }

        _initializationSegments = 1;
        var origin = Origin(filePath, lineNumber, memberName);
        InitializationMethod = (host, loggerFactory) =>
            RunInitializationSegment(host, loggerFactory, method, origin);
    }

    /// <summary>
    /// Runs <paramref name="method"/> after the body already installed, for adding to a service type
    /// declared somewhere else.
    /// </summary>
    /// <remarks>
    /// Use this from OUTSIDE the declaring class — a host or package extending a service type it did not
    /// author, which cannot edit that type's own body and must not silently drop it. Inside the class that
    /// declares the phase it is an error (STC001): the class owns its phase, so it says what it contributes
    /// with <see cref="Initialization"/>, and where it genuinely needs another func to run too, it captures that
    /// func in a local and calls it at the point in the body where it belongs — visible, ordered, and
    /// debuggable, rather than nested behind a call that reads as though nothing else is there.
    /// </remarks>
    /// <param name="method">The body to run after the one already installed.</param>
    /// <param name="filePath">Compiler-supplied path of the file this call is written in; do not pass it.</param>
    /// <param name="lineNumber">Compiler-supplied line this call is written on; do not pass it.</param>
    /// <param name="memberName">Compiler-supplied name of the member this call is written in; do not pass it.</param>
    public void AppendInitialization(
        Func<IHost, ILoggerFactory?, Result<IHost>> method,
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0,
        [CallerMemberName] string memberName = "")
    {
        if (method is null)
        {
            ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.PhaseBodyNull(NullLogger<ServiceTypeBase<TService, TFactory, TConfiguration>>.Instance, Name, "Initialize", nameof(method));
            return;
        }

        _initializationSegments++;
        var origin = Origin(filePath, lineNumber, memberName);
        var existing = InitializationMethod;
        InitializationMethod = (host, loggerFactory) =>
        {
            var result = existing(host, loggerFactory);
            return !result.HasSucceeded(out _) ? result : RunInitializationSegment(host, loggerFactory, method, origin);
        };
    }

    /// <summary>
    /// Runs <paramref name="method"/> before the body already installed, for adding to a service type
    /// declared somewhere else.
    /// </summary>
    /// <remarks>
    /// The ordering counterpart to <see cref="AppendInitialization"/>, and governed by the same rule: use it from
    /// OUTSIDE the declaring class, where the added wiring has to be in place before that type's own body
    /// runs. Inside the class that declares the phase it is an error (STC001), and from a base class in the
    /// middle of the chain it is STC002 — a base prepending here leaves every derived type unable to set its
    /// own body without silently discarding this one. Wiring that every option of a domain needs belongs in
    /// the collection's Register, where the option set is already in hand.
    /// </remarks>
    /// <param name="method">The body to run before the one already installed.</param>
    /// <param name="filePath">Compiler-supplied path of the file this call is written in; do not pass it.</param>
    /// <param name="lineNumber">Compiler-supplied line this call is written on; do not pass it.</param>
    /// <param name="memberName">Compiler-supplied name of the member this call is written in; do not pass it.</param>
    public void PrependInitialization(
        Func<IHost, ILoggerFactory?, Result<IHost>> method,
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0,
        [CallerMemberName] string memberName = "")
    {
        if (method is null)
        {
            ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.PhaseBodyNull(NullLogger<ServiceTypeBase<TService, TFactory, TConfiguration>>.Instance, Name, "Initialize", nameof(method));
            return;
        }

        _initializationSegments++;
        var origin = Origin(filePath, lineNumber, memberName);
        var existing = InitializationMethod;
        InitializationMethod = (host, loggerFactory) =>
        {
            var result = RunInitializationSegment(host, loggerFactory, method, origin);
            return !result.HasSucceeded(out _) ? result : existing(host, loggerFactory);
        };
    }


    // ── Segment bookkeeping ─────────────────────────────────────────────────────────────────────

    private int _registrationSegments = 1;
    private int _initializationSegments = 1;
    private int _registrationRunPosition;
    private int _initializationRunPosition;

    /// <summary>Names the call site that installed a phase segment.</summary>
    private static string Origin(string filePath, int lineNumber, string memberName) =>
        $"{memberName} at {System.IO.Path.GetFileName(filePath)}:{lineNumber}";

    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(segment))]
    private Result<IHostApplicationBuilder> RunRegistrationSegment(
        IHostApplicationBuilder builder,
        ILoggerFactory? loggerFactory,
        Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> segment,
        string origin)
    {
        var logger = loggerFactory?.CreateLogger(GetType()).ForOwner<ServiceTypeBase<TService, TFactory, TConfiguration>>() ?? NullLogger<ServiceTypeBase<TService, TFactory, TConfiguration>>.Instance;
        var position = ++_registrationRunPosition;

        ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.PhaseSegmentRunning(logger, Name, "Register", position, _registrationSegments, origin);
        var result = segment(builder, loggerFactory);

        if (result.HasSucceeded(out _))
            ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.PhaseSegmentSucceeded(logger, Name, "Register", position, _registrationSegments, origin);

        return result;
    }

    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(segment))]
    private Result<IHost> RunInitializationSegment(
        IHost host,
        ILoggerFactory? loggerFactory,
        Func<IHost, ILoggerFactory?, Result<IHost>> segment,
        string origin)
    {
        var logger = loggerFactory?.CreateLogger(GetType()).ForOwner<ServiceTypeBase<TService, TFactory, TConfiguration>>() ?? NullLogger<ServiceTypeBase<TService, TFactory, TConfiguration>>.Instance;
        var position = ++_initializationRunPosition;

        ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.PhaseSegmentRunning(logger, Name, "Initialize", position, _initializationSegments, origin);
        var result = segment(host, loggerFactory);

        if (result.HasSucceeded(out _))
            ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.PhaseSegmentSucceeded(logger, Name, "Initialize", position, _initializationSegments, origin);

        return result;
    }

    // ── The bodies themselves ───────────────────────────────────────────────────────────────────

    /// <summary>Gets this option's Configure body.</summary>
    protected Func<IHostApplicationBuilder, Result<IHostApplicationBuilder>> ConfigurationMethod { get; private set; }
        = static builder => Result<IHostApplicationBuilder>.Succeeded(builder);

    /// <summary>Gets this option's Register body.</summary>
    protected Func<IHostApplicationBuilder, ILoggerFactory?, Result<IHostApplicationBuilder>> RegistrationMethod { get; private set; }
        = static (builder, loggerFactory) => Result<IHostApplicationBuilder>.Succeeded(builder);

    /// <summary>Gets this option's Initialize body.</summary>
    /// <remarks>
    /// Why the host and not its <see cref="IServiceProvider"/>: an option whose initialization needs
    /// something the host owns — a middleware stage, an endpoint route — could not say so through a
    /// bare provider, because the host is not resolvable from the container it built. It had to be
    /// wired by hand at the composition root instead, far from the option that required it, where
    /// nothing connects the two. Taking the host means the requirement is stated by the option that
    /// has it. <c>host.Services</c> is the same provider this used to receive.
    /// </remarks>
    protected Func<IHost, ILoggerFactory?, Result<IHost>> InitializationMethod { get; private set; }
        = static (host, loggerFactory) => Result<IHost>.Succeeded(host);


    /// <inheritdoc />
    /// <remarks>
    /// The collection that collects this option — <c>ConnectionTypes</c> and the rest — is written by
    /// <c>ServiceTypeCollectionGenerator</c> from the <c>[ServiceTypeCollection]</c> attribute, not by
    /// hand. It is that generated collect which calls this, in the order the log line reports.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<IHostApplicationBuilder> Configure(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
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

        var result = RunPhase(loggerFactory, "Configure", ServiceTypePhaseSequence.Configure,
            () => ConfigurationMethod(builder));
        if (result.IsFailure)
        {
            return result;
        }

        _configure = PhaseStates.Ran;
        return result;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Called by the generated collection's phase-2 collect. Where the collection declares a
    /// <c>ProviderType</c>, the generated part registers that provider independently of this call.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<IHostApplicationBuilder> Register(
        IHostApplicationBuilder builder,
        ILoggerFactory? loggerFactory = null,
        bool force = false,
        bool defer = false)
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

        _registrationRunPosition = 0;
        var result = RunPhase(loggerFactory, "Register", ServiceTypePhaseSequence.Register,
            () => RegistrationMethod(builder, loggerFactory));
        if (result.IsFailure)
        {
            return result;
        }

        _register = PhaseStates.Ran;
        return result;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Called by the generated collection's phase-3 collect, after the host has been built.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<IHost> Initialize(IHost host, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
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

        _initializationRunPosition = 0;
        var result = RunPhase(loggerFactory, "Initialize", ServiceTypePhaseSequence.Initialize,
            () => InitializationMethod(host, loggerFactory));
        if (result.IsFailure)
        {
            return result;
        }

        _initialize = PhaseStates.Ran;
        return result;
    }

    [ReturnsResultCodes(61012)]
    [ReturnsCodesOfArgument(nameof(body))]
    private Result<T> RunPhase<T>(
        ILoggerFactory? loggerFactory,
        string phase,
        ServiceTypePhaseSequence sequence,
        Func<Result<T>> body)
    {
        var logger = loggerFactory?.CreateLogger(GetType()).ForOwner<ServiceTypeBase<TService, TFactory, TConfiguration>>() ?? NullLogger<ServiceTypeBase<TService, TFactory, TConfiguration>>.Instance;
        var ordinal = sequence.NextOption();
        ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.OptionPhaseCustom(logger, Name, phase, ordinal, sequence.CurrentCollectionName, ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.PhaseDocumentation);

        try
        {
            var result = body();

            if (result.HasSucceeded(out _))
                ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.OptionPhaseSucceeded(logger, Name, phase, ordinal, sequence.CurrentCollectionName);
            else
                ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.OptionPhaseReportedFailure(
                    logger, Name, phase, ordinal, sequence.CurrentCollectionName, result.CurrentMessage ?? string.Empty);

            return result;
        }
        catch (Exception ex)
        {
            ServiceTypeLog<ServiceTypeBase<TService, TFactory, TConfiguration>>.OptionPhaseFailed(logger, ex, Name, phase, ordinal, sequence.CurrentCollectionName, "chained");
            return Failure.From(ServiceTypeResultCodes.ByName("OptionPhaseFailed"), logger,
                ResultDetails.Create("OptionName", Name)
                    .With("Phase", phase)
                    .With("Ordinal", ordinal)
                    .With("CollectionName", sequence.CurrentCollectionName)
                    .With("Implementation", "chained")
                    .With("ErrorMessage", ex.Message));
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ServiceTypeBase{TService, TFactory, TConfiguration}"/> class.
    /// </summary>
    /// <param name="name">The name of this service type.</param>
    /// <param name="sectionName">The configuration section name for appsettings.json.</param>
    /// <param name="displayName">The display name for this service type.</param>
    /// <param name="description">The description of what this service type provides.</param>
    /// <param name="category">The category of the service type.</param>
    /// <param name="defaultDataStoreName">Reads the DataStore name for this type's configuration provider from the host's declaration, when it is asked for; <see langword="null"/> when the type has no connection of its own.</param>
    /// <param name="defaultPathName">The default path (schema) name for this type's configuration provider.</param>
    /// <param name="defaultContainerName">The default container (table) name for this type's configuration command.</param>
    protected ServiceTypeBase(
        string name,
        string sectionName,
        string displayName,
        string description,
        string? category = null,
        Func<string>? defaultDataStoreName = null,
        string defaultPathName = "",
        string defaultContainerName = "")
        : base(name, sectionName, displayName, description, category)
    {
        _dataStore = defaultDataStoreName;
        PathName = defaultPathName;
        Container = defaultContainerName;
    }
}
