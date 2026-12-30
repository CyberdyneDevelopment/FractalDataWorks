using System;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.OData.Logging;
using Fdw.Data.OData.Results;
using Fdw.MessageLogging;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.OData;

/// <summary>
/// Translates InsertCommand to REST POST request with JSON body.
/// </summary>
/// <remarks>
/// <para>
/// Builds HTTP POST requests for creating new resources:
/// <list type="bullet">
/// <item>Method: POST</item>
/// <item>Path: Container name (e.g., "/api/Customers")</item>
/// <item>Body: JSON serialization of entity data</item>
/// <item>Content-Type: application/json</item>
/// </list>
/// </para>
/// <para>
/// JSON serialization is performed using System.Text.Json.
/// </para>
/// </remarks>
[TypeOption(typeof(ODataCommandTranslators), "ODataInsert", RestrictToCurrentCompilation = true)]
public sealed class ODataInsertTranslator : ODataCommandTranslatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ODataInsertTranslator"/> class.
    /// </summary>
    public ODataInsertTranslator()
        : base("ODataInsert")
    {
    }

    /// <summary>
    /// Translates an InsertCommand to a REST POST request.
    /// </summary>
    /// <param name="command">The data command to translate.</param>
    /// <param name="container">The container with schema metadata.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result containing the HttpRequestMessage.</returns>
    [ReturnsResultCodes(20000, 21001, 91001)]
    public override Task<Result<HttpRequestMessage>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (container == null)
            {
                return Task.FromResult<Result<HttpRequestMessage>>(
                    Failure.From(ODataResultCodes.ByName("ContainerNull"), logger));
            }

            ODataInsertTranslatorLog<ODataInsertTranslator>.Translating(logger.ForOwner<ODataInsertTranslator>(), container.Name);

            // Get entity data from metadata
            if (command.Metadata == null || !command.Metadata.TryGetValue("Data", out var dataObj) || dataObj == null)
            {
                ODataInsertTranslatorLog<ODataInsertTranslator>.InsertDataRequired(
                    logger.ForOwner<ODataInsertTranslator>(), container.Name);
                return Task.FromResult<Result<HttpRequestMessage>>(
                    Failure.From(ODataResultCodes.ByName("InsertDataRequired"), logger));
            }

            // Build relative path from container name
            var relativePath = container.Name.AsSpan().StartsWith('/')
                ? container.Name
                : $"/{container.Name}";

            // Serialize data to JSON (simple System.Text.Json serialization)
            var jsonBody = System.Text.Json.JsonSerializer.Serialize(dataObj);

            // Get HTTP POST request with JSON body
            var request = new HttpRequestMessage(HttpMethod.Post, relativePath)
            {
                Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
            };

            ODataInsertTranslatorLog<ODataInsertTranslator>.Translated(logger.ForOwner<ODataInsertTranslator>(), container.Name);

            return Task.FromResult<Result<HttpRequestMessage>>(
                Result<HttpRequestMessage>.Succeeded(request));
        }
        catch (Exception ex)
        {
            ODataInsertTranslatorLog<ODataInsertTranslator>.InsertTranslationFailed(
                logger.ForOwner<ODataInsertTranslator>(), ex, container.Name, ex.Message);
            return Task.FromResult<Result<HttpRequestMessage>>(
                Failure.From(ODataResultCodes.ByName("InsertTranslationFailed"), logger, ResultDetails.Create().With("ErrorMessage", ex.Message)));
        }
    }
}
