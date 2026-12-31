using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Fdw.LogOwners;

/// <summary>Reads, in one document, which loggers flow into which slots: the arguments of calls, assignments, initial values and returned values.</summary>
internal sealed class FlowReader(SlotCollector slots, DocumentId document, SemanticModel model, CancellationToken cancellationToken)
{
    /// <summary>Reads the document.</summary>
    /// <param name="root">Its root.</param>
    public void Read(SyntaxNode root)
    {
        foreach (var node in root.DescendantNodes())
        {
            switch (node)
            {
                case InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax or ConstructorInitializerSyntax or PrimaryConstructorBaseTypeSyntax:
                    ReadCall(node);
                    break;
                case IdentifierNameSyntax word when slots.Methods.Contains(word.Identifier.ValueText):
                    ReadMethodAsValue(word);
                    break;
                default:
                    ReadValue(node);
                    break;
            }
        }
    }

    private static ISymbol? SymbolOf(IOperation operation) => operation switch
    {
        IMemberReferenceOperation member => member.Member,
        IParameterReferenceOperation parameter => parameter.Parameter,
        ILocalReferenceOperation local => local.Local,
        IInvocationOperation call => call.TargetMethod,
        _ => null,
    };

    private static ISymbol? Returned(ISymbol? member) => member is IMethodSymbol { AssociatedSymbol: IPropertySymbol property } ? property : member;

    // The values one of which an expression gives; null for an expression that is its own value.
    private static IEnumerable<IOperation?>? Choices(IOperation value) => value switch
    {
        IConversionOperation conversion => [conversion.Operand],
        IParenthesizedOperation parenthesized => [parenthesized.Operand],
        ICoalesceOperation either => [either.Value, either.WhenNull],
        IConditionalOperation either => [either.WhenTrue, either.WhenFalse],
        ISwitchExpressionOperation chosen => chosen.Arms.Select<ISwitchExpressionArmOperation, IOperation?>(arm => arm.Value),
        IAssignmentOperation assigned => [assigned.Value],
        IThrowOperation => [],
        _ => null,
    };

    private void ReadValue(SyntaxNode node)
    {
        switch (node)
        {
            case AssignmentExpressionSyntax when model.GetOperation(node, cancellationToken) is IAssignmentOperation assignment:
                Flow(SymbolOf(assignment.Target), assignment.Value);
                break;
            case EqualsValueClauseSyntax { Parent: (VariableDeclaratorSyntax or PropertyDeclarationSyntax) and { } holder } initial:
                Flow(model.GetDeclaredSymbol(holder, cancellationToken), model.GetOperation(initial.Value, cancellationToken));
                break;
            case ArrowExpressionClauseSyntax { Parent: { } member } arrow:
                Flow(Returned(model.GetDeclaredSymbol(member, cancellationToken)), model.GetOperation(arrow.Expression, cancellationToken));
                break;
            case ReturnStatementSyntax { Expression: { } value }:
                Flow(Returned(model.GetEnclosingSymbol(node.SpanStart, cancellationToken)), model.GetOperation(value, cancellationToken));
                break;
        }
    }

    private void ReadCall(SyntaxNode node)
    {
        var operation = model.GetOperation(node, cancellationToken);
        if (operation is null or IInvalidOperation)
        {
            ReadUnbound(node);
            return;
        }

        ImmutableArray<IArgumentOperation> arguments = operation switch
        {
            IInvocationOperation call => call.Arguments,
            IObjectCreationOperation made => made.Arguments,
            _ => [],
        };
        foreach (var argument in arguments)
        {
            if (argument.Parameter is { ContainingType: { } type } parameter && LoggerTypes.IsPlain(parameter.Type) && LoggerTypes.IsLogClass(type))
            {
                Need(argument.Value);
            }
            else if (slots.GroupOf(argument.Parameter) is { } group)
            {
                ReadArgument(node, operation as IInvocationOperation, argument, group);
            }
        }
    }

