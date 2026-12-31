using System;

namespace Fdw.Services.Pipelines.Abstractions.Content;

/// <summary>One pipeline or transformation and the fingerprint of its content.</summary>
/// <param name="Kind">A <see cref="RunContentKinds"/> name.</param>
/// <param name="Id">The pipeline or transformation.</param>
/// <param name="Name">Its name when it was read.</param>
/// <param name="Fingerprint">The SHA-256 of its content form, in lower-case hexadecimal.</param>
public sealed record RunContentEntry(string Kind, Guid Id, string Name, string Fingerprint);
