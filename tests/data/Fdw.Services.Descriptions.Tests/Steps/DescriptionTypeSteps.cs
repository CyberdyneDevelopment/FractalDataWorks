using System;
using System.Linq;
using Fdw.Services.Descriptions.Abstractions;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Descriptions.Tests.Steps;

/// <summary>The steps of DescriptionTypes.feature (FDW-6120, FDW-9493, FDW-9497): the shipped description types and what each states.</summary>
[Binding]
internal sealed class DescriptionTypeSteps
{
    [Then("the description types are, in order:")]
    public static void TheDescriptionTypesAre(DataTable table) =>
        Assert.Equal(table.Rows.Select(row => row["type"]), DescriptionTypes.All().Select(type => type.Name).Order(StringComparer.Ordinal));

    [Then("a description of the type {string} is read with {string} and has no owner")]
    public static void ReadWithAndHasNoOwner(string type, string permission)
    {
        Assert.Equal(permission, DescriptionTypes.ByName(type).ReadPermission);
        Assert.False(DescriptionTypes.ByName(type).HasOwner);
    }

    [Then("a description of the type {string} is read with {string} and has an owner")]
    public static void ReadWithAndHasAnOwner(string type, string permission)
    {
        Assert.Equal(permission, DescriptionTypes.ByName(type).ReadPermission);
        Assert.True(DescriptionTypes.ByName(type).HasOwner);
    }
}
