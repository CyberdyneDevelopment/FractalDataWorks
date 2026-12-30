using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.CalculationNodeOptions;
using Fdw.Services.Calculations.Abstractions.TreeResultCodes;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Calculations.Abstractions.Trees;

/// <summary>
/// The JSON form of a calculation tree: the one text the builder, the API, the storage and a future text parser share.
/// </summary>
/// <remarks>
/// A node is <c>{ "op": "Add", "args": [ ... ] }</c>. Field and Ref carry <c>name</c>; Constant carries <c>value</c> or
/// <c>flag</c>; Round carries <c>places</c> and <c>mode</c>; When names its operands <c>if</c>, <c>then</c> and <c>else</c>.
/// Reading is syntactic: it refuses text that is not a tree and an operator that does not exist; the array validator checks
/// the rest.
/// </remarks>
public static class CalculationTreeJson
{
    /// <summary>Writes a tree as JSON text.</summary>
    /// <param name="node">The tree.</param>
    /// <returns>The JSON text.</returns>
    public static string Write(CalculationNode node)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteNode(writer, node);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Reads a tree from JSON text.</summary>
    /// <param name="json">The JSON text.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The tree, or the refusal.</returns>
    [ReturnsResultCodes(22010, 22018, 91010)]
    public static Result<CalculationNode> Read(string json, ILogger logger)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return ReadNode(document.RootElement, logger);
        }
        catch (JsonException exception)
        {
            return Invalid<CalculationNode>(exception.Message, logger);
        }
    }

    private static void WriteNode(Utf8JsonWriter writer, CalculationNode node)
    {
        writer.WriteStartObject();
        writer.WriteString("op", node.Op);
        WriteMembers(writer, node);
        WriteOperands(writer, node);
        writer.WriteEndObject();
    }

    private static void WriteMembers(Utf8JsonWriter writer, CalculationNode node)
    {
        if (node.Name is not null)
        {
            writer.WriteString("name", node.Name);
        }

        if (node.Value is { } value)
        {
            writer.WriteNumber("value", value);
        }

        if (node.Flag is { } flag)
        {
            writer.WriteBoolean("flag", flag);
        }

        if (node.Places is { } places)
        {
            writer.WriteNumber("places", places);
        }

        if (node.Mode is not null)
        {
            writer.WriteString("mode", node.Mode);
        }
    }

    private static void WriteOperands(Utf8JsonWriter writer, CalculationNode node)
    {
        var names = CalculationNodeTypes.ByName(node.Op).OperandNames;
        if (names.Count > 0 && names.Count == node.Operands.Count)
        {
            for (var i = 0; i < names.Count; i++)
            {
                writer.WritePropertyName(names[i]);
                WriteNode(writer, node.Operands[i]);
            }

            return;
        }

        if (node.Operands.Count == 0)
        {
            return;
        }

        writer.WriteStartArray("args");
        foreach (var operand in node.Operands)
        {
            WriteNode(writer, operand);
        }

        writer.WriteEndArray();
    }

    [ReturnsResultCodes(22010, 22018, 91010)]
    private static Result<CalculationNode> ReadNode(JsonElement element, ILogger logger)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return Invalid<CalculationNode>("a node must be a JSON object", logger);
        }

        var op = element.TryGetProperty("op", out var opElement) && opElement.ValueKind == JsonValueKind.String ? opElement.GetString() : null;
        if (op is null || string.IsNullOrWhiteSpace(op))
        {
            return Invalid<CalculationNode>("a node needs an 'op' text", logger);
        }

        var option = CalculationNodeTypes.ByName(op);
        if (ReferenceEquals(option, CalculationNodeTypes.NotFound))
        {
            return Failure.From(CalculationTreeResultCodes.ByName("NodeOperatorUnknown"),
                logger, ResultDetails.Create("node", op, "reason", $"'{op}' is not a calculation operator"));
        }

        return ReadParts(element, op, option, logger);
    }

    [ReturnsResultCodes(22010, 22018, 91010)]
    private static Result<CalculationNode> ReadParts(JsonElement element, string op, ICalculationNodeType option, ILogger logger)
    {
        var members = ReadMembers(element, logger);
        if (!members.HasSucceeded(out var membersValue))
        {
            return members.PassUp<CalculationNode>();
        }

        var operands = ReadOperands(element, option, logger);
        if (!operands.HasSucceeded(out var operandsValue))
        {
            return operands.PassUp<CalculationNode>();
        }

        var parts = membersValue!;
        return Result<CalculationNode>.Succeeded(new CalculationNode(op, parts.Name, parts.Value, parts.Flag, parts.Places, parts.Mode, operandsValue!));
    }

    [ReturnsResultCodes(22018)]
    private static Result<CalculationNodeMembers> ReadMembers(JsonElement element, ILogger logger)
    {
        var members = new CalculationNodeMembers();
        if (element.TryGetProperty("name", out var name))
        {
            members.Name = name.ValueKind == JsonValueKind.String ? name.GetString() : null;
            if (members.Name is null)
            {
                return Invalid<CalculationNodeMembers>("'name' must be text", logger);
            }
        }

        if (element.TryGetProperty("mode", out var mode))
        {
            members.Mode = mode.ValueKind == JsonValueKind.String ? mode.GetString() : null;
            if (members.Mode is null)
            {
                return Invalid<CalculationNodeMembers>("'mode' must be text", logger);
            }
        }

        return ReadNumbers(element, members, logger);
    }

    [ReturnsResultCodes(22018)]
    private static Result<CalculationNodeMembers> ReadNumbers(JsonElement element, CalculationNodeMembers members, ILogger logger)
    {
        if (element.TryGetProperty("value", out var value))
        {
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var number))
            {
                return Invalid<CalculationNodeMembers>("'value' must be an exact decimal number", logger);
            }

            members.Value = number;
        }

        if (element.TryGetProperty("places", out var places))
        {
            if (places.ValueKind != JsonValueKind.Number || !places.TryGetInt32(out var count))
            {
                return Invalid<CalculationNodeMembers>("'places' must be a whole number", logger);
            }

            members.Places = count;
        }

        return ReadFlag(element, members, logger);
    }

    [ReturnsResultCodes(22018)]
    private static Result<CalculationNodeMembers> ReadFlag(JsonElement element, CalculationNodeMembers members, ILogger logger)
    {
        if (element.TryGetProperty("flag", out var flag))
        {
            if (flag.ValueKind != JsonValueKind.True && flag.ValueKind != JsonValueKind.False)
            {
                return Invalid<CalculationNodeMembers>("'flag' must be true or false", logger);
            }

            members.Flag = flag.GetBoolean();
        }

        return Result<CalculationNodeMembers>.Succeeded(members);
    }

    [ReturnsResultCodes(22010, 22018, 91010)]
    private static Result<IReadOnlyList<CalculationNode>> ReadOperands(JsonElement element, ICalculationNodeType option, ILogger logger)
    {
        var names = option.OperandNames;
        var operands = new List<CalculationNode>();
        if (names.Count > 0)
        {
            foreach (var name in names)
            {
                if (!element.TryGetProperty(name, out var child))
                {
                    return Invalid<IReadOnlyList<CalculationNode>>($"a {option.Name} needs '{name}'", logger);
                }

                var node = ReadNode(child, logger);
                if (!node.HasSucceeded(out var nodeValue))
                {
                    return node.PassUp<IReadOnlyList<CalculationNode>>();
                }

                operands.Add(nodeValue!);
            }

            return Result<IReadOnlyList<CalculationNode>>.Succeeded(operands);
        }

        return ReadArgs(element, operands, logger);
    }

    [ReturnsResultCodes(22010, 22018, 91010)]
    private static Result<IReadOnlyList<CalculationNode>> ReadArgs(JsonElement element, List<CalculationNode> operands, ILogger logger)
    {
        if (!element.TryGetProperty("args", out var args))
        {
            return Result<IReadOnlyList<CalculationNode>>.Succeeded(operands);
        }

        if (args.ValueKind != JsonValueKind.Array)
        {
            return Invalid<IReadOnlyList<CalculationNode>>("'args' must be an array", logger);
        }

        foreach (var item in args.EnumerateArray())
        {
            var node = ReadNode(item, logger);
            if (!node.HasSucceeded(out var nodeValue))
            {
                return node.PassUp<IReadOnlyList<CalculationNode>>();
            }

            operands.Add(nodeValue!);
        }

        return Result<IReadOnlyList<CalculationNode>>.Succeeded(operands);
    }

    [ReturnsResultCodes(22018)]
    private static Result<T> Invalid<T>(string reason, ILogger logger) =>
        Failure.From(CalculationTreeResultCodes.ByName("TreeJsonInvalid"),
            logger, ResultDetails.Create("node", "json", "reason", reason));
}
