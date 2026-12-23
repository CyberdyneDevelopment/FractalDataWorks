namespace Fdw.Commands.Data.Abstractions;

/// <summary>A table or a procedure of the maintained database (FDW-10372).</summary>
/// <param name="Path">The path that holds it, a schema in a SQL database.</param>
/// <param name="Name">Its name in that path, without quotes.</param>
public sealed record MaintainedObject(string Path, string Name);
