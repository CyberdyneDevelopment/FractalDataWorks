using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Fdw.LogOwners;

/// <summary>Decides the owner of each group from what flows into it, until nothing changes.</summary>
internal sealed class OwnerResolver(SlotCollector slots)
{
    private const int MostRounds = 60;

    /// <summary>Decides every group, or states why it could not.</summary>
    public void Resolve()
    {
        SpreadNeed();
        foreach (var group in slots.Groups.Where(group => group.Outside is not null))
        {
            group.Reason = group.Outside + " keeps its type";
        }

        for (var round = 0; round < MostRounds; round++)
        {
            var changed = false;
            foreach (var group in slots.Groups.Where(group => group.Outside is null))
            {
                changed |= Set(group, Decide(group, Sources(group)));
            }

            // Only when the flows have settled: a class with no typed logger flowing in owns its logger, and what it passes on then flows further.
            if (!changed && !SetUnfed())
            {
                break;
            }
        }

        foreach (var group in slots.Groups.Where(group => group.Owner is null && group.Reason is null))
        {
            group.Reason = "nothing with an owner flows in, and no class of its own holds it";
        }
    }

    // A logger that flows into one a Log class is given needs an owner too. One that stays plain is handed over where it is logged with, so what flows into it needs none.
    private void SpreadNeed()
    {
        var open = new Stack<SlotGroup>(slots.Groups.Where(group => group is { Needed: true, Outside: null }));
        while (open.TryPop(out var group))
        {
            foreach (var from in group.From.Select(from => slots.GroupOf(from)).OfType<SlotGroup>().Where(from => !from.Needed))
            {
                from.Needed = true;
                if (from.Outside is null)
                {
                    open.Push(from);
                }
            }
        }
    }

    // The groups that wait for no other undecided one first; when each waits for another, all of them.
    private bool SetUnfed()
    {
        var undecided = slots.Groups.Where(group => group.Owner is null && group.Reason is null && Unfed(group) is not null).ToList();
        var first = undecided.Where(group => !group.From.Any(from => slots.GroupOf(from) is { Owner: null, Reason: null })).ToList();
        return (first.Count > 0 ? first : undecided).Count(group => Set(group, Unfed(group))) > 0;
    }

    private static bool Set(SlotGroup group, Owner? owner)
    {
        if (owner is null || owner.Equals(group.Owner))
        {
            return false;
        }

        group.Owner = owner;
        return true;
    }

    private List<Owner> Sources(SlotGroup group) =>
        [.. group.Owners.Concat(group.From.Select(from => slots.GroupOf(from)?.Owner).OfType<Owner>()).Distinct()];

