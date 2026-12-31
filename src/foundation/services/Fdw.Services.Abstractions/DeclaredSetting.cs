using System;
using System.Globalization;
using Fdw.Collections;
using Fdw.Results;
using Fdw.ServiceTypes.Logging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.ServiceTypes;

/// <summary>
/// Resolves the tuning settings a type declares that are not timeouts (FDW-4959): a whole number of at least one (a batch size) and a
/// true-or-false choice (a table lock). <see cref="DeclaredSeconds"/> does the same for timeouts.
/// </summary>
/// <remarks>
/// The default is declared in the type's <see cref="IDeclaresDefaults.DeclaredDefaults"/>, a host changes it with
/// <see cref="ServiceTypeDefaults.Override"/> before Register, and the value a configuration states wins over both. Each is read once, in the
/// Register phase of the type that declares it, and handed to the factory that type registers.
/// </remarks>
public static class DeclaredSetting
{
    /// <summary>Resolves a type's whole-number default for a configuration field: the host's override, else the value the type declares.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="option">The type that declares the default.</param>
    /// <param name="field">The configuration property's name.</param>
    /// <param name="logger">The logger of the type registering.</param>
    /// <returns>The number; a failure naming the type and field when none is declared or it is below one.</returns>
    [ReturnsResultCodeRange(61033, 61034)]
    public static Result<int> Count<TOwner>(ITypeOption option, string field, ILogger<TOwner>? logger)
    {
        var log = logger ?? NullLogger<TOwner>.Instance;
        if (!ServiceTypeDefaults.TryResolve(option, field, out var value) || value is not int number)
            return Failure.From(ServiceTypeLog<TOwner>.DeclaredCountNotDeclared(log, option.Name, field));

        return number < 1
            ? Failure.From(ServiceTypeLog<TOwner>.DeclaredCountNotPositive(log, option.Name, field, number))
            : Result<int>.Succeeded(number);
    }

