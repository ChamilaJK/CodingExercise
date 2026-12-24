using System.Text.Json;
using System.Text.Json.Nodes;
using MemberRegistration.Models;

namespace MemberRegistration.Tests;

internal static class RegistrationTestData
{
    public static void AssertLegacyPayload(LegacyMemberPayload payload)
    {
        const string expectedJson = """
            {
              "member": {
                "given_name": "Alex",
                "family_name": "Nguyen",
                "dob": "12/04/1990",
                "contact": {
                  "email": "alex.nguyen@example.com"
                },
                "plan_code": "S",
                "source": "MILKYWAY"
              }
            }
            """;

        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expectedJson), JsonNode.Parse(json)),
            $"Unexpected legacy JSON: {json}");
    }

    public static MemberRegistrationRequest ValidInput() => new()
    {
        FirstName = "Alex",
        LastName = "Nguyen",
        DateOfBirth = "1990-04-12",
        Email = "alex.nguyen@example.com",
        MembershipType = "Single"
    };
}
