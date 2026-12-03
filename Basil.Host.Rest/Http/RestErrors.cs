namespace Basil.Host.Rest.Http;

/// <summary>The refusals the REST host makes itself, each with its status, code and text; a handler answers with one through <see cref="Api.Error(ApiError)"/> and its route declares it with <c>Fails</c>.</summary>
public static class RestErrors
{
	public static readonly ApiError Unauthorized = new(StatusCodes.Status401Unauthorized, "unauthorized",
		"A valid Bearer token is required.");

	public static readonly ApiError NoSuchRoute = new(StatusCodes.Status404NotFound, "notFound", "No such route.");

	public static readonly ApiError NoSuchRoom = new(StatusCodes.Status404NotFound, "notFound", "No such room.");

	public static readonly ApiError PathNumberOutOfRange = new(StatusCodes.Status422UnprocessableEntity, "invalid",
		"A number in the path is out of range.");

	public static readonly ApiError PagingOutOfRange = new(StatusCodes.Status422UnprocessableEntity, "invalid",
		$"offset must be 0 or more and limit between 1 and {Api.MaxLimit}.");

	public static readonly ApiError NameRequired = new(StatusCodes.Status422UnprocessableEntity, "invalid",
		"name is required.");

	public static readonly ApiError BodyRequired = new(StatusCodes.Status422UnprocessableEntity, "invalid",
		"A JSON body is required.");

	public static readonly ApiError BodyNotObject = new(StatusCodes.Status422UnprocessableEntity, "invalid",
		"The body must be a JSON object.");

	/// <summary>The answer for a field that is missing or of the wrong type; the answer's own text names the field, the text here is its shape.</summary>
	public static readonly ApiError BodyFieldRejected = new(StatusCodes.Status422UnprocessableEntity, "invalid",
		"A required field is missing or has the wrong type; the message names it.");

	public static readonly ApiError Malformed = new(StatusCodes.Status400BadRequest, "invalid",
		"The request could not be read: a parameter or the body is malformed or out of range.");

	public static readonly ApiError TooLarge = new(StatusCodes.Status413PayloadTooLarge, "tooLarge", Malformed.Text);

	public static readonly ApiError RateLimited = new(StatusCodes.Status429TooManyRequests,
		AdmissionRefusals.RateLimitedCode, AdmissionRefusals.RateLimitedMessage);

	public static readonly ApiError TooManyStreams = new(StatusCodes.Status429TooManyRequests,
		AdmissionRefusals.RateLimitedCode, "Too many open streams.");

	public static readonly ApiError Busy = new(StatusCodes.Status503ServiceUnavailable, AdmissionRefusals.BusyCode,
		AdmissionRefusals.BusyMessage);

	public static readonly ApiError ShuttingDown = new(StatusCodes.Status503ServiceUnavailable, "shuttingDown",
		"The server is shutting down.");

	public static readonly ApiError Internal = new(StatusCodes.Status500InternalServerError, "internalError",
		"Internal server error.");
}
