using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace Basil.Host.Rest.Http;

internal static class OpenApiSetup
{
	private const string SchemeId = "Bearer";

	private const string Overview = """
	                                The HTTP API of Basil. Every route is under `/v1`.

	                                **Authentication.** Every route but the sign-in and `/health` needs `Authorization: Bearer <token>`. Sign in with `POST /v1/auth/login`. To learn the id of your own user, call `GET /v1/auth/session`. `/v1/me` and `/v1/sessions` redirect with 307 to the same route under your own user.

	                                **Envelope.** Every JSON answer has the shape `{ success, code, message, data, meta, errors, timestamp }`. A failed answer carries a stable `errors.code`. Images, files and Server-Sent Events are not wrapped.

	                                **Paging.** Lists take `offset` (default 0) and `limit` (default 25, at most 100; more is 422).

	                                **Live data.** Routes marked as streams use Server-Sent Events and need no content negotiation; data is up to about one second old.

	                                **Guides.** The chat commands of BasilBot and the IRC server are described at [`/docs/`](/docs/).
	                                """;

	public static IServiceCollection AddBasilOpenApi(this IServiceCollection services)
	{
		services.AddOpenApi("v1", options =>
		{
			options.ShouldInclude = description =>
				description.RelativePath?.StartsWith("v1/", StringComparison.Ordinal) == true;
			options.AddScalarTransformers();
			options.AddDocumentTransformer((document, _, _) =>
			{
				document.Info = new OpenApiInfo { Title = "Basil API", Version = "v1", Description = Overview };
				document.Components ??= new OpenApiComponents();
				document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
				document.Components.SecuritySchemes[SchemeId] = new OpenApiSecurityScheme
				{
					Type = SecuritySchemeType.Http,
					Scheme = "bearer",
					Description = "The token `POST /v1/auth/login` returns."
				};
				document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>();
				document.Components.Schemas[EnvelopeSchemas.Success] = EnvelopeSchemas.OfSuccess(document);
				document.Components.Schemas[EnvelopeSchemas.Error] = EnvelopeSchemas.OfError();
				document.Components.Schemas[EnvelopeSchemas.Meta] = EnvelopeSchemas.PageMeta();
				ApiTags.Apply(document);
				return Task.CompletedTask;
			});
			options.AddSchemaTransformer((schema, context, _) =>
			{
				// A property that is a reference type and nullable may be null; the generator marks only the value types.
				if (context.JsonPropertyInfo is { IsGetNullable: true } && schema.Type is { } declared &&
				    !declared.HasFlag(JsonSchemaType.Null))
					schema.Type = declared | JsonSchemaType.Null;

				// The generator keeps the description of a property of a referenced type aside; every schema here is inline.
				if (string.IsNullOrEmpty(schema.Description) && schema.Metadata is { } metadata &&
				    metadata.TryGetValue("x-ref-description", out var described) && described is string text)
					schema.Description = text;

				// Derived types without a discriminator value are told apart by their own properties; the generator still names "$type", which the server never writes.
				if (schema.Discriminator is not null &&
				    context.JsonTypeInfo.PolymorphismOptions?.DerivedTypes.All(derived => derived.TypeDiscriminator is null) == true)
					schema.Discriminator = null;

				var type = Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) ?? context.JsonTypeInfo.Type;
				if (!type.IsEnum) return Task.CompletedTask;

				var nullable = Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) is not null;
				var plain = schema.Type is { } kind ? kind & ~JsonSchemaType.Null : (JsonSchemaType?)null;

				// A flags enum is written as an array of the names of its flags; any other enum as one of its names.
				if (!type.IsDefined(typeof(FlagsAttribute), false))
				{
					schema.Type = (plain ?? JsonSchemaType.String) | (nullable ? JsonSchemaType.Null : 0);
					return Task.CompletedTask;
				}

				// The generator also visits the item schema set below, with the type of the flags.
				if (plain is JsonSchemaType.String or JsonSchemaType.Array) return Task.CompletedTask;

				schema.Type = JsonSchemaType.Array | (nullable ? JsonSchemaType.Null : 0);
				schema.Enum = null;
				schema.Format = null;
				schema.UniqueItems = true;
				schema.Items = new OpenApiSchema
				{
					Type = JsonSchemaType.String,
					Enum = [.. FlagsArrayConverterFactory.NamesOf(type).Select(name => (JsonNode)JsonValue.Create(name)!)]
				};
				return Task.CompletedTask;
			});
			options.AddOperationTransformer(async (operation, context, ct) =>
			{
				var metadata = context.Description.ActionDescriptor.EndpointMetadata;
				var paged = DescribePaging(operation);
				operation.Responses = new OpenApiResponses();

				if (metadata.OfType<SseRoute>().Any())
					operation.Responses["200"] = await StreamResponse.DescribeAsync(context, metadata, ct);
				else if (metadata.OfType<ResponseData>().FirstOrDefault() is { } data)
					operation.Responses[data.Status.ToString(CultureInfo.InvariantCulture)] =
						await SuccessAsync(context, data, ct);
				else
					operation.Responses["200"] = new OpenApiResponse
					{
						Description = "Success.",
						Content = new Dictionary<string, IOpenApiMediaType>
						{
							["application/json"] = new OpenApiMediaType
							{
								Schema = new OpenApiSchemaReference(EnvelopeSchemas.Success, context.Document)
							}
						}
					};

				if (metadata.OfType<RequestBody>().FirstOrDefault() is { } body)
				{
					var schema = await context.GetOrCreateSchemaAsync(body.Type, null, ct);
					// The body is read as the server reads it: a field with no "no value" form is required.
					schema.Required = new HashSet<string>(Targets.RequiredOf(body.Type));
					operation.RequestBody = new OpenApiRequestBody
					{
						Required = true,
						Content = new Dictionary<string, IOpenApiMediaType>
							{ ["application/json"] = new OpenApiMediaType { Schema = schema } }
					};
				}

				if (metadata.OfType<RequestForm>().FirstOrDefault() is { } form)
					operation.RequestBody = new OpenApiRequestBody
					{
						Required = true,
						Content = new Dictionary<string, IOpenApiMediaType>
						{
							["multipart/form-data"] = new OpenApiMediaType
							{
								Schema = new OpenApiSchema
								{
									Type = JsonSchemaType.Object,
									Required = new HashSet<string>(form.Fields.Where(field => field.Required)
										.Select(field => field.Name)),
									Properties = form.Fields.ToDictionary(field => field.Name,
										field => (IOpenApiSchema)new OpenApiSchema
										{
											Type = JsonSchemaType.String,
											Format = field.IsFile ? "binary" : null,
											Description = field.Description
										})
								}
							}
						}
					};

				if (metadata.OfType<TokenRequired>().Any())
				{
					operation.Security ??= [];
					operation.Security.Add(new OpenApiSecurityRequirement
					{
						[new OpenApiSecuritySchemeReference(SchemeId, context.Document)] = []
					});
				}

				foreach (var (status, response) in OpenApiErrors.Responses(OpenApiErrors.Of(metadata, paged)))
					operation.Responses[status] = response;
			});
		});
		return services;
	}

	// Tells a list route's paging parameters what they mean, and says whether the route has them.
	private static bool DescribePaging(OpenApiOperation operation)
	{
		var paged = false;
		foreach (var parameter in (operation.Parameters ?? []).OfType<OpenApiParameter>())
		{
			var description = parameter.Name switch
			{
				"offset" => "The number of items to skip. Defaults to 0.",
				"limit" => $"The most items to return, from 1 to {Api.MaxLimit}. Defaults to 25.",
				_ => null
			};
			if (description is null) continue;

			parameter.Description ??= description;
			paged = true;
		}

		return paged;
	}

	// The envelope with `data` described as the declared type (or a list of it).
	private static async Task<OpenApiResponse> SuccessAsync(OpenApiOperationTransformerContext context,
		ResponseData data, CancellationToken ct)
	{
		var item = await context.GetOrCreateSchemaAsync(data.Type, null, ct);
		var payload = data.IsList ? new OpenApiSchema { Type = JsonSchemaType.Array, Items = item } : item;
		return new OpenApiResponse
		{
			Description = "Success.",
			Content = new Dictionary<string, IOpenApiMediaType>
			{
				["application/json"] = new OpenApiMediaType
				{
					Schema = EnvelopeSchemas.OfSuccess(context.Document!, data.Status, payload, data.IsList)
				}
			}
		};
	}

	public static void MapDocs(this IEndpointRouteBuilder app)
	{
		app.MapOpenApi().ExcludeFromDescription();
		app.MapScalarApiReference("/docs/api",
				options =>
				{
					options.WithTitle("Basil API").WithOpenApiRoutePattern("/openapi/{documentName}.json")
						.AddDocument("v1", "Basil API")
						.WithBadgesInSidebar()
						.AddPreferredSecuritySchemes([SchemeId])
						.EnablePersistentAuthentication()
						.PreserveSchemaPropertyOrder();
				})
			.ExcludeFromDescription();
	}
}
