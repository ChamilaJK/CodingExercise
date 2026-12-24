using System.Text.Json.Serialization;

namespace MemberRegistration.Models;

public sealed record ErrorResponse(
    [property: JsonPropertyName("error")] string Error,
    [property: JsonPropertyName("errors")] IReadOnlyList<FieldError> Errors);
