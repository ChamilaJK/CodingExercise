using System.Text.Json.Serialization;

namespace MemberRegistration.Models;

public sealed record LegacyMember
{
    private const string DefaultSource = "MILKYWAY";

    [JsonPropertyName("given_name")]
    public required string GivenName { get; init; }

    [JsonPropertyName("family_name")]
    public required string FamilyName { get; init; }

    [JsonPropertyName("dob")]
    public required string Dob { get; init; }

    [JsonPropertyName("contact")]
    public required LegacyContact Contact { get; init; }

    [JsonPropertyName("plan_code")]
    public required string PlanCode { get; init; }

    [JsonPropertyName("source")]
    public string Source { get; init; } = DefaultSource;
}
