using System;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.DataSets.Tests.Categories;

/// <summary>
/// Tests for the scope rule of what a thing is filed under (FDW-9615): a glossary term may sit under a category only when everyone who can read
/// the term can read the category, the rule a category's parent already meets (FDW-1533). Otherwise a reader of the term would be answered an
/// unsound tree (CategoryTreeUnsound, 500) where the writer should have been refused (CategoryInvalid, 400).
/// </summary>
public sealed class CategoryScopeTests
{
    private static readonly Guid TenantA = Guid.CreateVersion7();
    private static readonly Guid TenantB = Guid.CreateVersion7();
    private static readonly Guid Global = Guid.Parse("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF");
    private static readonly Guid Default = Guid.Parse("EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE");
    private static readonly Guid Group = Guid.CreateVersion7();

    private static (CategoryTree Tree, Guid Category) TreeWith(Guid tenant, Guid? group)
    {
        var category = Guid.CreateVersion7();
        var tree = CategoryTree.TryBuild([new CategoryNode(category, null, "finance", "Finance", null, "Glossary", tenant, group)], out var problems);
        problems.ShouldBeEmpty();
        return (tree.ShouldNotBeNull(), category);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ATermMayBeFiledUnderACategoryOfItsOwnTenant()
    {
        var (tree, category) = TreeWith(TenantA, null);

        CategoryLinks.Scoped(tree, "Glossary", category, TenantA, null, NullLogger<CategoryScopeTests>.Instance).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ATermOfAnyTenantMayBeFiledUnderASharedCategory()
    {
        var (globalTree, globalCategory) = TreeWith(Global, null);
        var (defaultTree, defaultCategory) = TreeWith(Default, null);

        CategoryLinks.Scoped(globalTree, "Glossary", globalCategory, TenantA, null, NullLogger<CategoryScopeTests>.Instance).IsSuccess.ShouldBeTrue();
        CategoryLinks.Scoped(globalTree, "Glossary", globalCategory, Global, null, NullLogger<CategoryScopeTests>.Instance).IsSuccess.ShouldBeTrue();
        CategoryLinks.Scoped(defaultTree, "Glossary", defaultCategory, TenantB, null, NullLogger<CategoryScopeTests>.Instance).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ASharedTermIsRefusedACategoryOfOneTenantAndNamesIt()
    {
        var (tree, category) = TreeWith(TenantA, null);

        var refused = CategoryLinks.Scoped(tree, "Glossary", category, Global, null, NullLogger<CategoryScopeTests>.Instance);

        refused.IsFailure.ShouldBeTrue();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("'finance' belongs to another tenant or organisation");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ATermIsRefusedACategoryOfAnotherTenantOrOfAnOrganisationNarrowerThanIt()
    {
        var (otherTree, otherCategory) = TreeWith(TenantB, null);
        var (narrowTree, narrowCategory) = TreeWith(TenantA, Group);
        var (sharedNarrowTree, sharedNarrowCategory) = TreeWith(Global, Group);

        CategoryLinks.Scoped(otherTree, "Glossary", otherCategory, TenantA, null, NullLogger<CategoryScopeTests>.Instance).IsFailure.ShouldBeTrue();
        CategoryLinks.Scoped(narrowTree, "Glossary", narrowCategory, TenantA, null, NullLogger<CategoryScopeTests>.Instance).IsFailure.ShouldBeTrue();
        CategoryLinks.Scoped(narrowTree, "Glossary", narrowCategory, TenantA, Group, NullLogger<CategoryScopeTests>.Instance).IsSuccess.ShouldBeTrue();
        CategoryLinks.Scoped(sharedNarrowTree, "Glossary", sharedNarrowCategory, TenantA, null, NullLogger<CategoryScopeTests>.Instance).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void ATermUnderNoCategoryNeedsNoScopeAndACategoryNotInTheTreeIsRefused()
    {
        var (tree, _) = TreeWith(TenantA, null);

        CategoryLinks.Scoped(tree, "Glossary", null, Global, null, NullLogger<CategoryScopeTests>.Instance).IsSuccess.ShouldBeTrue();
        CategoryLinks.Scoped(tree, "Glossary", Guid.CreateVersion7(), TenantA, null, NullLogger<CategoryScopeTests>.Instance).IsFailure.ShouldBeTrue();
    }
}
