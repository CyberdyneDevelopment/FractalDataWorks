using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Builders;
using Reqnroll;

namespace Fdw.Data.DataNodes.Tests.Steps;

/// <summary>The steps of SameNamedContainers.feature: a store whose paths hold containers of one name, built, and read back by path and name.</summary>
[Binding]
internal sealed class SameNamedContainersSteps(SameNamedContainersState state)
{
    [Given("a data store whose paths hold these containers:")]
    public void ADataStoreWhosePathsHoldTheseContainers(DataTable table)
    {
        foreach (var row in table.Rows)
            Add(row["path"].Trim(), row["container"].Trim(), row["fields"].Split(',').Select(field => field.Trim()).ToList(), row["key"].Trim());

        Add("sales", "Customer", ["Id", "Name"], "Id");
        Add("sales", "Orders", ["OrderId", "ReferenceKey"], "OrderId");
    }

    [Given("the container {string} in the path {string} has a foreign key to the key of the container {string} in the path {string}")]
    public void AForeignKeyToTheKeyOf(string container, string path, string referenced, string referencedPath)
    {
        var target = state.Containers[(referencedPath, referenced)].Keys.Single();
        state.Containers[(path, container)].Keys.Add(Foreign(target.Name, referencedContainerName: null, target.Id));
    }

    [Given("the container {string} in the path {string} has a foreign key that names only the container {string}")]
    public void AForeignKeyThatNamesOnly(string container, string path, string referenced)
        => state.Containers[(path, container)].Keys.Add(Foreign($"Physical_{referenced}", referenced, referencedKeyId: null));

    [Given("the container {string} in the path {string} has a foreign key that names only the container {string} held in the path {string}")]
    public void AForeignKeyThatNamesOnlyHeldIn(string container, string path, string referenced, string referencedPath)
        => state.Containers[(path, container)].Keys.Add(Foreign($"Physical_{referenced}", referenced, referencedKeyId: null));

    [When("the store is built with the paths in the order {string}")]
    public async System.Threading.Tasks.Task TheStoreIsBuiltWithThePathsInTheOrder(string order) => await Build(order, slice: null);

    [When("the store is built as a slice of {string} with the paths in the order {string}")]
    public async System.Threading.Tasks.Task TheStoreIsBuiltAsASliceOf(string container, string order) => await Build(order, [container]);

    [Then("the build is accepted")]
    public void TheBuildIsAccepted() => state.Answer.ShouldNotBeNull().IsSuccess.ShouldBeTrue(state.Answer.CurrentMessage);

    [Then("the build is refused")]
    public void TheBuildIsRefused() => state.Answer.ShouldNotBeNull().IsSuccess.ShouldBeFalse();

    [Then("the refusal lists the paths {string}")]
    public void TheRefusalListsThePaths(string paths) => state.Answer.ShouldNotBeNull().CurrentMessage.ShouldNotBeNull().ShouldContain($"[{paths}]");

    [Then("the container {string} in the path {string} has the fields {string} and the key field {string}")]
    public void TheContainerHasTheFieldsAndTheKeyField(string container, string path, string fields, string keyField)
    {
        var held = Held(container, path);

        held.Nodes.Select(node => node.Name).OrderBy(name => name, StringComparer.Ordinal)
            .ShouldBe(fields.Split(',').Select(field => field.Trim()).OrderBy(name => name, StringComparer.Ordinal));
        held.Keys.Single().KeyFields.Single().LocalField.Name.ShouldBe(keyField);
    }

    [Then("the foreign key of {string} references the container {string} in the path {string} by its field {string}")]
    public void TheForeignKeyReferences(string container, string referenced, string referencedPath, string field)
    {
        var foreign = Held(container, "sales").Keys.Single(key => key.ReferencedContainer is not null);

        foreign.ReferencedContainer!.Name.ShouldBe(referenced);
        foreign.ReferencedContainer.Parent.Name.ShouldBe(referencedPath);
        foreign.KeyFields.Single().ReferencedField!.Name.ShouldBe(field);
    }

    [Then("the container {string} in the path {string} is referenced by {string}")]
    public void TheContainerIsReferencedBy(string container, string path, string owner)
        => Held(container, path).ReferencingKeys.Value!.Select(binding => binding.Owner.Name).ShouldBe([owner]);

    [Then("the container {string} in the path {string} is referenced by nothing")]
    public void TheContainerIsReferencedByNothing(string container, string path)
        => Held(container, path).ReferencingKeys.Value!.ShouldBeEmpty();

    private IDataContainer Held(string container, string path)
    {
        var found = state.Store.ShouldNotBeNull().Path(path).Value.ShouldNotBeNull().Container(container);
        found.IsSuccess.ShouldBeTrue(found.CurrentMessage);
        return found.Value!;
    }

    private void Add(string path, string container, List<string> fields, string key)
    {
        if (!state.PathOrder.Contains(path))
            state.PathOrder.Add(path);

        var fieldRows = fields
            .Select((name, ordinal) => new DataContainerFieldConfiguration { Id = Guid.NewGuid(), Name = name, Ordinal = ordinal })
            .ToList();
        var keyField = fieldRows.Single(field => string.Equals(field.Name, key, StringComparison.Ordinal));
        state.Containers[(path, container)] = new DataContainerConfiguration
        {
            Id = Guid.NewGuid(),
            Name = container,
            TypeId = "Endpoint",
            Fields = fieldRows,
            Keys =
            [
                new DataContainerKeyConfiguration
                {
                    Id = Guid.NewGuid(), Name = $"Physical_{container}", TypeId = "Physical",
                    KeyFields = [new DataContainerKeyFieldConfiguration { Id = Guid.NewGuid(), DataContainerFieldId = keyField.Id, Ordinal = 0 }],
                },
            ],
        };
    }

    // The foreign key of the Orders container: its field ReferenceKey holds the referenced key's value. It states the referenced key by id, or by names alone.
    private static DataContainerKeyConfiguration Foreign(string referencedKeyName, string? referencedContainerName, Guid? referencedKeyId) => new()
    {
        Id = Guid.NewGuid(),
        Name = "FK_Orders_Reference",
        TypeId = "Foreign",
        ReferencedKeyId = referencedKeyId,
        ReferencedContainerName = referencedContainerName,
        ReferencedKeyName = referencedKeyName,
        KeyFields = [new DataContainerKeyFieldConfiguration { Id = Guid.NewGuid(), Name = "ReferenceKey", Ordinal = 0 }],
    };

    private async System.Threading.Tasks.Task Build(string order, IReadOnlyCollection<string>? slice)
    {
        var paths = order.Split(',').Select(name => name.Trim()).Select(name => new DataPathConfiguration
        {
            Id = Guid.NewGuid(),
            Name = name,
            Containers = [.. state.Containers.Where(entry => string.Equals(entry.Key.Path, name, StringComparison.Ordinal)).Select(entry => entry.Value)],
        }).ToList();

        var builder = new GenericDataStoreBuilder(FormatTypes.NotFound);
        builder.Configure(new DataStoreImplementationConfiguration { Id = Guid.NewGuid(), ConnectionId = Guid.NewGuid(), Name = "Prd", Paths = paths })
            .IsSuccess.ShouldBeTrue();
        if (slice is not null)
            builder.DeclareSlice(slice);

        state.Answer = await builder.Build(TestContext.Current.CancellationToken);
        state.Store = state.Answer.IsSuccess ? state.Answer.Value : null;
    }
}
