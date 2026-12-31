using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// What a request declares it acts on with <see cref="AuthorizationTargetAttribute"/> (FDW-9650): each declaration of a request type, the check that
/// stops the host on one that cannot be honoured, and the target values a bound request states. One reading for the registration check and for
/// <see cref="AuthorizationTargetPreProcessor"/>.
/// </summary>
public static class AuthorizationTargets
{
    // The property types a target is read from, alone, nullable, or as the elements of a collection.
    private static readonly HashSet<Type> ScalarTypes = [typeof(string), typeof(Guid), typeof(int), typeof(long)];

    private static readonly ConcurrentDictionary<Type, IReadOnlyList<(PropertyInfo? Property, string Declared, AuthorizationTargetAttribute Target)>> Declarations = new();

    /// <summary>
    /// What a request type declares: each public property marked (on the type or a base class), and each mark on the class with the property it
    /// sets. <c>Property</c> is null when a class mark sets no property, or one the type does not have; <c>Declared</c> is the property's name as
    /// declared.
    /// </summary>
    /// <param name="requestType">The request type.</param>
    /// <returns>Each declaration; none when the type declares none.</returns>
    public static IReadOnlyList<(PropertyInfo? Property, string Declared, AuthorizationTargetAttribute Target)> Of(Type requestType)
        => Declarations.GetOrAdd(requestType, type =>
        [
            .. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .SelectMany(property => Attribute.GetCustomAttributes(property, typeof(AuthorizationTargetAttribute), inherit: true)
                    .Cast<AuthorizationTargetAttribute>()
                    .Select(target => ((PropertyInfo?)property, property.Name, target))),
            .. type.GetCustomAttributes<AuthorizationTargetAttribute>(inherit: true)
                .Select(target => (OwnProperty(type, target.Property), target.Property ?? string.Empty, target)),
        ]);

    /// <summary>
    /// The request type an endpoint binds: the first type argument of the <c>FastEndpoints.Endpoint&lt;TRequest, TResponse&gt;</c> it derives from,
    /// or null for a type that is no such endpoint.
    /// </summary>
    /// <param name="endpointType">The endpoint class.</param>
    /// <returns>The request type, or null.</returns>
    public static Type? RequestTypeOf(Type endpointType)
    {
        for (var type = endpointType; type is not null; type = type.BaseType)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(FastEndpoints.Endpoint<,>))
            {
                return type.GenericTypeArguments[0];
            }
        }

        return null;
    }

    /// <summary>
    /// Checks an endpoint's declarations at registration: each declared type is in <see cref="AuthorizationDetailTypes"/>, each declared kind is in <see cref="AuthorizationTargetKinds"/>, a class mark sets a
    /// property the request has, and each property can be read as targets. An endpoint that binds no request declares nothing.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="endpointType">The endpoint class.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success, or a failure whose Critical message says which declaration cannot be honoured.</returns>
    [ReturnsResultCodeRange(91001, 91004)]
    public static Result CheckEndpoint<TOwner>(Type endpointType, ILogger<TOwner> logger)
        => RequestTypeOf(endpointType) is { } requestType ? Check(requestType, logger) : Result.Succeeded();

    /// <summary>Checks a request type's declarations; see <see cref="CheckEndpoint"/>.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="requestType">The request type.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success, or a failure whose Critical message says which declaration cannot be honoured.</returns>
    [ReturnsResultCodeRange(91001, 91004)]
    public static Result Check<TOwner>(Type requestType, ILogger<TOwner> logger)
    {
        foreach (var (property, declared, target) in Of(requestType))
        {
            if (property is null)
            {
                return Failure.From(AuthorizationTargetLog<TOwner>.PropertyMissing(logger, requestType.Name, target.Type, declared));
            }

            if (ReferenceEquals(AuthorizationDetailTypes.ByName(target.Type), AuthorizationDetailTypes.NotFound))
            {
                return Failure.From(AuthorizationTargetLog<TOwner>.TypeUnknown(
                    logger, requestType.Name, property.Name, target.Type, string.Join(", ", AuthorizationDetailTypes.All().Select(known => known.Name))));
            }

            if (target.Kind is not null && ReferenceEquals(AuthorizationTargetKinds.ByName(target.Kind), AuthorizationTargetKinds.NotFound))
            {
                return Failure.From(AuthorizationTargetLog<TOwner>.KindUnknown(
                    logger, requestType.Name, property.Name, target.Kind, string.Join(", ", AuthorizationTargetKinds.All().Select(known => known.Name))));
            }

            if (!Readable(property.PropertyType))
            {
                return Failure.From(AuthorizationTargetLog<TOwner>.PropertyUnreadable(
                    logger, requestType.Name, property.Name, target.Type, property.PropertyType.Name));
            }
        }

        return Result.Succeeded();
    }

    /// <summary>
    /// The targets a bound request states: one for each value of each declared property, each element of a collection on its own. A property that
    /// holds nothing (null, an empty collection) states one target with an empty value, which the check refuses unless the declaration is <see cref="AuthorizationTargetAttribute.Optional"/> (FDW-9716), when the check skips it.
    /// </summary>
    /// <param name="request">The bound request.</param>
    /// <returns>Each target: its detail type, the property declared, its value and the kind that resolves it (null: matched as it is), and whether the declaration is optional.</returns>
    public static IReadOnlyList<(string Type, string Property, string Value, string? Kind, bool Optional)> Read(object request)
    {
        var targets = new List<(string Type, string Property, string Value, string? Kind, bool Optional)>();
        foreach (var (property, declared, target) in Of(request.GetType()))
        {
            var values = Values(property?.GetValue(request));
            if (values.Count == 0)
            {
                targets.Add((target.Type, declared, string.Empty, target.Kind, target.Optional));
                continue;
            }

            targets.AddRange(values.Select(value => (target.Type, declared, value, target.Kind, target.Optional)));
        }

        return targets;
    }

    private static PropertyInfo? OwnProperty(Type type, string? name)
        => string.IsNullOrWhiteSpace(name) ? null : type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);

    private static List<string> Values(object? value)
    {
        if (value is null)
        {
            return [];
        }

        if (value is not string && value is IEnumerable many)
        {
            return [.. many.Cast<object?>().Select(Text)];
        }

        return [Text(value)];
    }

    private static string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

    private static bool Readable(Type type)
        => Scalar(type) || (type != typeof(string) && ElementTypes(type).Any(Scalar));

    private static bool Scalar(Type type)
        => ScalarTypes.Contains(type) || (Nullable.GetUnderlyingType(type) is { } underlying && ScalarTypes.Contains(underlying));

    private static IEnumerable<Type> ElementTypes(Type type)
        => (type.IsInterface ? type.GetInterfaces().Append(type) : type.GetInterfaces())
            .Where(candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            .Select(candidate => candidate.GenericTypeArguments[0]);
}
