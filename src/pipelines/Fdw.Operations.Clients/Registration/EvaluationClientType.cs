using System;
using System.Net.Http;
using Fdw.Collections;
using Fdw.Web.Clients.Abstractions.Registration;
using Fdw.Web.Http.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Results;

namespace Fdw.Operations.Clients;

/// <summary>
/// Implementation for the Evaluation API client.
/// </summary>
// TClient uniquely identifies this option — ServiceTypeBase.Id is computed from typeof(TService).FullName + typeof(TFactory).FullName
[Implementation(typeof(ApiClientTypes), "EvaluationClient")]
public sealed class EvaluationClientType : ApiClientTypeBase<EvaluationApiClient>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EvaluationClientType"/> class.
    /// </summary>
    public EvaluationClientType() : base("EvaluationClient", "Evaluation API Client") {
        Configuration(builder =>
        {
            builder.Services.AddApiHttpClient(Name);
                    return GenericResult<IHostApplicationBuilder>.Success(builder);
});

        Registration((builder, loggerFactory) =>
        {
            builder.Services.AddScoped<EvaluationApiClient>(sp =>
            {
                var logger = sp.GetService<ILogger<EvaluationApiClient>>() ?? NullLogger<EvaluationApiClient>.Instance;
                return new EvaluationApiClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(Name), logger);
            });
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });
 }

}
