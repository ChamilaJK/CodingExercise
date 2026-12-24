using System.Text.Json.Serialization;

namespace MemberRegistration.Models;

public sealed record FieldError(
    [property: JsonPropertyName("field")] string Field,
    [property: JsonPropertyName("message")] string Message);
