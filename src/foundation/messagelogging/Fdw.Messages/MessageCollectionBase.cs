using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using Fdw.Collections;
#if NET8_0_OR_GREATER
using System.Collections.Frozen;
#endif

namespace Fdw.Messages;

/// <summary>
/// Base class for message collections that provides core functionality.
/// Classes decorated with [MessageCollection] or [GlobalMessageCollection] attributes
/// can optionally inherit from this base class to get standard collection methods
/// like Get(id), Get(name), and TryGet() without code generation.
/// The source generator will populate the static collection in the static constructor.
/// </summary>
/// <typeparam name="T">The message type that must derive from MessageTemplate</typeparam>
[ExcludeFromCodeCoverage]
public abstract class MessageCollectionBase<T> where T : class, IGenericMessage, ITypeOption<int>
{
    /// <summary>
    /// Static collection of all message options. Populated by the source generator.
    /// </summary>
#pragma warning disable CA2211, MA0069, CA1707
    protected static ImmutableArray<T> _all = [];

    /// <summary>
    /// Static empty instance. Populated by the source generator.
    /// </summary>
    protected static T _empty = default!;

    /// <summary>
    /// Internal method to initialize the collection. Called by the source generator.
    /// </summary>
    /// <param name="values">The message values to populate the collection with.</param>
    /// <exception cref="InvalidOperationException">Two of the values have one id or one name.</exception>
    protected internal static void Initialize(ImmutableArray<T> values)
    {
        var byName = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
        var byId = new Dictionary<int, T>();
        foreach (var value in values)
        {
            if (byId.TryGetValue(value.Id, out var held) || byName.TryGetValue(value.Name, out held))
            {
                throw new InvalidOperationException(
                    $"The message collection of {typeof(T).Name} holds '{held.Name}' (id {held.Id}), so '{value.Name}' (id {value.Id}) is refused.");
            }

            byName.Add(value.Name, value);
            byId.Add(value.Id, value);
        }

        _all = values;
        byName.TryGetValue("Empty", out _empty!);
    }

#if NET8_0_OR_GREATER
    /// <summary>
    /// Lookup dictionary for message options by name (case-insensitive). Populated when first accessed.
    /// </summary>
    private static FrozenDictionary<string, T>? _lookupByName;
    
    /// <summary>
    /// Lookup dictionary for message options by ID. Populated when first accessed.
    /// </summary>
    private static FrozenDictionary<int, T>? _lookupById;
#else
    /// <summary>
    /// Lookup dictionary for message options by name (case-insensitive). Populated when first accessed.
    /// </summary>
    private static ReadOnlyDictionary<string, T>? _lookupByName;

    /// <summary>
    /// Lookup dictionary for message options by ID. Populated when first accessed.
    /// </summary>
    private static ReadOnlyDictionary<int, T>? _lookupById;
#endif
#pragma warning restore CA2211, MA0069, CA1707

    /// <summary>
    /// Ensures lookup dictionaries are initialized for fast O(1) lookups.
    /// </summary>
    private static void EnsureLookupsInitialized()
    {
        if (Volatile.Read(ref _lookupByName) != null) return;

        var nameDict = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
        var idDict = new Dictionary<int, T>();

        foreach (var item in _all)
        {
            nameDict.Add(item.Name, item);
            idDict.Add(item.Id, item);
        }

        // Why _lookupByName is published last, through Volatile.Write (FDW-9830): it is the guard above, so a thread that reads it non-null goes on to read _lookupById without
        // a lock; assigned first, it let Get(int) find _lookupById still null.
#if NET8_0_OR_GREATER
        _lookupById = idDict.ToFrozenDictionary();
        Volatile.Write(ref _lookupByName, nameDict.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));
#else
        _lookupById = new ReadOnlyDictionary<int, T>(idDict);
        Volatile.Write(ref _lookupByName, new ReadOnlyDictionary<string, T>(nameDict));
#endif
    }

    /// <summary>
    /// Gets all message options in this collection.
    /// </summary>
    public static ImmutableArray<T> All() => _all;

    /// <summary>
    /// Gets an empty instance of the message option type.
    /// </summary>
    /// <exception cref="InvalidOperationException">The collection declares no message named Empty.</exception>
    public static T Empty() =>
        _empty ?? throw new InvalidOperationException($"The message collection of {typeof(T).Name} declares no message named Empty.");

    /// <summary>
    /// Gets a message option by name (case-insensitive).
    /// </summary>
    public static T? Get(string? name)
    {
        if (name is null || string.IsNullOrWhiteSpace(name)) return null;

        EnsureLookupsInitialized();
        return _lookupByName!.TryGetValue(name, out var value) ? value : null;
    }

    /// <summary>
    /// Gets a message option by ID.
    /// </summary>
    public static T? Get(int id)
    {
        EnsureLookupsInitialized();
        return _lookupById!.TryGetValue(id, out var value) ? value : null;
    }

    /// <summary>
    /// Tries to get a message option by name
    /// </summary>
    public static bool TryGet(string? name, out T? value)
    {
        value = Get(name);
        return value != null;
    }

    /// <summary>
    /// Tries to get a message option by ID
    /// </summary>
    public static bool TryGet(int id, out T? value)
    {
        value = Get(id);
        return value != null;
    }

    /// <summary>
    /// Gets all message options as an enumerable
    /// </summary>
    public static IEnumerable<T> AsEnumerable() => _all;

    /// <summary>
    /// Gets the count of message options
    /// </summary>
    public static int Count => _all.Length;

    /// <summary>
    /// Checks if the collection contains any items
    /// </summary>
    public static bool Any() => _all.Length > 0;
}