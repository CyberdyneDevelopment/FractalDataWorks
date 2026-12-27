namespace Fdw.Services.Connections.Sql.Tests;

/// <summary>The tests that put a host's session keys in force, which holds for the whole process: they run beside no other test.</summary>
[CollectionDefinition(nameof(UserSessionKeysCollection), DisableParallelization = true)]
public sealed class UserSessionKeysCollection;
