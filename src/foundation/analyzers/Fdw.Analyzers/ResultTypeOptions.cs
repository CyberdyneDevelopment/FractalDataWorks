using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Fdw.Analyzers;

/// <summary>
/// What the options of the ResultTypes collection say they handle, read from the compilation and the assemblies that
/// reference the one that declares <c>IResultType</c> (FDW-5476).
/// </summary>
/// <remarks>
/// Why read from attributes: an option's code is passed to its base constructor, which is IL an analyzer does not decode, so each
/// option states it on its class as <c>[ResultCodeOption]</c> or <c>[ResultBandOption]</c>. What its Process can return is not read
/// here: each Process is held inside the list of the interface member by FDW065. The collection stays open: an option in an assembly this
/// compilation does not reference is not seen, which is the dependency order the rollout takes.
/// </remarks>
internal sealed class ResultTypeOptions
{
    private const int BandSize = 10000;

    // Why 1000: within a band, 0 to 999 are the canonical codes, and 1000 up are each package's own (RESULTCODE-CATALOG.md section 2).
    private const int CanonicalSize = 1000;

    private ResultTypeOptions(bool exists, ResultCodeSet coverage)
    {
        Exists = exists;
        Coverage = coverage;
    }

    /// <summary>Gets a value indicating whether the compilation sees <c>IResultType</c> and at least one option that handles a code.</summary>
    public bool Exists { get; }

    /// <summary>Gets the codes the options handle: each option's code, and every code of each option's band.</summary>
    public ResultCodeSet Coverage { get; }

    /// <summary>Whether <paramref name="code"/> is in a package's own range of its band, where only the band's option handles it.</summary>
    public static bool IsOwnRange(int code) => code % BandSize >= CanonicalSize;

    /// <summary>Reads the options visible from <paramref name="compilation"/>.</summary>
    public static ResultTypeOptions Read(Compilation compilation, ResultCodeSymbols symbols)
    {
        if (symbols.ResultType is null)
        {
            return new ResultTypeOptions(false, ResultCodeSet.Empty);
        }

        var coverage = ResultCodeSet.Empty;
        var found = false;

        foreach (var option in Options(compilation, symbols))
        {
            if (Handled(option, symbols) is { } handled)
            {
                found = true;
                coverage = coverage.Union(handled);
            }
        }

        return new ResultTypeOptions(found, coverage);
    }

    private static IEnumerable<INamedTypeSymbol> Options(Compilation compilation, ResultCodeSymbols symbols)
    {
        var declaring = symbols.ResultType!.ContainingAssembly;
        foreach (var assembly in Assemblies(compilation, declaring))
        {
            foreach (var type in Types(assembly.GlobalNamespace))
            {
                if (type.TypeKind == TypeKind.Class && !type.IsAbstract && ResultCodeSymbols.Implements(type, symbols.ResultType!))
                {
                    yield return type;
                }
            }
        }
    }

    private static IEnumerable<IAssemblySymbol> Assemblies(Compilation compilation, IAssemblySymbol declaring)
    {
        yield return compilation.Assembly;

        foreach (var reference in compilation.References)
        {
            if (compilation.GetAssemblyOrModuleSymbol(reference) is IAssemblySymbol assembly &&
                (SymbolEqualityComparer.Default.Equals(assembly, declaring) ||
                 assembly.Modules.Any(module => module.ReferencedAssemblies.Any(identity =>
                     string.Equals(identity.Name, declaring.Name, StringComparison.Ordinal)))))
            {
                yield return assembly;
            }
        }
    }

    private static IEnumerable<INamedTypeSymbol> Types(INamespaceSymbol root)
    {
        foreach (var type in root.GetTypeMembers())
        {
            yield return type;
        }

        foreach (var child in root.GetNamespaceMembers())
        {
            foreach (var type in Types(child))
            {
                yield return type;
            }
        }
    }

    private static ResultCodeSet? Handled(INamedTypeSymbol option, ResultCodeSymbols symbols)
    {
        foreach (var attribute in option.GetAttributes())
        {
            if (attribute.ConstructorArguments.Length != 1 || attribute.ConstructorArguments[0].Value is not int number)
            {
                continue;
            }

            if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, symbols.CodeOption))
            {
                // Why a code of a package's own range covers nothing: ByCode is blind to the prefix, so FDW067 refuses the option and
                // the code is covered by its band's option only.
                return IsOwnRange(number) ? ResultCodeSet.Empty : ResultCodeSet.Of(number, number);
            }

            if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, symbols.BandOption))
            {
                return ResultCodeSet.Of(number * BandSize, (number * BandSize) + BandSize - 1);
            }
        }

        return null;
    }
}
