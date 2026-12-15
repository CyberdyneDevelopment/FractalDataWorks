namespace Fdw.Services.Descriptions;

/// <summary>
/// Rows of another container that a thing contains, each described under its own identity, where the description does not state the thing as its owner
/// (FDW-8144): a container's fields and keys are described as owned by their data store, so a container is searched by them through its own rows.
/// </summary>
/// <param name="ContainerName">The container the contained rows are in, in the same data store as the descriptions.</param>
/// <param name="ThingKeyField">The field of the thing's row that the contained rows refer to.</param>
/// <param name="RowKeyField">The field of a contained row that refers to the thing's row.</param>
/// <param name="DescriptionType">The description type of the contained rows.</param>
public sealed record DescribedRows(string ContainerName, string ThingKeyField, string RowKeyField, string DescriptionType);
