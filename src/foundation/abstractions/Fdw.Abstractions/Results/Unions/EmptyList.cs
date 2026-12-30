using System;
using System.Collections;
using System.Collections.Generic;

namespace Fdw.Results;

/// <summary>
/// The empty value of a list type, worked out once for each type, which <see cref="Result{T}.EmptyWhenNone"/> answers for a None (ask
/// feefdc1b): an empty array for a one-dimensional array, for <see cref="IEnumerable"/>, and for the list interfaces an array implements.
/// </summary>
/// <remarks>
/// Only types an array satisfies have one, so the empty value can be shared: an empty array cannot be changed. A <see cref="List{T}"/>, a
/// dictionary or a struct has none, and its None stays a None. The value is kept as an object so that a struct, whose default could be a real
/// value, is never mistaken for an empty list.
/// </remarks>
/// <typeparam name="T">The type of the value of the result.</typeparam>
internal static class EmptyList<T>
{
    /// <summary>The empty value of <typeparamref name="T"/>, or <see langword="null"/> when it is not a list type an array satisfies.</summary>
    internal static readonly object? Empty = EmptyOf(typeof(T));

    private static object? EmptyOf(Type type)
    {
        if (type.IsArray)
            return type.GetArrayRank() == 1 && type.GetElementType() is { } element ? Array.CreateInstance(element, 0) : null;

        if (type == typeof(IEnumerable))
            return Array.Empty<object>();

        if (!type.IsGenericType)
            return null;

        var definition = type.GetGenericTypeDefinition();
        return definition == typeof(IEnumerable<>)
            || definition == typeof(IReadOnlyList<>)
            || definition == typeof(IReadOnlyCollection<>)
            || definition == typeof(ICollection<>)
            || definition == typeof(IList<>)
            ? Array.CreateInstance(type.GetGenericArguments()[0], 0)
            : null;
    }
}
