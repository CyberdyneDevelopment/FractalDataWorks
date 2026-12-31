using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Fdw.Analyzers;

/// <summary>
/// The types of one compilation that FDW089 and FDW090 read.
/// </summary>
internal sealed class CancellationTypes
{
    private readonly INamedTypeSymbol? _task;
    private readonly INamedTypeSymbol? _taskOfT;
    private readonly INamedTypeSymbol? _valueTask;
    private readonly INamedTypeSymbol? _valueTaskOfT;
    private readonly INamedTypeSymbol? _asyncEnumerable;
    private readonly INamedTypeSymbol? _eventArgs;
    private readonly INamedTypeSymbol? _httpContext;
    private readonly INamedTypeSymbol? _hub;
    private readonly INamedTypeSymbol? _component;
    private readonly INamedTypeSymbol? _runsToCompletion;
    private readonly INamedTypeSymbol? _hubClientContract;
    private readonly INamedTypeSymbol? _fact;
    private readonly INamedTypeSymbol? _step;
    private readonly INamedTypeSymbol? _hook;
    private readonly INamedTypeSymbol? _testContext;
    private readonly INamedTypeSymbol? _testContextContract;

    public CancellationTypes(Compilation compilation)
    {
        Token = compilation.GetTypeByMetadataName("System.Threading.CancellationToken");
        _task = compilation.GetTypeByMetadataName("System.Threading.Tasks.Task");
        _taskOfT = compilation.GetTypeByMetadataName("System.Threading.Tasks.Task`1");
        _valueTask = compilation.GetTypeByMetadataName("System.Threading.Tasks.ValueTask");
        _valueTaskOfT = compilation.GetTypeByMetadataName("System.Threading.Tasks.ValueTask`1");
        _asyncEnumerable = compilation.GetTypeByMetadataName("System.Collections.Generic.IAsyncEnumerable`1");
        _eventArgs = compilation.GetTypeByMetadataName("System.EventArgs");
        _httpContext = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Http.HttpContext");
        _hub = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.SignalR.Hub");
        _component = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Components.ComponentBase");
        _runsToCompletion = compilation.GetTypeByMetadataName("Fdw.Abstractions.RunsToCompletionAttribute");
        _hubClientContract = compilation.GetTypeByMetadataName("Fdw.Abstractions.HubClientContractAttribute");
        _fact = compilation.GetTypeByMetadataName("Xunit.v3.IFactAttribute");
        _step = compilation.GetTypeByMetadataName("Reqnroll.StepDefinitionBaseAttribute");
        _hook = compilation.GetTypeByMetadataName("Reqnroll.HookAttribute");
        _testContext = compilation.GetTypeByMetadataName("Xunit.TestContext");
        _testContextContract = compilation.GetTypeByMetadataName("Xunit.ITestContext");
    }

    public INamedTypeSymbol? Token { get; }

    public bool IsToken(ITypeSymbol type)
        => Same(type, Token)
           || (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable && Same(nullable.TypeArguments[0], Token));

    public bool IsAsynchronous(ITypeSymbol type)
    {
        var definition = type.OriginalDefinition;
        return Same(definition, _task) || Same(definition, _taskOfT) || Same(definition, _valueTask)
               || Same(definition, _valueTaskOfT) || Same(definition, _asyncEnumerable);
    }

    // The signature is declared somewhere else, or the method declares why its work runs to completion.
    public bool SetsSignatureElsewhere(IMethodSymbol method)
    {
        var type = method.ContainingType;
        return method.IsOverride
               || (method.IsStatic && string.Equals(method.Name, "Main", System.StringComparison.Ordinal))
               || ImplementsInterfaceMember(method)
               || method.Parameters.Any(p => Derives(p.Type, _httpContext))
               || (method.DeclaredAccessibility == Accessibility.Public && Derives(type, _hub))
               || HasAttribute(type, _hubClientContract)
               || (Derives(type, _component) && method.Parameters.All(p => Derives(p.Type, _eventArgs)))
               || StatesWhyItRunsToCompletion(method);
    }

    // An xunit fact or theory, or a Reqnroll step or hook.
    public bool IsTestOrStep(IMethodSymbol method)
        => method.GetAttributes().Any(a => IsTestOrStepAttribute(a.AttributeClass));

    public bool IsTestContextToken(IPropertySymbol property)
        => string.Equals(property.Name, "CancellationToken", System.StringComparison.Ordinal)
           && (Same(property.ContainingType, _testContext) || Same(property.ContainingType, _testContextContract));

