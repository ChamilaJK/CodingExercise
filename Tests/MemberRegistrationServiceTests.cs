using System.Text.Json;
using MemberRegistration.Models;
using MemberRegistration.Services;
using static MemberRegistration.Tests.RegistrationTestData;

namespace MemberRegistration.Tests;

public class MemberRegistrationServiceTests
{
    private readonly MemberRegistrationService _service = new(
        new FixedTimeProvider(new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void CrmJson_DeserializesWithDefaultCaseSensitiveOptions()
    {
        const string json = """
            {
              "firstName": "Alex",
              "lastName": "Nguyen",
              "dateOfBirth": "1990-04-12",
              "email": "alex.nguyen@example.com",
              "membershipType": "Single",
              "registeredAt": "2026-06-01T09:00:00Z"
            }
            """;

        Assert.Equal(ValidInput(), JsonSerializer.Deserialize<MemberRegistrationRequest>(json));
    }

    [Fact]
    public void ValidRegistration_MapsToLegacyPayload()
    {
        var outcome = _service.Translate(ValidInput());

        Assert.True(outcome.IsValid);
        Assert.NotNull(outcome.Payload);
        AssertLegacyPayload(outcome.Payload);
    }

    [Theory]
    [InlineData("firstName", null)]
    [InlineData("firstName", "")]
    [InlineData("firstName", " ")]
    [InlineData("lastName", null)]
    [InlineData("lastName", "")]
    [InlineData("lastName", " ")]
    [InlineData("dateOfBirth", null)]
    [InlineData("dateOfBirth", "")]
    [InlineData("dateOfBirth", " ")]
    [InlineData("email", null)]
    [InlineData("email", "")]
    [InlineData("email", " ")]
    [InlineData("membershipType", null)]
    [InlineData("membershipType", "")]
    [InlineData("membershipType", " ")]
    public void MissingRequiredField_ReturnsFieldError(string field, string? value)
    {
        var input = ValidInput();
        input = field switch
        {
            "firstName" => input with { FirstName = value },
            "lastName" => input with { LastName = value },
            "dateOfBirth" => input with { DateOfBirth = value },
            "email" => input with { Email = value },
            "membershipType" => input with { MembershipType = value },
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };

        var outcome = _service.Translate(input);

        Assert.False(outcome.IsValid);
        Assert.Null(outcome.Payload);
        var error = Assert.Single(outcome.Errors);
        Assert.Equal(field, error.Field);
        Assert.Equal($"{field} is required.", error.Message);
    }

    [Fact]
    public void MultipleInvalidFields_ReturnAllErrorsWithoutPayload()
    {
        var outcome = _service.Translate(new MemberRegistrationRequest());

        Assert.False(outcome.IsValid);
        Assert.Null(outcome.Payload);
        Assert.Equal(
            new[] { "dateOfBirth", "email", "firstName", "lastName", "membershipType" },
            outcome.Errors.Select(error => error.Field).OrderBy(field => field, StringComparer.Ordinal));
        Assert.All(outcome.Errors, error => Assert.Equal($"{error.Field} is required.", error.Message));
    }

    [Fact]
    public void NullPayload_ReturnsBodyError()
    {
        var outcome = _service.Translate(null);

        Assert.False(outcome.IsValid);
        Assert.Null(outcome.Payload);
        var error = Assert.Single(outcome.Errors);
        Assert.Equal("body", error.Field);
        Assert.Equal("Request payload cannot be null.", error.Message);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("a@b..com")]
    [InlineData("a@-b.com")]
    [InlineData("a@b-.com")]
    [InlineData("a@!.x")]
    [InlineData("a..b@example.com")]
    [InlineData("abc.@example.com")]
    [InlineData("\"x@y.z\"@localhost")]
    public void InvalidEmail_ReturnsEmailError(string email)
    {
        var outcome = _service.Translate(ValidInput() with { Email = email });

        Assert.False(outcome.IsValid);
        Assert.Null(outcome.Payload);
        var error = Assert.Single(outcome.Errors);
        Assert.Equal("email", error.Field);
        Assert.Contains("plausible", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("a.b@example.com")]
    [InlineData("\"a..b\"@example.com")]
    [InlineData("\"x@y.z\"@example.com")]
    public void PlausibleEmail_IsAccepted(string email)
    {
        Assert.True(_service.Translate(ValidInput() with { Email = email }).IsValid);
    }

    [Theory]
    [InlineData(64, true)]
    [InlineData(65, false)]
    public void EmailLocalPart_IsLimitedTo64Bytes(int length, bool valid)
    {
        var email = new string('a', length) + "@example.com";

        Assert.Equal(valid, _service.Translate(ValidInput() with { Email = email }).IsValid);
    }

    [Theory]
    [InlineData(32, true)]
    [InlineData(33, false)]
    public void EmailLocalPart_CountsUtf8Bytes(int length, bool valid)
    {
        var email = new string('é', length) + "@example.com";

        Assert.Equal(valid, _service.Translate(ValidInput() with { Email = email }).IsValid);
    }

    [Fact]
    public void InvalidMembershipType_ReturnsMembershipError()
    {
        var outcome = _service.Translate(ValidInput() with { MembershipType = "Premium" });

        Assert.False(outcome.IsValid);
        Assert.Null(outcome.Payload);
        var error = Assert.Single(outcome.Errors);
        Assert.Equal("membershipType", error.Field);
        Assert.Equal("membershipType must be one of: Single, Family, Couple.", error.Message);
    }

    [Theory]
    [InlineData("Single", "S")]
    [InlineData("Family", "F")]
    [InlineData("family", "F")]
    [InlineData("Couple", "C")]
    public void MembershipType_MapsToPlanCode(string membershipType, string planCode)
    {
        var outcome = _service.Translate(ValidInput() with
        {
            MembershipType = membershipType
        });

        Assert.True(outcome.IsValid);
        Assert.Equal(planCode, outcome.Payload!.Member.PlanCode);
    }

    [Fact]
    public void TrimmedName_IsWhatTheLegacyPayloadReceives()
    {
        var outcome = _service.Translate(ValidInput() with { FirstName = "  Alex  " });

        Assert.True(outcome.IsValid);
        Assert.Equal("Alex", outcome.Payload!.Member.GivenName);
    }

    [Theory]
    [InlineData("1990-04-12", "12/04/1990")]
    [InlineData("04/05/1990", "04/05/1990")]
    [InlineData("31/12/1990", "31/12/1990")]
    [InlineData("2000-02-29", "29/02/2000")]
    public void DateOfBirth_IsConvertedToLegacyFormat(string dateOfBirth, string expected)
    {
        var outcome = _service.Translate(ValidInput() with
        {
            DateOfBirth = dateOfBirth
        });

        Assert.True(outcome.IsValid);
        Assert.Equal(expected, outcome.Payload!.Member.Dob);
    }

    [Theory]
    [InlineData("not-a-date")]
    [InlineData("12/31/1990")]
    [InlineData("02/29/2000")]
    [InlineData("02/29/1900")]
    [InlineData("1990-04-12T00:00:00Z")]
    public void InvalidDate_ReturnsDateError(string dateOfBirth)
    {
        var outcome = _service.Translate(ValidInput() with
        {
            DateOfBirth = dateOfBirth
        });

        Assert.False(outcome.IsValid);
        Assert.Null(outcome.Payload);
        var error = Assert.Single(outcome.Errors);
        Assert.Equal("dateOfBirth", error.Field);
        Assert.Equal("dateOfBirth must be a valid date in yyyy-MM-dd or dd/MM/yyyy format.", error.Message);
    }

    [Theory]
    [InlineData("0001-01-01", false)]
    [InlineData("1899-12-31", false)]
    [InlineData("1900-01-01", true)]
    [InlineData("2025-12-31", true)]
    [InlineData("2026-01-01", true)]
    [InlineData("2026-12-31", true)]
    [InlineData("2027-01-01", false)]
    [InlineData("2990-01-01", false)]
    public void BirthYear_IsWithinAllowedRange(string dateOfBirth, bool valid)
    {
        var outcome = _service.Translate(ValidInput() with { DateOfBirth = dateOfBirth });

        Assert.Equal(valid, outcome.IsValid);
        if (!valid)
        {
            Assert.Equal("dateOfBirth", Assert.Single(outcome.Errors).Field);
        }
    }

    [Fact]
    public void BirthYear_UsesInjectedUtcClock()
    {
        var service = new MemberRegistrationService(
            new FixedTimeProvider(new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)));

        var outcome = service.Translate(ValidInput() with { DateOfBirth = "2027-12-31" });

        Assert.True(outcome.IsValid);
    }

    [Theory]
    [InlineData("firstName", 100, true)]
    [InlineData("firstName", 101, false)]
    [InlineData("lastName", 100, true)]
    [InlineData("lastName", 101, false)]
    public void NameLength_IsLimited(string field, int length, bool valid)
    {
        var input = ValidInput();
        input = field == "firstName"
            ? input with { FirstName = new string('a', length) }
            : input with { LastName = new string('a', length) };

        var outcome = _service.Translate(input);

        Assert.Equal(valid, outcome.IsValid);
        if (!valid)
        {
            Assert.Equal(field, Assert.Single(outcome.Errors).Field);
        }
    }

    [Theory]
    [InlineData("firstName", "Alex\0")]
    [InlineData("lastName", "Nguyen\n")]
    [InlineData("email", "alex@example.com\t")]
    [InlineData("dateOfBirth", "1990-04-12\n")]
    [InlineData("membershipType", "Single\r")]
    public void ControlCharacters_AreRejected(string field, string value)
    {
        var input = ValidInput();
        input = field switch
        {
            "firstName" => input with { FirstName = value },
            "lastName" => input with { LastName = value },
            "email" => input with { Email = value },
            "dateOfBirth" => input with { DateOfBirth = value },
            "membershipType" => input with { MembershipType = value },
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };

        var outcome = _service.Translate(input);

        Assert.Equal(field, Assert.Single(outcome.Errors).Field);
    }

    [Fact]
    public void EmailLongerThan254Characters_IsRejected()
    {
        var email = new string('a', 65) + "@" + new string('b', 63) + "." +
                    new string('c', 63) + "." + new string('d', 62);

        var outcome = _service.Translate(ValidInput() with { Email = email });

        Assert.Equal("email", Assert.Single(outcome.Errors).Field);
        Assert.Contains("254", outcome.Errors[0].Message);
    }

    [Fact]
    public void EmailAtMaximumLength_IsAccepted()
    {
        var email = new string('a', 64) + "@" + new string('b', 63) + "." +
                    new string('c', 63) + "." + new string('d', 61);

        Assert.Equal(254, email.Length);
        Assert.True(_service.Translate(ValidInput() with { Email = email }).IsValid);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}