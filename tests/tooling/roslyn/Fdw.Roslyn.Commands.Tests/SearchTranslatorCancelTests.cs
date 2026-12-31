using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Roslyn.Commands.Analysis.Commands;
using Fdw.Roslyn.Commands.Analysis.Translators;
using Fdw.Roslyn.Commands.Search.Commands;
using Fdw.Roslyn.Commands.Search.Translators;
using Microsoft.CodeAnalysis;

namespace Fdw.Roslyn.Commands.Tests;

/// <summary>
/// FDW-6066: a search or analysis its caller cancelled stops by throwing the cancel, so RoslynCommandHandler returns it as a cancelled result.
/// Before, these translators stopped their scan and returned a success holding what they had found so far, or (the family translators)
/// a "type not found" failure, so a caller could not tell a cancel from a finished search.
/// </summary>
public sealed class SearchTranslatorCancelTests
{
    private static Solution OneTypeSolution() =>
        NamespaceReconcileTestSolution.Empty()
            .AddProject("Fdw.Sample", out var projectId)
            .AddType(projectId, "Fdw.Sample", "Widgets/Gadget.cs", "Fdw.Sample.Widgets", "Gadget");

    private static async Task<CancellationTokenSource> CancelledCaller()
    {
        var caller = new CancellationTokenSource();
        await caller.CancelAsync();
        return caller;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task GetDiagnosticsThrowsItsCallersCancel()
    {
        using var caller = await CancelledCaller();
        await Should.ThrowAsync<OperationCanceledException>(() =>
            new GetDiagnosticsTranslator().Translate(new GetDiagnosticsCommand(), OneTypeSolution(), caller.Token));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task SearchTextThrowsItsCallersCancel()
    {
        using var caller = await CancelledCaller();
        await Should.ThrowAsync<OperationCanceledException>(() =>
            new SearchTextTranslator().Translate(new SearchTextCommand { Pattern = "Gadget" }, OneTypeSolution(), caller.Token));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task SearchSymbolsThrowsItsCallersCancel()
    {
        using var caller = await CancelledCaller();
        await Should.ThrowAsync<OperationCanceledException>(() =>
            new SearchSymbolsTranslator().Translate(new SearchSymbolsCommand { Pattern = "Gadget" }, OneTypeSolution(), caller.Token));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task FindUnusedThrowsItsCallersCancel()
    {
        using var caller = await CancelledCaller();
        await Should.ThrowAsync<OperationCanceledException>(() =>
            new FindUnusedTranslator().Translate(new FindUnusedCommand(), OneTypeSolution(), caller.Token));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task FindDuplicatesThrowsItsCallersCancel()
    {
        using var caller = await CancelledCaller();
        await Should.ThrowAsync<OperationCanceledException>(() =>
            new FindDuplicatesTranslator().Translate(new FindDuplicatesCommand(), OneTypeSolution(), caller.Token));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task FindFamilyImplementationsThrowsItsCallersCancel()
    {
        using var caller = await CancelledCaller();
        await Should.ThrowAsync<OperationCanceledException>(() =>
            new FindFamilyImplementationsTranslator().Translate(
                new FindFamilyImplementationsCommand { RootTypeName = "Gadget" }, OneTypeSolution(), caller.Token));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task FindFamilyDerivedTypesThrowsItsCallersCancel()
    {
        using var caller = await CancelledCaller();
        await Should.ThrowAsync<OperationCanceledException>(() =>
            new FindFamilyDerivedTypesTranslator().Translate(
                new FindFamilyDerivedTypesCommand { RootTypeName = "Gadget" }, OneTypeSolution(), caller.Token));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task AnalyzeFamilyDriftThrowsItsCallersCancel()
    {
        using var caller = await CancelledCaller();
        await Should.ThrowAsync<OperationCanceledException>(() =>
            new AnalyzeFamilyDriftTranslator().Translate(
                new AnalyzeFamilyDriftCommand { RootTypeName = "Gadget" }, OneTypeSolution(), caller.Token));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task InspectFamilyContractThrowsItsCallersCancel()
    {
        using var caller = await CancelledCaller();
        await Should.ThrowAsync<OperationCanceledException>(() =>
            new InspectFamilyContractTranslator().Translate(
                new InspectFamilyContractCommand { TypeName = "Gadget" }, OneTypeSolution(), caller.Token));
    }
}
