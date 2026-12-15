namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>A thing a domain list scenario made through a create route.</summary>
/// <param name="List">The list that shows it.</param>
/// <param name="Name">Its name.</param>
/// <param name="Id">Its identity, when the create route answers one.</param>
/// <param name="Description">The description it was given; null when it was given none.</param>
/// <param name="ParameterDescription">The description of the parameter a pipeline declares; null when it declares none.</param>
/// <param name="FirstPart">For a description of two parts, its first part.</param>
internal sealed record DomainThing(
    DomainList List, string Name, string? Id, string? Description, string? ParameterDescription, string? FirstPart);
