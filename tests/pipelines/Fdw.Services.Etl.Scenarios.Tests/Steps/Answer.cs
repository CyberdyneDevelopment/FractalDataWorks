using System.Text.Json;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>What the host answered.</summary>
internal sealed class Answer(int status, string body)
{
    internal int Status { get; } = status;

    internal string Body { get; } = body;

    internal JsonDocument Json() => JsonDocument.Parse(Body);
}
