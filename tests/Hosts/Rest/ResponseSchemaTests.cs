using System.Text.Json;

namespace Basil.Host.Rest.Tests;

/// <summary>Checks that schema comparisons accept matching responses and detect contract drift.</summary>
public sealed class ResponseSchemaTests
{
	/// <summary>Rejects missing fields, wrong payload types and undocumented enum values through a schema reference.</summary>
	[Theory]
	[InlineData("{\"id\":1,\"privileges\":[\"player\"]}", true)]
	[InlineData("{\"privileges\":[\"player\"]}", false)]
	[InlineData("{\"id\":\"1\",\"privileges\":[\"player\"]}", false)]
	[InlineData("{\"id\":1,\"privileges\":[\"unknown\"]}", false)]
	[Trait("Technique", "EP")]
	[Trait("Story", "RH-13")]
	[Trait("Source", "response-envelope.md")]
	public void RH_13_SchemaComparison_DetectsPayloadDrift(string payload, bool matches)
	{
		using var document = JsonDocument.Parse("""
			{
			  "components": { "schemas": { "User": {
			    "type": "object", "required": ["id", "privileges"],
			    "properties": {
			      "id": { "type": "integer" },
			      "privileges": { "type": "array", "items": { "type": "string", "enum": ["player"] } }
			    }
			  } } },
			  "schema": { "$ref": "#/components/schemas/User" }
			}
			""");
		using var actual = JsonDocument.Parse(payload);
		ResponseSchema.Errors(document.RootElement, document.RootElement.GetProperty("schema"), actual.RootElement)
			.Any().Should().Be(!matches);
	}

	/// <summary>Checks nullable alternatives, paging fields and date-time formats using hand-written examples.</summary>
	[Theory]
	[InlineData("null", true)]
	[InlineData("{\"offset\":0,\"timestamp\":\"2026-12-05T00:00:00Z\"}", true)]
	[InlineData("{\"offset\":\"0\",\"timestamp\":\"2026-12-05T00:00:00Z\"}", false)]
	[InlineData("{\"offset\":0,\"timestamp\":\"invalid\"}", false)]
	[Trait("Technique", "EP")]
	[Trait("Story", "RH-14")]
	[Trait("Source", "response-envelope.md")]
	public void RH_14_SchemaComparison_ChecksNullableMetadata(string payload, bool matches)
	{
		using var schema = JsonDocument.Parse("""
			{ "anyOf": [ { "type": "null" }, {
			  "allOf": [ { "type": "object", "required": ["offset", "timestamp"] } ],
			  "type": "object",
			  "properties": { "offset": { "type": "integer" }, "timestamp": { "type": "string", "format": "date-time" } }
			} ] }
			""");
		using var actual = JsonDocument.Parse(payload);
		ResponseSchema.Errors(schema.RootElement, schema.RootElement, actual.RootElement)
			.Any().Should().Be(!matches);
	}
}