    private bool IsTestOrStepAttribute(INamedTypeSymbol? attribute)
        => attribute is not null
           && (attribute.AllInterfaces.Any(contract => Same(contract, _fact))
               || Derives(attribute, _step)
               || Derives(attribute, _hook));

    // An await, or a call that answers a task it did not complete itself. What a lambda does is not work of the method that only hands it over.
    public bool StartsWork(IOperation operation) => !IsInLambda(operation) && operation switch
    {
        IAwaitOperation => true,
        IForEachLoopOperation loop => loop.IsAsynchronous,
        IUsingOperation scope => scope.IsAsynchronous,
        IUsingDeclarationOperation declaration => declaration.IsAsynchronous,
        IInvocationOperation call => IsAsynchronous(call.Type!) && !IsCompletedTaskFactory(call.TargetMethod) && !(IsNotReplaceable(call.TargetMethod) && OnlyAnswersCompletedTasks(call.TargetMethod)),
        _ => false,
    };

    private bool IsCompletedTaskFactory(IMethodSymbol method)
        => (Same(method.ContainingType, _task) || Same(method.ContainingType, _valueTask))
           && method.Name.StartsWith("From", System.StringComparison.Ordinal);

    // The one definition of a method that does no asynchronous work, read by FDW089 and FDW090: it is not async and every answer of its
    // body is a task it completed itself. FDW090 also needs that the method cannot be replaced, since a caller may reach the replacement.
    public static bool OnlyAnswersCompletedTasks(IMethodSymbol method)
    {
        if (method.IsAsync
            || method.OriginalDefinition.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not MethodDeclarationSyntax declared)
            return false;

        var answers = declared.ExpressionBody is { } arrow
            ? [arrow.Expression]
            : declared.Body?.DescendantNodes(node => node is not (LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax))
                .OfType<ReturnStatementSyntax>()
                .Select(answer => answer.Expression)
                .ToArray() ?? [];

        return answers.Length > 0 && answers.All(IsCompletedTask);
    }

    private static bool IsNotReplaceable(IMethodSymbol method)
        => !method.IsVirtual && !method.IsAbstract && !method.IsOverride;

    private static bool IsCompletedTask(ExpressionSyntax? answer) => answer switch
    {
        ConditionalExpressionSyntax choice => IsCompletedTask(choice.WhenTrue) && IsCompletedTask(choice.WhenFalse),
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "CompletedTask" } completed => IsTaskName(completed.Expression),
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax factory } =>
            factory.Name.Identifier.ValueText.StartsWith("From", System.StringComparison.Ordinal) && IsTaskName(factory.Expression),
        _ => false,
    };

    private static bool IsInLambda(IOperation operation)
    {
        for (var above = operation.Parent; above is not null; above = above.Parent)
        {
            if (above is IAnonymousFunctionOperation)
                return true;
        }

        return false;
    }

    private static bool IsTaskName(ExpressionSyntax type)
        => type.ToString() is "Task" or "ValueTask" or "System.Threading.Tasks.Task" or "System.Threading.Tasks.ValueTask";

    public bool StatesWhyItRunsToCompletion(IMethodSymbol method)
        => _runsToCompletion is not null
           && method.GetAttributes().Any(a => Same(a.AttributeClass, _runsToCompletion)
                                             && a.ConstructorArguments.Length == 1
                                             && a.ConstructorArguments[0].Value is string reason
                                             && !string.IsNullOrWhiteSpace(reason));

    private static bool ImplementsInterfaceMember(IMethodSymbol method)
        => method.ContainingType.AllInterfaces
            .SelectMany(contract => contract.GetMembers(method.Name))
            .Any(member => Same(method.ContainingType.FindImplementationForInterfaceMember(member), method));

    private static bool Derives(ITypeSymbol? type, INamedTypeSymbol? baseType)
    {
        for (var current = type; current is not null && baseType is not null; current = current.BaseType)
        {
            if (Same(current, baseType))
                return true;
        }

        return false;
    }

    private static bool HasAttribute(ISymbol symbol, INamedTypeSymbol? attribute)
        => attribute is not null && symbol.GetAttributes().Any(a => Same(a.AttributeClass, attribute));

    private static bool Same(ISymbol? left, ISymbol? right)
        => right is not null && SymbolEqualityComparer.Default.Equals(left, right);
}
