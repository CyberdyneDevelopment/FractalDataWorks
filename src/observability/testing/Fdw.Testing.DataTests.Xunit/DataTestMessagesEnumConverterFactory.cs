using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fdw.Testing.DataTests.Xunit;

/// <summary>Gives every Cucumber Messages enum its converter.</summary>
internal sealed class DataTestMessagesEnumConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
        => (JsonConverter)Activator.CreateInstance(typeof(DataTestMessagesEnumConverter<>).MakeGenericType(typeToConvert))!;
}