    /// <summary>
    /// Resolves a host-wide whole-number limit a type declares (FDW-7103): the value the host's configuration states at <c>{section}:{field}</c>,
    /// else the host's override, else the value the type declares. Read once, in the Register phase of the type that declares it.
    /// </summary>
    /// <remarks>
    /// <see cref="EffectiveCount"/> takes the value a configuration row states; this takes the value a host states in its own configuration (appsettings,
    /// environment), for a limit that belongs to the host and not to a row: how many rows one read may hold, how large a page may be.
    /// </remarks>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="builder">The host being built, whose configuration is read.</param>
    /// <param name="section">The configuration section the host states the limit in.</param>
    /// <param name="option">The type that declares the default.</param>
    /// <param name="field">The limit's name: the key under <paramref name="section"/> and the key of the type's declared default.</param>
    /// <param name="logger">The logger of the type registering.</param>
    /// <returns>The number; a failure naming the key when the stated text is not a whole number or is below one, or naming the field when none is
    /// stated and none is declared or the default is below one.</returns>
    [ReturnsResultCodeRange(61033, 61034)]
    [ReturnsResultCodeRange(61036, 61037)]
    public static Result<int> ConfiguredCount<TOwner>(IHostApplicationBuilder builder, string section, ITypeOption option, string field, ILogger<TOwner>? logger)
    {
        var log = logger ?? NullLogger<TOwner>.Instance;
        var key = section + ":" + field;
        if (builder.Configuration[key] is not { Length: > 0 } text)
            return Count(option, field, log);

        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var stated))
            return Failure.From(ServiceTypeLog<TOwner>.StatedCountNotANumber(log, option.Name, key, text));

        return stated < 1
            ? Failure.From(ServiceTypeLog<TOwner>.StatedCountNotPositive(log, option.Name, key, stated))
            : Result<int>.Succeeded(stated);
    }

    /// <summary>Resolves a type's limit default for a configuration field: the host's override, else the value the type declares. Zero is a limit that means none.</summary>
    /// <remarks>
    /// <see cref="Count"/> refuses a number below one, which is right for a batch size and wrong for a limit that may be left off (FDW-8303 states its limits the same
    /// way: a whole number, 0 meaning no limit), so a limit is read here and never as a count. No code states a cap in its place.
    /// </remarks>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="option">The type that declares the default.</param>
    /// <param name="field">The limit's name.</param>
    /// <param name="logger">The logger of the type registering.</param>
    /// <returns>The limit, 0 meaning none; a failure naming the type and field when none is declared or it is below zero.</returns>
    [ReturnsResultCodes(61033, 61049)]
    public static Result<long> Limit<TOwner>(ITypeOption option, string field, ILogger<TOwner>? logger)
    {
        var log = logger ?? NullLogger<TOwner>.Instance;
        if (!ServiceTypeDefaults.TryResolve(option, field, out var value) || !TryWhole(value, out var number))
            return Failure.From(ServiceTypeLog<TOwner>.DeclaredCountNotDeclared(log, option.Name, field));

        return number < 0
            ? Failure.From(ServiceTypeLog<TOwner>.DeclaredLimitNegative(log, option.Name, field, number))
            : Result<long>.Succeeded(number);
    }

    /// <summary>
    /// Resolves a host-wide limit a type declares (FDW-8981): the value the host's configuration states at <c>{section}:{field}</c>, else the host's override, else
    /// the value the type declares; zero means no limit. Read once, in the Register phase of the type that declares it.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="builder">The host being built, whose configuration is read.</param>
    /// <param name="section">The configuration section the host states the limit in.</param>
    /// <param name="option">The type that declares the default.</param>
    /// <param name="field">The limit's name: the key under <paramref name="section"/> and the key of the type's declared default.</param>
    /// <param name="logger">The logger of the type registering.</param>
    /// <returns>The limit, 0 meaning none; a failure naming the key when the stated text is not a whole number or is below zero, or naming the field when none
    /// is stated and none is declared or the default is below zero.</returns>
    [ReturnsResultCodes(61033)]
    [ReturnsResultCodeRange(61049, 61051)]
    public static Result<long> ConfiguredLimit<TOwner>(IHostApplicationBuilder builder, string section, ITypeOption option, string field, ILogger<TOwner>? logger)
    {
        var log = logger ?? NullLogger<TOwner>.Instance;
        var key = section + ":" + field;
        if (builder.Configuration[key] is not { Length: > 0 } text)
            return Limit(option, field, log);

        if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var stated))
            return Failure.From(ServiceTypeLog<TOwner>.StatedLimitNotANumber(log, option.Name, key, text));

        return stated < 0
            ? Failure.From(ServiceTypeLog<TOwner>.StatedLimitNegative(log, option.Name, key, stated))
            : Result<long>.Succeeded(stated);
    }

    // A declared whole number is an int or a long, whichever the type or the host's override wrote.
    private static bool TryWhole(object? value, out long number)
    {
        if (value is int whole)
        {
            number = whole;
            return true;
        }

        if (value is long wide)
        {
            number = wide;
            return true;
        }

        number = 0;
        return false;
    }

    /// <summary>
    /// Resolves a host-wide true-or-false setting a type declares (FDW-6901): the value the host's configuration states at <c>{section}:{field}</c>,
    /// else the host's override, else the value the type declares. Read once, in the Register phase that uses it.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="builder">The host being built, whose configuration is read.</param>
    /// <param name="section">The configuration section the host states the setting in.</param>
    /// <param name="option">The type that declares the default.</param>
    /// <param name="field">The setting's name: the key under <paramref name="section"/> and the key of the type's declared default.</param>
    /// <param name="logger">The logger of the type registering.</param>
    /// <returns>The choice; a failure naming the key when the stated text is neither true nor false, or naming the field when none is stated and
    /// none is declared.</returns>
    [ReturnsResultCodes(61035, 61047)]
    public static Result<bool> ConfiguredFlag<TOwner>(IHostApplicationBuilder builder, string section, ITypeOption option, string field, ILogger<TOwner>? logger)
    {
        var log = logger ?? NullLogger<TOwner>.Instance;
        var key = section + ":" + field;
        if (builder.Configuration[key] is not { Length: > 0 } text)
            return Flag(option, field, log);

        return bool.TryParse(text, out var stated)
            ? Result<bool>.Succeeded(stated)
            : Failure.From(ServiceTypeLog<TOwner>.StatedFlagNotTrueOrFalse(log, option.Name, key, text));
    }

    /// <summary>Resolves a type's name default for a configuration field (which option of a collection applies): the host's override, else the
    /// value the type declares (FDW-6901).</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="option">The type that declares the default.</param>
    /// <param name="field">The configuration property's name.</param>
    /// <param name="logger">The logger of the type registering.</param>
    /// <returns>The name; a failure naming the type and field when none is declared or the declared one is blank.</returns>
    [ReturnsResultCodes(61048)]
    public static Result<string> Name<TOwner>(ITypeOption option, string field, ILogger<TOwner>? logger)
    {
        return ServiceTypeDefaults.TryResolve(option, field, out var value) && value is string { Length: > 0 } name
            ? Result<string>.Succeeded(name)
            : Failure.From(ServiceTypeLog<TOwner>.DeclaredNameNotDeclared(logger ?? NullLogger<TOwner>.Instance, option.Name, field));
    }

    /// <summary>
    /// Resolves a host-wide name setting a type declares (FDW-6901): the value the host's configuration states at <c>{section}:{field}</c>, else
    /// the host's override, else the value the type declares. The caller checks the name is one of the options it chooses among.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="builder">The host being built, whose configuration is read.</param>
    /// <param name="section">The configuration section the host states the setting in.</param>
    /// <param name="option">The type that declares the default.</param>
    /// <param name="field">The setting's name: the key under <paramref name="section"/> and the key of the type's declared default.</param>
    /// <param name="logger">The logger of the type registering.</param>
    /// <returns>The name; a failure naming the field when none is stated and none is declared.</returns>
    [ReturnsResultCodes(61048)]
    public static Result<string> ConfiguredName<TOwner>(IHostApplicationBuilder builder, string section, ITypeOption option, string field, ILogger<TOwner>? logger)
    {
        return builder.Configuration[section + ":" + field] is { Length: > 0 } stated
            ? Result<string>.Succeeded(stated)
            : Name(option, field, logger);
    }

    /// <summary>Resolves a type's true-or-false default for a configuration field: the host's override, else the value the type declares.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="option">The type that declares the default.</param>
    /// <param name="field">The configuration property's name.</param>
    /// <param name="logger">The logger of the type registering.</param>
    /// <returns>The choice; a failure naming the type and field when none is declared.</returns>
    [ReturnsResultCodes(61035)]
    public static Result<bool> Flag<TOwner>(ITypeOption option, string field, ILogger<TOwner>? logger)
    {
        return ServiceTypeDefaults.TryResolve(option, field, out var value) && value is bool flag
            ? Result<bool>.Succeeded(flag)
            : Failure.From(ServiceTypeLog<TOwner>.DeclaredFlagNotDeclared(logger ?? NullLogger<TOwner>.Instance, option.Name, field));
    }

    /// <summary>Gives the whole number a configuration takes: the number it states, or else the default its type declared.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="stated">The number the configuration states, or null when it states none. A stated number below one is refused.</param>
    /// <param name="declared">The type's resolved default (<see cref="Count"/>), or null when the factory was built without its type.</param>
    /// <param name="typeName">The type, as its option names it.</param>
    /// <param name="field">The configuration property's name.</param>
    /// <param name="logger">The logger of the factory building it.</param>
    /// <returns>The number; a failure naming the type and field when the stated number is below one, or none is stated and none was declared.</returns>
    [ReturnsResultCodes(61033, 61036)]
    public static Result<int> EffectiveCount<TOwner>(int? stated, int? declared, string typeName, string field, ILogger<TOwner>? logger)
    {
        var log = logger ?? NullLogger<TOwner>.Instance;
        if (stated is { } own)
            return own < 1
                ? Failure.From(ServiceTypeLog<TOwner>.StatedCountNotPositive(log, typeName, field, own))
                : Result<int>.Succeeded(own);

        return declared is { } typeDefault
            ? Result<int>.Succeeded(typeDefault)
            : Failure.From(ServiceTypeLog<TOwner>.DeclaredCountNotDeclared(log, typeName, field));
    }

    /// <summary>Gives the true-or-false choice a configuration takes: the one it states, or else the default its type declared.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="stated">The choice the configuration states, or null when it states none.</param>
    /// <param name="declared">The type's resolved default (<see cref="Flag"/>), or null when the factory was built without its type.</param>
    /// <param name="typeName">The type, as its option names it.</param>
    /// <param name="field">The configuration property's name.</param>
    /// <param name="logger">The logger of the factory building it.</param>
    /// <returns>The choice; a failure naming the type and field when none is stated and none was declared.</returns>
    [ReturnsResultCodes(61035)]
    public static Result<bool> EffectiveFlag<TOwner>(bool? stated, bool? declared, string typeName, string field, ILogger<TOwner>? logger)
    {
        if (stated is { } own)
            return Result<bool>.Succeeded(own);

        return declared is { } typeDefault
            ? Result<bool>.Succeeded(typeDefault)
            : Failure.From(ServiceTypeLog<TOwner>.DeclaredFlagNotDeclared(logger ?? NullLogger<TOwner>.Instance, typeName, field));
    }
}
