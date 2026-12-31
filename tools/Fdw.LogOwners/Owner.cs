using System;
using Microsoft.CodeAnalysis;

namespace Fdw.LogOwners;

/// <summary>
/// The class a logger belongs to: the <c>T</c> of its <c>ILogger&lt;T&gt;</c>. <see cref="Type"/> is <see langword="null"/> for the type parameter a
/// method is given, which is worked out at each call.
/// </summary>
/// <param name="Type">The class, constructed as the logger's type has it.</param>
/// <param name="Key">What two owners are compared by: the same class has a symbol in each compilation that sees it.</param>
internal sealed record Owner(ITypeSymbol? Type, string Key)
{
    /// <summary>The owner a method's own type parameter stands for.</summary>
    /// <param name="method">The key of the slot group whose method takes the type parameter.</param>
    public static Owner OfMethod(string method) => new(null, "method " + method);

    /// <summary>The owner that is a class.</summary>
    /// <param name="type">The class.</param>
    public static Owner Of(ITypeSymbol type) => new(type, KeyOf(type));

    /// <summary>The text two symbols of the same type share, whatever compilation they come from.</summary>
    /// <param name="type">The type.</param>
    public static string KeyOf(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    /// <summary>Whether a logger of <paramref name="source"/> is one of this owner: of the same class, or of one that derives from it.</summary>
    /// <param name="source">The owner of the logger.</param>
    public bool Takes(Owner source) => Type is null || Equals(source) ||
        (Type is INamedTypeSymbol type && (OwnerResolver.HasTypeParameter(type) ? source.IsOrDerivesFrom(type) : source.HasBase(type)));

    /// <summary>Whether the class is <paramref name="other"/> or derives from it, constructed with the same types: only then is its logger one of the other's.</summary>
    /// <param name="other">The class that may be a base.</param>
    public bool HasBase(INamedTypeSymbol other)
    {
        for (var type = Type; type is not null; type = type.BaseType)
        {
            if (string.Equals(KeyOf(type), KeyOf(other), StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the class is <paramref name="other"/> or derives from it, whatever either is constructed with.</summary>
    /// <param name="other">The class that may be a base.</param>
    public bool IsOrDerivesFrom(INamedTypeSymbol other)
    {
        for (var type = Type; type is not null; type = type.BaseType)
        {
            if (string.Equals(KeyOf(type.OriginalDefinition), KeyOf(other.OriginalDefinition), StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public bool Equals(Owner? other) => other is not null && string.Equals(Key, other.Key, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Key);
}
