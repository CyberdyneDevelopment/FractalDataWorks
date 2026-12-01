namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>A thing a description search scenario made or declared.</summary>
/// <param name="Name">The name the list shows it by.</param>
/// <param name="Description">The description it was given, or null.</param>
/// <param name="FirstPart">The first part of a description of two parts, or null.</param>
/// <param name="StoreName">The data store it is, or is in; null for a data view.</param>
/// <param name="PathName">The path a container is in; null otherwise.</param>
internal sealed record ListSearchThing(string Name, string? Description, string? FirstPart, string? StoreName, string? PathName);
