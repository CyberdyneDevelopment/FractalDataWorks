using Microsoft.Extensions.Logging;

namespace Fdw.MessageLogging.Generators.Tests;

/// <summary>One line a <see cref="RecordingLoggerFactory"/> took.</summary>
internal sealed record RecordedLine(string Category, int EventId, LogLevel Level, string Text);
