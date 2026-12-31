using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cucumber.Messages;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Xunit.Logging;
using Io.Cucumber.Messages.Types;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Xunit;

/// <summary>
/// The Cucumber Messages of a run: one newline-delimited JSON file for each feature, written again after each of its scenarios, so that a run
/// that is stopped keeps what it ran.
/// </summary>
internal static class DataTestMessagesFile
{
    private static readonly ConcurrentDictionary<string, DataTestMessagesFeature> Features = new(StringComparer.Ordinal);

    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new DataTestMessagesEnumConverterFactory() },
    };

    [ReturnsResultCodes(22206)]
    public static Result Record(
        DataTestFeatureFile feature, DataTestDocument document, DataTestScenarioResult ran, TimeProvider clock, ILogger<DataTestFeatureFile> logger)
    {
        var recorded = Features.GetOrAdd(feature.Uri, _ => new DataTestMessagesFeature());
        var path = Path.Combine(
            AppContext.BaseDirectory, feature.MessagesFolder, feature.Uri.Replace('/', '_').Replace('\\', '_') + ".ndjson");
        lock (recorded)
        {
            recorded.Results[ran.Pickle.Pickle.Id] = ran;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var writer = new MessageToNdjsonWriter(
                    File.Create(path), (line, envelope) => line.Write(JsonSerializer.Serialize(envelope, Wire)));
                foreach (var envelope in DataTestMessages.Of(feature, document, recorded, clock))
                    writer.Write(envelope);
            }
            catch (IOException ex)
            {
                return Failure.From(DataTestXunitLog<DataTestFeatureFile>.MessagesNotWritten(logger, ex, path));
            }
            catch (UnauthorizedAccessException ex)
            {
                return Failure.From(DataTestXunitLog<DataTestFeatureFile>.MessagesNotWritten(logger, ex, path));
            }
        }

        return Result.Succeeded();
    }
}
