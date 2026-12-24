using System.Text.Json.Serialization;

namespace MemberRegistration.Models;

public sealed record LegacyMemberPayload
{
    [JsonPropertyName("member")]
    public required LegacyMember Member { get; init; }
}
