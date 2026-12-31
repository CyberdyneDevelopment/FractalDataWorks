using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.LogOwners;

/// <summary>Finds the slots of a solution, which of them must share a type, and what flows into each.</summary>
internal sealed class SlotCollector(Solution solution, CancellationToken cancellationToken)
{
    private readonly Dictionary<string, Slot> _slots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _tied = new(StringComparer.Ordinal);
    private readonly List<(string Key, string Declared)> _outside = [];
    private readonly Dictionary<string, SlotGroup> _groups = new(StringComparer.Ordinal);
    private readonly HashSet<string> _methods = new(StringComparer.Ordinal);

    /// <summary>Gets the places that pass the null logger.</summary>
    public List<NullLoggerUse> NullLoggers { get; } = [];

    /// <summary>Gets the loggers that flow into slots.</summary>
    public List<LoggerUse> Uses { get; } = [];

    /// <summary>Gets the calls whose type arguments have to be written.</summary>
    public List<OwnerCall> Calls { get; } = [];

    /// <summary>Gets the names of the methods that take a logger.</summary>
    public IReadOnlySet<string> Methods => _methods;

    /// <summary>Gets the groups.</summary>
    public IReadOnlyCollection<SlotGroup> Groups => _groups.Values;

    /// <summary>The group of the slot with <paramref name="key"/>; <see langword="null"/> when the source declares none.</summary>
    /// <param name="key">The key of the slot.</param>
    public SlotGroup? GroupOf(string key) => _groups.GetValueOrDefault(Root(key));

    /// <summary>The text that stands for a slot's declaration, the same in each compilation that sees it; <see langword="null"/> when it is not in source.</summary>
    /// <param name="symbol">The field, property, parameter, local or method.</param>
    public static string? KeyOf(ISymbol symbol)
    {
        var declared = symbol.OriginalDefinition;
        if (declared is IParameterSymbol { ContainingSymbol: IMethodSymbol { PartialDefinitionPart: { } definition } } parameter)
        {
            declared = definition.Parameters[parameter.Ordinal];
        }

        return declared.DeclaringSyntaxReferences.FirstOrDefault() is { } reference
            ? reference.SyntaxTree.FilePath + ":" + reference.Span.Start + (declared is IMethodSymbol ? ":return" : string.Empty)
            : null;
    }

    /// <summary>The group of the slot that <paramref name="symbol"/> is; <see langword="null"/> when it is none.</summary>
    /// <param name="symbol">The field, property, parameter, local or method.</param>
    public SlotGroup? GroupOf(ISymbol? symbol) => symbol is not null && IsSlot(symbol) && KeyOf(symbol) is { } key ? GroupOf(key) : null;

    /// <summary>Reads the solution.</summary>
    public async Task Collect(CancellationToken cancellationToken)
    {
        var models = await Models(cancellationToken).ConfigureAwait(false);
        foreach (var (id, model, root) in models)
        {
            foreach (var node in root.DescendantNodes())
            {
                Declare(id, model, node);
            }
        }

        foreach (var slot in _slots.Values)
        {
            var key = Root(slot.Key);
            if (!_groups.TryGetValue(key, out var group))
            {
                _groups.Add(key, group = new SlotGroup(key));
            }

            group.Slots.Add(slot);
        }

        foreach (var (key, declared) in _outside)
        {
            if (GroupOf(key) is { } group)
            {
                group.Outside = declared;
            }
        }

        foreach (var (id, model, root) in models)
        {
            new FlowReader(this, id, model, cancellationToken).Read(root);
        }
    }

    /// <summary>The file and line of <paramref name="node"/>.</summary>
    /// <param name="node">The node.</param>
    public static string Place(SyntaxNode node)
    {
        var line = node.GetLocation().GetLineSpan();
        return line.Path + ":" + (line.StartLinePosition.Line + 1);
    }

