using System;
using System.IO;
using System.Linq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authorization.Tests.Permissions;

/// <summary>
/// FDW-9167: every permission the framework's source asks is one the seeds supply. A route, mover or service that asks a permission no role or grant ever holds refuses every caller and no test
/// notices: the data set mover asked <c>datasets/{id}:update</c> (FDW-9165) and the workflow trigger route asked <c>workflows:execute</c>, and the catalogue holds neither. The sweep that found them
/// is this test, kept: it reads the source for what it asks (<see cref="AskedPermissionScan"/>) and compares with the seeded names (<see cref="SeededPermissions"/>).
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Authorization")]
public sealed class AskedPermissionsAreSeededTests
{
    // A floor for the scan itself: the source asks well over this many permissions today, so a scan that finds fewer has stopped reading something rather than found a quiet source.
    private const int FewestAskedPermissionsASourceFolderGives = 80;

    [Fact]
    public void EveryPermissionTheFrameworkSourceAsksIsOneTheSeedsSupply()
    {
        var asks = AskedPermissionScan.OfSourceFolder(SourceRoot());

        asks.Select(ask => ask.Permission).Distinct(StringComparer.Ordinal).Count().ShouldBeGreaterThan(FewestAskedPermissionsASourceFolderGives);
        var notSeeded = NotSeeded(asks);

        notSeeded.ShouldBeEmpty(
            "These permissions are asked by a route, mover or service and no seed supplies them, so every caller is refused. Ask the permission the sibling route asks, or seed the permission:\n"
            + string.Join('\n', notSeeded.Select(ask => $"  {ask.Permission}  {ask.File}:{ask.Line} ({ask.How})")));
    }

    [Fact]
    public void ThePermissionsTheseTwoFaultsAskedAreNotSeededAndAreFound()
    {
        // The two asks that were refused for every caller, as the scan reads them from their source forms.
        var asks = AskedPermissionScan.OfText(
            "Faults.cs",
            "class Mover { bool May() => PermissionCoverage.Covers(held, $\"datasets/{id:D}:update\"); }\n"
            + "public abstract class TriggerWorkflowEndpointBase : TriggerEndpointBase<TriggerOperationRequest>\n{\n    protected override string ResourceName => \"workflows\";\n}\n");

        NotSeeded(asks).Select(ask => ask.Permission).ShouldBe(["datasets:update", "workflows:execute"], ignoreOrder: true);
    }

    [Fact]
    public void ARouteThatStatesItsPolicyIsReadByWhatItStatesAndNotByItsResourceName()
    {
        var asks = AskedPermissionScan.OfText(
            "Route.cs",
            "public abstract class ListThingsEndpointBase : CrudListEndpointBase<Dto>\n{\n    protected override string ResourceName => \"things\";\n    protected override string ReadPolicy => \"settings/role:read\";\n}\n");

        asks.Select(ask => ask.Permission).ShouldBe(["settings/role:read"]);
    }

    [Fact]
    public void ARouteThatLetsItsResourceDecideAccessAsksNoDerivedPermission()
    {
        var asks = AskedPermissionScan.OfText(
            "Route.cs",
            "public abstract class AttachEndpointBase : CrudCreateEndpointBase<Request, Dto>\n{\n    protected override string ResourceName => \"workspaces\";\n    protected override bool ResourceDecidesAccess => true;\n}\n");

        asks.ShouldBeEmpty();
    }

    [Fact]
    public void ACommentAndAStringThatIsNotAPermissionAreNotAsks()
    {
        var asks = AskedPermissionScan.OfText("Notes.cs", "// asks \"things:read\" once\nvar url = \"http://host\";\nvar text = \"Resource: x\";\n");

        asks.ShouldBeEmpty();
    }

    [Fact]
    public void APolicyThatNamesSeveralPermissionsAsksEachOfThem()
    {
        var asks = AskedPermissionScan.OfText("Route.cs", "Policies(\"pipelines:read|schedules:read\");\n");

        asks.Select(ask => ask.Permission).ShouldBe(["pipelines:read", "schedules:read"]);
    }

    private static AskedPermission[] NotSeeded(System.Collections.Generic.IEnumerable<AskedPermission> asks) =>
        [.. asks.Where(ask => !SeededPermissions.Names.Contains(ask.Permission) && !SeededPermissions.NotPermissions.Contains(ask.Permission))];

    private static string SourceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            // The folder that holds both Directory.Build.props and src/ is the repository's own root, here and in the GitHub mirror, so it is found by that marker and by no folder's name.
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")) && Directory.Exists(Path.Combine(directory.FullName, "src")))
                return Path.Combine(directory.FullName, "src");

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("The source folder, beside Directory.Build.props, was not found above the test output folder.");
    }
}