    // A call that does not compile yet, because what a package declares takes a logger with an owner and the one passed has none, or another.
    private void ReadUnbound(SyntaxNode node)
    {
        if (ArgumentsOf(node) is not { } list)
        {
            return;
        }

        var called = model.GetSymbolInfo(node, cancellationToken);
        var candidates = called.CandidateSymbols.Append(called.Symbol).OfType<IMethodSymbol>().ToList();
        foreach (var argument in list.Arguments.Where(argument => LoggerTypes.IsLogger(model.GetTypeInfo(argument.Expression, cancellationToken).Type)))
        {
            if (model.GetOperation(argument.Expression, cancellationToken) is not { } value)
            {
                continue;
            }

            var taking = candidates.Select(candidate => ParameterOf(candidate, argument, list.Arguments.IndexOf(argument))).OfType<IParameterSymbol>().ToList();
            if (IsOfLogClass(node))
            {
                Need(value);
            }
            else if (taking.Find(parameter => slots.GroupOf(parameter) is not null) is { } slot)
            {
                Flow(slot, slots.GroupOf(slot)!, Loggers(value));
            }
            else if (taking.Find(parameter => LoggerTypes.OwnerOf(parameter.Type) is not null) is { } typed)
            {
                HandTo(typed, Loggers(value));
            }
        }
    }

    // A member of a package takes the logger with an owner, so each slot it may be read from needs one.
    private void HandTo(IParameterSymbol parameter, List<IOperation> loggers)
    {
        var owner = LoggerTypes.OwnerOf(parameter.Type)!;
        var wanted = owner is ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method } ? Owner.OfMethod(parameter.ContainingSymbol.ToDisplayString()) : Owner.Of(owner);
        foreach (var use in loggers.Select(logger => UseOf(logger, null)).OfType<LoggerUse>())
        {
            slots.Uses.Add(use with { Wanted = wanted, Inside = parameter.ContainingType });
            if (use.From is { } from && slots.GroupOf(from) is { } group)
            {
                group.Needed = true;
            }
        }