    private async Task<List<(DocumentId Id, SemanticModel Model, SyntaxNode Root)>> Models(CancellationToken cancellationToken)
    {
        var models = new List<(DocumentId Id, SemanticModel Model, SyntaxNode Root)>();
        foreach (var document in solution.Projects.SelectMany(project => project.Documents))
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root &&
                await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is { } model)
            {
                models.Add((document.Id, model, root));
            }
        }

        return models;
    }

    /// <summary>Whether <paramref name="symbol"/> holds, takes or returns a plain logger, outside the Log classes.</summary>
    /// <param name="symbol">The symbol.</param>
    public static bool IsSlot(ISymbol symbol) =>
        LoggerTypes.IsPlain(symbol switch
        {
            IFieldSymbol field => field.Type,
            IPropertySymbol property => property.Type,
            IParameterSymbol parameter => parameter.Type,
            ILocalSymbol local => local.Type,
            IMethodSymbol method => method.ReturnType,
            _ => null,
        }) && !(symbol.ContainingType is { } type && LoggerTypes.IsLogClass(type));

    private void Declare(DocumentId id, SemanticModel model, SyntaxNode node)
    {
        switch (node)
        {
            case TypeDeclarationSyntax when model.GetDeclaredSymbol(node, cancellationToken) is INamedTypeSymbol type:
                TieToInterfaces(type);
                break;
            case ParameterSyntax parameter:
                Add(id, model, parameter, parameter.Type);
                break;
            case PropertyDeclarationSyntax property:
                Add(id, model, property, property.Type);
                break;
            case MethodDeclarationSyntax method:
                Add(id, model, method, method.ReturnType);
                break;
            case VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax variables } variable:
                Add(id, model, variable, variables.Type);
                break;
        }
    }

    private void Add(DocumentId id, SemanticModel model, SyntaxNode node, TypeSyntax? type)
    {
        if (model.GetDeclaredSymbol(node, cancellationToken) is not { } symbol || !IsSlot(symbol) || KeyOf(symbol) is not { } key)
        {
            return;
        }

        var name = type?.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().LastOrDefault(word => string.Equals(word.Identifier.ValueText, "ILogger", StringComparison.Ordinal));

        // The second half of a partial method has the key of the first and its own place to write the type.
        var own = _slots.ContainsKey(key) ? key + "|" + Place(node) : key;
        _slots[own] = new Slot(own, symbol, name, id);
        Tie(key, own);
        TieToDeclaration(model, node, own);

        // The type of a lambda's parameter is that of the delegate it is passed as.
        if (node is ParameterSyntax { Type: null })
        {
            _outside.Add((own, "the delegate"));
        }

        if (IsContract(symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol method } ? method : symbol))
        {
            _outside.Add((own, "the contract"));
        }

        TieToOverridden(symbol, own);
    }

    // What several classes implement: a member of an interface, or a method that is overridden. Its callers have owners of their own and each class that
    // implements it logs as itself, so it takes a plain logger. A type parameter would change the contract for the log alone, and a mock of it could not be set up.
    private static bool IsContract(ISymbol member) =>
        member is { ContainingType.TypeKind: TypeKind.Interface, IsStatic: false } ||
        member is IMethodSymbol { MethodKind: MethodKind.Ordinary } and ({ IsAbstract: true } or { IsVirtual: true } or { IsOverride: true });

    // The variables of one declaration share its type.
    private void TieToDeclaration(SemanticModel model, SyntaxNode node, string key)
    {
        if (node is VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Variables: [var first, ..] } } && first != node &&
            model.GetDeclaredSymbol(first, cancellationToken) is { } together && KeyOf(together) is { } shared)
        {
            Tie(shared, key);
        }
    }

    private void TieToOverridden(ISymbol symbol, string key)
    {
        if (symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol method } parameter)
        {
            _methods.Add(method.Name);
            if (method.OverriddenMethod is { } taken)
            {
                TieOrRefuse(taken.Parameters[parameter.Ordinal], key);
            }
        }
        else if (symbol is IPropertySymbol { OverriddenProperty: { } property })
        {
            TieOrRefuse(property, key);
        }
        else if (symbol is IMethodSymbol { OverriddenMethod: { } returned })
        {
            TieOrRefuse(returned, key);
        }
    }

    private void TieToInterfaces(INamedTypeSymbol type)
    {
        foreach (var member in type.AllInterfaces.SelectMany(contract => contract.GetMembers()))
        {
            if (member is IMethodSymbol method)
            {
                TieToMethod(type, method);
            }
            else if (IsSlot(member) && type.FindImplementationForInterfaceMember(member) is { } held)
            {
                TieOrRefuse(member, KeyOf(held));
            }
        }
    }

    private void TieToMethod(INamedTypeSymbol type, IMethodSymbol method)
    {
        var loggers = method.Parameters.Where(IsSlot).ToList();
        if ((loggers.Count == 0 && !IsSlot(method)) || type.FindImplementationForInterfaceMember(method) is not IMethodSymbol made)
        {
            return;
        }

        loggers.ForEach(logger => TieOrRefuse(logger, KeyOf(made.Parameters[logger.Ordinal])));
        if (IsSlot(method))
        {
            TieOrRefuse(method, KeyOf(made));
        }
    }

    private void TieOrRefuse(ISymbol declared, string? key)
    {
        if (key is null)
        {
            return;
        }

        if (KeyOf(declared) is { } other)
        {
            Tie(other, key);
            return;
        }

        _outside.Add((key, declared.ToDisplayString()));
    }

    private void Tie(string first, string second)
    {
        if (!string.Equals(Root(first), Root(second), StringComparison.Ordinal))
        {
            _tied[Root(second)] = Root(first);
        }
    }

    private string Root(string key)
    {
        while (_tied.TryGetValue(key, out var other))
        {
            key = other;
        }

        return key;
    }
}