    private Owner? Decide(SlotGroup group, List<Owner> sources)
    {
        group.Reason = null;
        if (sources.Count == 0)
        {
            return null;
        }

        var home = Home(group);
        if (home is not null && sources.TrueForAll(owner => owner.IsOrDerivesFrom(home)))
        {
            return Owner.Of(home);
        }

        // Callers outside the solution have owners of their own, so a method they can call takes the owner from its argument.
        var one = sources.Count == 1 ? sources[0] : CommonBase(sources);
        if (one is not null && !IsOpen(group) && Fits(group, one))
        {
            return one;
        }

        if (group.CanBeGeneric)
        {
            return Owner.OfMethod(group.Key);
        }

        // Classes that share nothing give it their loggers: it logs as itself, and each of them hands its logger over.
        if (home is not null)
        {
            return Owner.Of(home);
        }

        group.Owner = null;
        group.Reason = "its loggers belong to " + string.Join(", ", sources.Select(owner => owner.Type is { } type ? type.Name : "a method's caller").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        return null;
    }

    private static bool IsOpen(SlotGroup group) => group.CanBeGeneric && group.Slots.Exists(slot => Reach(slot.Symbol) == Accessibility.Public);

    private static Owner? Unfed(SlotGroup group) =>
        Home(group) is { } home ? Owner.Of(home) : group.CanBeGeneric ? Owner.OfMethod(group.Key) : null;

    // The one class that declares every slot of the group; a static class cannot be a type argument.
    private static INamedTypeSymbol? Home(SlotGroup group) =>
        group.Slots.Select(slot => slot.Symbol.ContainingType).OfType<INamedTypeSymbol>().DistinctBy(Owner.KeyOf, StringComparer.Ordinal).ToList() is
            [{ IsStatic: false, TypeKind: TypeKind.Class or TypeKind.Struct } home]
            ? home
            : null;

    // The base class the owners share. One that a library declares, such as an endpoint's, does not say who logs.
    private static Owner? CommonBase(List<Owner> sources)
    {
        for (var type = sources[0].Type; type is INamedTypeSymbol { SpecialType: not SpecialType.System_Object, DeclaringSyntaxReferences.IsEmpty: false } shared; type = type.BaseType)
        {
            if (sources.TrueForAll(owner => owner.HasBase(shared)))
            {
                return Owner.Of(shared);
            }
        }

        return null;
    }

    // Whether the owner can be written where the group's slots are declared.
    private bool Fits(SlotGroup group, Owner owner) => owner.Type is { } type
        ? group.Slots.TrueForAll(slot =>
            (!HasTypeParameter(type) || slot.Symbol.ContainingType is { } inside && string.Equals(Owner.KeyOf(inside), owner.Key, StringComparison.Ordinal)) &&
            Sees(slot.Symbol, type))
        : group.Slots.TrueForAll(slot => slot.Symbol is ILocalSymbol && IsInside(slot.Symbol, owner));

    private bool IsInside(ISymbol local, Owner owner)
    {
        for (var above = local.ContainingSymbol; above is IMethodSymbol method; above = above.ContainingSymbol)
        {
            if (method.Parameters.Any(parameter => SlotCollector.KeyOf(parameter) is { } key && slots.GroupOf(key)?.Owner is { } found && found.Equals(owner)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether <paramref name="type"/> is a type parameter or is constructed with one, so it can be written only where that is in scope.</summary>
    /// <param name="type">The type.</param>
    public static bool HasTypeParameter(ITypeSymbol type) =>
        type is ITypeParameterSymbol || type is INamedTypeSymbol named && named.TypeArguments.Any(HasTypeParameter);

    private static bool Sees(ISymbol slot, ITypeSymbol type)
    {
        if (type.SpecialType != SpecialType.None)
        {
            return true;
        }

        if (type is IArrayTypeSymbol array)
        {
            return Sees(slot, array.ElementType);
        }

        var reach = Reach(type);
        if (string.Equals(slot.ContainingAssembly.Name, type.ContainingAssembly?.Name, StringComparison.Ordinal))
        {
            return (slot is ILocalSymbol || reach >= Reach(slot)) && SeesArguments(slot, type);
        }

        return reach == Accessibility.Public &&
            slot.ContainingAssembly.Modules.SelectMany(module => module.ReferencedAssemblies).Any(referenced => string.Equals(referenced.Name, type.ContainingAssembly?.Name, StringComparison.Ordinal)) &&
            SeesArguments(slot, type);
    }

    private static bool SeesArguments(ISymbol slot, ITypeSymbol type) =>
        type is not INamedTypeSymbol named || named.TypeArguments.All(argument => argument is ITypeParameterSymbol || Sees(slot, argument));

    // Public, Internal or Private: the narrowest of a symbol and everything it is declared in. A protected member is seen by classes outside.
    private static Accessibility Reach(ISymbol symbol)
    {
        var reach = Accessibility.Public;
        for (var above = symbol is IParameterSymbol ? symbol.ContainingSymbol : symbol; above is not null and not INamespaceSymbol; above = above.ContainingSymbol)
        {
            var here = above.DeclaredAccessibility switch
            {
                Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal => Accessibility.Public,
                Accessibility.Internal or Accessibility.ProtectedAndInternal => Accessibility.Internal,
                _ => Accessibility.Private,
            };
            reach = here < reach ? here : reach;
        }

        return reach;
    }
}
