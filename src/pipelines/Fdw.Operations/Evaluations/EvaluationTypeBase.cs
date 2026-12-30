using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Operations.Abstractions.Fields;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// The base of every evaluation type (FDW-9499; it replaces the TypeOption base of 1.8.0), the base type of <see cref="EvaluationTypes"/>. A type's rows are in the platform
/// store, in the path <c>workflow</c>, in its own table <c>&lt;Name&gt;EvaluationConfiguration</c>. Its options derive from
/// <see cref="EvaluationTypeOptionBase{TSubject, TEvaluator, TFactory, TConfiguration}"/>, which registers them.
/// </summary>
/// <remarks>
/// Why the constructor only keeps what it is given: the collection's generated NotFound sentinel calls it with default arguments, so it reads none of them here.
/// </remarks>
/// <typeparam name="TSubject">The subjects the type's evaluator judges.</typeparam>
/// <typeparam name="TEvaluator">The evaluator the type builds.</typeparam>
/// <typeparam name="TFactory">The type's factory.</typeparam>
/// <typeparam name="TConfiguration">The type's configuration.</typeparam>
public abstract class EvaluationTypeBase<TSubject, TEvaluator, TFactory, TConfiguration>
    : ServiceTypeBase<TEvaluator, TFactory, TConfiguration>, IEvaluationType
    where TSubject : IEvaluationSubject
    where TEvaluator : IEvaluator<TSubject>
    where TFactory : IEvaluatorFactory<TEvaluator, TConfiguration>
    where TConfiguration : class, IEvaluationImplementationConfiguration
{
    // The member a refusal states when the configuration as a whole cannot be read.
    private const string ConfigurationMember = "configuration";

    // How a member is read from a request and written to an answer: the JSON of the web routes, camel-case names read without regard to case.
    private static readonly JsonSerializerOptions MemberJson = new(JsonSerializerDefaults.Web);

    private readonly IReadOnlyList<string> _judges;

    /// <summary>Initializes a new instance of the <see cref="EvaluationTypeBase{TSubject, TEvaluator, TFactory, TConfiguration}"/> class.</summary>
    /// <param name="name">The type's name, the <c>Implementation</c> of its domain rows.</param>
    /// <param name="displayName">The name the console shows.</param>
    /// <param name="description">What an evaluation of the type watches.</param>
    /// <param name="judges">The names of the <c>EvaluationSubjects</c> options an evaluation of the type judges.</param>
    /// <param name="fields">The values its evaluator measures: the fields a rule's criteria may name.</param>
    /// <param name="configurationFields">The members of the type's configuration beyond what every evaluation states, for the types route and the console.</param>
    protected EvaluationTypeBase(
        string name,
        string displayName,
        string description,
        IReadOnlyList<string> judges,
        IReadOnlyList<EvaluationField> fields,
        IReadOnlyList<EvaluationConfigurationField> configurationFields)
        : base(
            name,
            $"Evaluations:{name}",
            displayName,
            description,
            "Evaluations",
            defaultDataStoreName: () => PlatformConnection.Name,
            defaultPathName: "workflow",
            defaultContainerName: $"{name}EvaluationConfiguration")
    {
        _judges = judges;
        Fields = fields;
        foreach (var field in configurationFields)
        {
            ConfigurationFieldChecks.Require(name, field.Name, field.Kind, field.Fields, field.Reference);
        }

        ConfigurationFields = configurationFields;
    }

    /// <inheritdoc />
    /// <remarks>Every type states the permissions of <see cref="EvaluationPermissions"/>; a type with settings of its own adds them to these.</remarks>
    public override IReadOnlyDictionary<string, object> DeclaredDefaults => EvaluationPermissions.Defaults;

    /// <inheritdoc/>
    public IReadOnlyList<IEvaluationSubjectType> Judges => [.. _judges.Select(EvaluationSubjects.ByName)];

    /// <inheritdoc/>
    public IReadOnlyList<EvaluationField> Fields { get; }

    /// <inheritdoc/>
    public IReadOnlyList<EvaluationConfigurationField> ConfigurationFields { get; }

    /// <inheritdoc/>
    public abstract IEvaluationConfiguration NewConfiguration();

    /// <inheritdoc/>
    public bool JudgesSubject(IEvaluationSubjectType subject)
        => Judges.Any(judged => string.Equals(judged.Name, subject.Name, StringComparison.Ordinal));

    /// <inheritdoc/>
    /// <remarks>By default, every kind a subject the type judges attaches at; a type that is attached at fewer narrows it.</remarks>
    public virtual bool CanAttachAt(IEvaluationSubjectKind kind)
        => Judges.Any(subject => subject.AttachesAt.Any(attached => string.Equals(attached.Name, kind.Name, StringComparison.Ordinal)));

    /// <inheritdoc/>
    /// <remarks>Every kind <see cref="CanAttachAt"/> accepts, unless the type says otherwise.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Result CheckAttach(IEvaluationConfiguration configuration, IEvaluationSubjectKind kind, ILogger logger) => Result.Succeeded();

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result> Check(IEvaluationConfiguration configuration, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
        => Task.FromResult(Result.Succeeded());

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<IEvaluationConfiguration> ReadConfiguration(string evaluation, JsonElement configuration, ILogger logger)
    {
        if (NewConfiguration() is not TConfiguration read)
        {
            return Refused(evaluation, ConfigurationMember, $"is not read: the type {Name} makes a configuration that is not a {typeof(TConfiguration).Name}", logger)
                .PassUp<IEvaluationConfiguration>();
        }

        // Why none is an empty object: a type with no member of its own takes a request that states no configuration.
        var stated = configuration.ValueKind == JsonValueKind.Object
            ? configuration.EnumerateObject().ToList()
            : configuration.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? [] : null;
        if (stated is null)
        {
            return Refused(evaluation, ConfigurationMember, "is not an object", logger).PassUp<IEvaluationConfiguration>();
        }

        foreach (var member in stated)
        {
            if (!ConfigurationFields.Any(field => string.Equals(field.Name, member.Name, StringComparison.OrdinalIgnoreCase)))
            {
                return Refused(evaluation, member.Name, $"is not one the type {Name} takes; it takes {Taken}", logger).PassUp<IEvaluationConfiguration>();
            }
        }

        foreach (var field in ConfigurationFields)
        {
            var value = stated.Find(member => string.Equals(member.Name, field.Name, StringComparison.OrdinalIgnoreCase)).Value;
            if (value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            {
                if (field.IsRequired)
                {
                    return Refused(evaluation, field.Name, "is required and the request does not state it", logger).PassUp<IEvaluationConfiguration>();
                }

                continue;
            }

            var member = ReadMember(read, field, value, evaluation, logger);
            if (!member.IsSuccess)
            {
                return member.PassUp<IEvaluationConfiguration>();
            }
        }

        return Result<IEvaluationConfiguration>.Succeeded(read);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<JsonObject> WriteConfiguration(IEvaluationConfiguration configuration, ILogger logger)
    {
        if (configuration is not TConfiguration own)
        {
            return Refused(configuration.Name, ConfigurationMember, $"is a {configuration.GetType().Name}, not a configuration of the type {Name}", logger).PassUp<JsonObject>();
        }

        var written = new JsonObject();
        foreach (var field in ConfigurationFields)
        {
            var member = WriteMember(own, field, logger);
            if (!member.HasSucceeded(out var memberValue))
            {
                return member.PassUp<JsonObject>();
            }

            written[JsonNamingPolicy.CamelCase.ConvertName(field.Name)] = memberValue;
        }

        return Result<JsonObject>.Succeeded(written);
    }

    /// <summary>
    /// Reads one member the request states into the configuration: by default the configuration's property of the field's name, read as the property's type, and refused
    /// when it is not one of the field's choices. A type whose member is a list of child rows overrides this for that member and builds the rows.
    /// </summary>
    /// <param name="configuration">The configuration being read.</param>
    /// <param name="field">The member's declaration.</param>
    /// <param name="value">The value the request states, never null.</param>
    /// <param name="evaluation">The evaluation's name, for the refusal.</param>
    /// <param name="logger">The logger a refusal is logged through.</param>
    /// <returns>Success, or the refusal of the member.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual Result ReadMember(TConfiguration configuration, EvaluationConfigurationField field, JsonElement value, string evaluation, ILogger logger)
    {
        if (typeof(TConfiguration).GetProperty(field.Name) is not { CanWrite: true } property)
        {
            return Refused(evaluation, field.Name, $"is declared by the type {Name} and its configuration has no member of that name", logger);
        }

        object? read;
        try
        {
            read = value.Deserialize(property.PropertyType, MemberJson);
        }
        catch (JsonException ex)
        {
            // The exception's text can repeat the value the request stated: it goes to the server log, and the caller is told the member.
            EvaluationLog<EvaluationTypeBase<TSubject, TEvaluator, TFactory, TConfiguration>>.ConfigurationMemberNotBound(logger.ForOwner<EvaluationTypeBase<TSubject, TEvaluator, TFactory, TConfiguration>>(), evaluation, field.Name, ex.Message);
            return Refused(evaluation, field.Name, $"is not a {field.ValueType.Name}", logger);
        }

        if (field.Choices.Count > 0 && read is string chosen && !field.Choices.Contains(chosen, StringComparer.Ordinal))
        {
            return Refused(evaluation, field.Name, $"is '{chosen}', which is not one of {string.Join(", ", field.Choices)}", logger);
        }

        property.SetValue(configuration, read);
        return Result.Succeeded();
    }

    /// <summary>Writes one member of the configuration: by default its property of the field's name, as JSON. A type whose member is a list of child rows overrides this for it.</summary>
    /// <param name="configuration">The configuration.</param>
    /// <param name="field">The member's declaration.</param>
    /// <param name="logger">The logger a refusal is logged through.</param>
    /// <returns>The member's value; a None when it is written as JSON null; or a refusal when the configuration has no member of the field's name.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual Result<JsonNode?> WriteMember(TConfiguration configuration, EvaluationConfigurationField field, ILogger logger)
    {
        if (typeof(TConfiguration).GetProperty(field.Name) is not { } property)
            return Refused(configuration.Name, field.Name, $"is declared by the type {Name} and its configuration has no member of that name", logger).PassUp<JsonNode?>();

        return JsonSerializer.SerializeToNode(property.GetValue(configuration), property.PropertyType, MemberJson) is { } node
            ? Result<JsonNode?>.Succeeded(node)
            : Result<JsonNode?>.NoValue();
    }

    /// <summary>Reads a member a request states as a list of texts, each one of the field's choices when it declares any: for a type that builds child rows from them.</summary>
    /// <param name="field">The member's declaration.</param>
    /// <param name="value">The value the request states.</param>
    /// <param name="evaluation">The evaluation's name, for the refusal.</param>
    /// <param name="logger">The logger a refusal is logged through.</param>
    /// <returns>The texts in the order stated; or the refusal of the member.</returns>
    [ReturnsResultCodes(20020, 91010)]
    protected Result<IReadOnlyList<string>> ReadTexts(EvaluationConfigurationField field, JsonElement value, string evaluation, ILogger logger)
    {
        if (value.ValueKind != JsonValueKind.Array || value.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
        {
            return Refused(evaluation, field.Name, "is not a list of texts", logger).PassUp<IReadOnlyList<string>>();
        }

        List<string> texts = [.. value.EnumerateArray().Select(item => item.GetString() ?? string.Empty)];
        var unknown = texts.Find(text => field.Choices.Count > 0 && !field.Choices.Contains(text, StringComparer.Ordinal));
        return unknown is null
            ? Result<IReadOnlyList<string>>.Succeeded(texts)
            : Refused(evaluation, field.Name, $"states '{unknown}', which is not one of {string.Join(", ", field.Choices)}", logger).PassUp<IReadOnlyList<string>>();
    }

    /// <summary>The refusal of a member of a configuration the type cannot read (<c>EvaluationConfigurationInvalid</c>, OPERATIONS-20020).</summary>
    /// <param name="evaluation">The evaluation's name.</param>
    /// <param name="member">The member.</param>
    /// <param name="reason">What is wrong with it.</param>
    /// <param name="logger">The logger the refusal is logged through.</param>
    /// <returns>The refusal.</returns>
    [ReturnsResultCodes(20020)]
    protected Result Refused(string evaluation, string member, string reason, ILogger logger) =>
        Failure.From(
            OperationsResultCodes.ByName("EvaluationConfigurationInvalid"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("EvaluationType", Name).With("Member", member).With("Reason", reason));

    private string Taken => ConfigurationFields.Count == 0 ? "none" : string.Join(", ", ConfigurationFields.Select(declared => declared.Name));
}