        ReadNullLoggers(loggers, null, parameter.ContainingType, wanted);
    }

    private static ArgumentListSyntax? ArgumentsOf(SyntaxNode node) => node switch
    {
        InvocationExpressionSyntax call => call.ArgumentList,
        BaseObjectCreationExpressionSyntax made => made.ArgumentList,
        ConstructorInitializerSyntax initializer => initializer.ArgumentList,
        PrimaryConstructorBaseTypeSyntax primary => primary.ArgumentList,
        _ => null,
    };

    private static IParameterSymbol? ParameterOf(IMethodSymbol method, ArgumentSyntax argument, int position) => argument.NameColon is { Name.Identifier.ValueText: var written }
        ? method.Parameters.FirstOrDefault(parameter => string.Equals(parameter.Name, written, StringComparison.Ordinal))
        : method.Parameters.ElementAtOrDefault(position);

    // Whether a call is of a method of a Log class that is generic already, as a package's is, and does not write its owner yet.
    private bool IsOfLogClass(SyntaxNode node)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: var holder } })
        {
            return false;
        }

        var found = model.GetSymbolInfo(holder, cancellationToken);
        return found.CandidateSymbols.Append(found.Symbol).OfType<INamedTypeSymbol>().Any(type => type.Arity > 0 && LoggerTypes.IsLogClass(type.OriginalDefinition));
    }

    private void ReadArgument(SyntaxNode node, IInvocationOperation? call, IArgumentOperation argument, SlotGroup group)
    {
        List<IOperation> loggers = argument.ArgumentKind == ArgumentKind.DefaultValue ? [] : Loggers(argument.Value);
        Flow(argument.Parameter!, group, loggers);
        if (call is not null && node is InvocationExpressionSyntax { Expression: var called } && NameOf(called) is { } name && (name is GenericNameSyntax || loggers.Count == 0))
        {
            slots.Calls.Add(new OwnerCall(document, name, call.TargetMethod, group.Key, loggers.Select(logger => UseOf(logger, null)).OfType<LoggerUse>().FirstOrDefault()));
        }
    }

    private static SimpleNameSyntax? NameOf(ExpressionSyntax called) => called switch
    {
        SimpleNameSyntax name => name,
        MemberAccessExpressionSyntax access => access.Name,
        MemberBindingExpressionSyntax binding => binding.Name,
        _ => null,
    };

    // A Log class is given the logger, so each slot it may be read from needs an owner.
    private void Need(IOperation value)
    {
        var loggers = Loggers(value);
        foreach (var logger in loggers)
        {
            if (slots.GroupOf(SymbolOf(logger)) is { } group)
            {
                group.Needed = true;
            }
        }

        if (loggers.Count > 1)
        {
            ReadNullLoggers(loggers, null, null, null);
        }
    }

    private void ReadMethodAsValue(IdentifierNameSyntax word)
    {
        SyntaxNode whole = word.Parent is MemberAccessExpressionSyntax access && access.Name == word ? access : word;
        if ((whole.Parent is InvocationExpressionSyntax call && call.Expression == whole) || IsInNameof(whole) ||
            model.GetSymbolInfo(word, cancellationToken).Symbol is not IMethodSymbol method)
        {
            return;
        }

        foreach (var group in method.Parameters.Select(parameter => slots.GroupOf(parameter)).OfType<SlotGroup>())
        {
            group.NotGeneric.Add(SlotCollector.Place(word) + " uses the method as a value");
        }
    }

    private static bool IsInNameof(SyntaxNode node) =>
        node.Ancestors().Any(above => above is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } });

    private void Flow(ISymbol? target, IOperation? value)
    {
        if (value is not null && target is not null && slots.GroupOf(target) is { } group)
        {
            Flow(target, group, Loggers(value));
        }
    }

    private void Flow(ISymbol target, SlotGroup group, List<IOperation> loggers)
    {
        foreach (var use in loggers.Select(logger => UseOf(logger, target)).OfType<LoggerUse>())
        {
            slots.Uses.Add(use);
            if (use.Typed is { } owner)
            {
                group.Owners.Add(owner);
            }
            else if (use.From is { } from)
            {
                group.From.Add(from);
            }
            else
            {
                group.Unread.Add(SlotCollector.Place(use.Syntax) + " " + use.Syntax);
            }
        }

        ReadNullLoggers(loggers, group.Key, target.ContainingType, null);
    }

    private void ReadNullLoggers(List<IOperation> loggers, string? target, INamedTypeSymbol? inside, Owner? wanted)
    {
        var beside = loggers.Select(logger => UseOf(logger, null)).OfType<LoggerUse>().FirstOrDefault();
        foreach (var logger in loggers.Where(logger => LoggerTypes.IsPlainNullLogger(SymbolOf(logger))))
        {
            if (LoggerTypes.NullLoggerName(logger.Syntax) is { } name)
            {
                slots.NullLoggers.Add(new NullLoggerUse(document, name, target, beside, inside, wanted));
            }
        }
    }

    // The loggers one of which a value is, without the places it is null.
    private static List<IOperation> Loggers(IOperation? value) => value switch
    {
        null or { ConstantValue: { HasValue: true, Value: null } } or IDefaultValueOperation => [],
        _ when Choices(value) is { } choices => [.. choices.SelectMany(Loggers)],
        _ => [value],
    };

    // A logger that is passed; null for the null logger, which takes an owner of its own accord.
    private LoggerUse? UseOf(IOperation logger, ISymbol? target)
    {
        var source = SymbolOf(logger);
        return LoggerTypes.IsPlainNullLogger(source) || logger.Syntax is not ExpressionSyntax syntax
            ? null
            : new LoggerUse(
                document,
                syntax,
                target is null ? null : slots.GroupOf(target)?.Key,
                LoggerTypes.OwnerOf(logger.Type) is { } owner ? Owner.Of(owner) : null,
                slots.GroupOf(source)?.Key,
                target?.ContainingType,
                null);
    }
}
