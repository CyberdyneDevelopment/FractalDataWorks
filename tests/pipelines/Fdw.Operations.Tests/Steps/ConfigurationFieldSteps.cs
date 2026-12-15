using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Fields;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.TypeCollections.Escalation;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Policies;
using Reqnroll;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of ConfigurationFields.feature (FDW-9675): what the types routes answer for a configuration field, read from the registered types themselves (the routes
/// answer exactly these). A field and a member are described alike, so a path such as "Levels.Recipients" walks from a field into the objects it holds.
/// </summary>
[Binding]
internal sealed class ConfigurationFieldSteps
{
    // What every configuration of a domain states and no type declares: the identity, the name and the members every evaluation shares.
    private static readonly string[] SharedPolicyMembers = ["Domain", "Implementation", "Id", "Name", "Description"];
    private static readonly string[] SharedEvaluationMembers = [.. SharedPolicyMembers, "IsEnabled", "FiresOnEntry", "Rules"];

    // What every object a field holds states and the description leaves out: its own Id.
    private static readonly string[] SharedObjectMembers = ["Id"];

    [Then("the evaluation type {string} reports the field {string} as a {string}")]
    public static void TheEvaluationTypeReportsTheKind(string type, string path, string kind) =>
        Assert.Equal(kind, Find(EvaluationFields(type), path).Kind.Name);

    [Then("the policy type {string} reports the field {string} as a {string}")]
    public static void ThePolicyTypeReportsTheKind(string type, string path, string kind) =>
        Assert.Equal(kind, Find(PolicyFields(type), path).Kind.Name);

    [Then("the policy type {string} lists under {string} the fields {string}")]
    public static void ThePolicyTypeListsTheFields(string type, string path, string fields) =>
        Assert.Equal(Listed(fields), Find(PolicyFields(type), path).Fields.Select(member => member.Name).ToArray());

    [Then("the policy type {string} gives the choices of {string} as the names of the escalation severities")]
    public static void TheChoicesAreTheSeverities(string type, string path) =>
        Assert.Equal(
            EscalationSeverities.All().Select(severity => severity.Name).Order(StringComparer.Ordinal).ToArray(),
            Find(PolicyFields(type), path).Choices.Order(StringComparer.Ordinal).ToArray());

    [Then("the policy type {string} gives the choices of {string} as the names of the escalation recipient types")]
    public static void TheChoicesAreTheRecipientTypes(string type, string path) =>
        Assert.Equal(
            EscalationRecipientTypes.All().Select(recipient => recipient.Name).Order(StringComparer.Ordinal).ToArray(),
            Find(PolicyFields(type), path).Choices.Order(StringComparer.Ordinal).ToArray());

    [Then("the evaluation type {string} has the field {string} pointing at {string} on {string} of the types {string}")]
    public static void TheEvaluationFieldPoints(string type, string path, string domain, string route, string types) =>
        Points(Find(EvaluationFields(type), path), domain, route, types);

    [Then("the policy type {string} has the field {string} pointing at {string} on {string} of the types {string}")]
    public static void ThePolicyFieldPoints(string type, string path, string domain, string route, string types) =>
        Points(Find(PolicyFields(type), path), domain, route, types);

    [Then("every member the configuration of each evaluation type stores is declared")]
    public static void EveryEvaluationMemberIsDeclared() =>
        Assert.Empty(
            EvaluationTypes.All().Values.SelectMany(type => Undeclared(
                type.Name, type.NewConfiguration().GetType(), SharedEvaluationMembers, [.. type.ConfigurationFields.Select(field => Describe(field))])));

    [Then("every member the configuration of each policy type stores is declared")]
    public static void EveryPolicyMemberIsDeclared() =>
        Assert.Empty(
            PolicyTypes.All().Values.SelectMany(type => Undeclared(
                type.Name, type.NewConfiguration().GetType(), SharedPolicyMembers, [.. type.ConfigurationFields.Select(field => Describe(field))])));

    [Then("no field of any evaluation or policy type disagrees with its kind")]
    public static void NoFieldDisagrees() =>
        Assert.Empty(
            EvaluationTypes.All().Values.SelectMany(type => type.ConfigurationFields.SelectMany(field => ConfigurationFieldChecks.Disagreements($"{type.Name}.{field.Name}", field.Kind, field.Fields, field.Reference)))
                .Concat(PolicyTypes.All().Values.SelectMany(type => type.ConfigurationFields.SelectMany(field => ConfigurationFieldChecks.Disagreements($"{type.Name}.{field.Name}", field.Kind, field.Fields, field.Reference)))));

    [Then("a {string} field {string} stating {word} fields and {word} reference is refused as {string}")]
    public static void ADisagreeingFieldIsRefused(string kind, string place, string fields, string reference, string text) =>
        Assert.Equal(
            text,
            Assert.Single(ConfigurationFieldChecks.Disagreements(
                place,
                ConfigurationFieldKinds.ByName(kind),
                string.Equals(fields, "one", StringComparison.Ordinal) ? [new ConfigurationMember("Member", typeof(string), true, "A member.", [])] : [],
                string.Equals(reference, "a", StringComparison.Ordinal) ? new ConfigurationFieldReference(ConfigurationReferenceDomains.ByName("Pipeline"), []) : null)));

    private static string[] Listed(string names) => names.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static void Points(Described described, string domain, string route, string types)
    {
        var reference = Assert.IsType<ConfigurationFieldReference>(described.Reference);
        Assert.Equal(domain, reference.Domain.Name);
        Assert.Equal(route, reference.Domain.Route);
        Assert.Equal(Listed(types), reference.Types.ToArray());
    }

    private static Described[] EvaluationFields(string type) =>
        [.. EvaluationTypes.All().Values.Single(candidate => string.Equals(candidate.Name, type, StringComparison.Ordinal)).ConfigurationFields.Select(field => Describe(field))];

    private static Described[] PolicyFields(string type) =>
        [.. PolicyTypes.All().Values.Single(candidate => string.Equals(candidate.Name, type, StringComparison.Ordinal)).ConfigurationFields.Select(field => Describe(field))];

    private static Described Describe(EvaluationConfigurationField field) =>
        new(field.Name, field.Choices, field.Kind, field.Fields, field.Reference);

    private static Described Describe(PolicyConfigurationField field) =>
        new(field.Name, field.Choices, field.Kind, field.Fields, field.Reference);

    private static Described Describe(ConfigurationMember member) =>
        new(member.Name, member.Choices, member.Kind, member.Fields, member.Reference);

    // A path names a field of the type, then a member of the objects it holds, then a member of theirs.
    private static Described Find(Described[] fields, string path)
    {
        var parts = path.Split('.');
        var found = Assert.Single(fields, field => string.Equals(field.Name, parts[0], StringComparison.Ordinal));
        foreach (var part in parts.Skip(1))
        {
            found = Describe(Assert.Single(found.Fields, member => string.Equals(member.Name, part, StringComparison.Ordinal)));
        }

        return found;
    }

    // Each public member the configuration class can be written through is declared, and each declared name is one it has; the same one level down, for each field that holds objects.
    private static List<string> Undeclared(string place, Type configuration, string[] shared, Described[] declared)
    {
        var stored = configuration.GetProperties().Where(property => property.CanWrite && !shared.Contains(property.Name, StringComparer.Ordinal)).ToList();
        List<string> problems =
        [
            .. stored.Where(property => !declared.Any(field => string.Equals(field.Name, property.Name, StringComparison.Ordinal))).Select(property => $"{place}.{property.Name} is stored and not declared"),
            .. declared.Where(field => !stored.Any(property => string.Equals(field.Name, property.Name, StringComparison.Ordinal))).Select(field => $"{place}.{field.Name} is declared and not stored"),
        ];
        foreach (var field in declared.Where(field => field.Kind.HasFields))
        {
            var objects = stored.Single(property => string.Equals(property.Name, field.Name, StringComparison.Ordinal)).PropertyType.GetGenericArguments()[0];
            problems.AddRange(Undeclared($"{place}.{field.Name}", objects, SharedObjectMembers, [.. field.Fields.Select(member => Describe(member))]));
        }

        return problems;
    }

    private sealed record Described(string Name, IReadOnlyList<string> Choices, IConfigurationFieldKind Kind, IReadOnlyList<ConfigurationMember> Fields, ConfigurationFieldReference? Reference);
}
