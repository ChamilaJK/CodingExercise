using System.Globalization;
using System.Net.Mail;
using System.Text;
using MemberRegistration.Models;

namespace MemberRegistration.Services;

public sealed class MemberRegistrationService(TimeProvider timeProvider) : IMemberRegistrationService
{
    private const int MinimumBirthYear = 1900;
    private const int MaximumNameLength = 100;
    private const int MaximumEmailLength = 254;

    private static readonly Dictionary<string, string> PlanCodeMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Single"] = "S",
        ["Family"] = "F",
        ["Couple"] = "C"
    };

    private static readonly string[] AcceptedDateFormats =
    [
        "yyyy-MM-dd",
        "dd/MM/yyyy"
    ];

    public TranslationOutcome Translate(MemberRegistrationRequest? input)
    {
        if (input is null)
        {
            return TranslationOutcome.Invalid(
                [new FieldError("body", "Request payload cannot be null.")]);
        }

        var errors = new List<FieldError>();

        var firstName = input.FirstName?.Trim();
        if (string.IsNullOrWhiteSpace(firstName))
        {
            errors.Add(new FieldError("firstName", "firstName is required."));
        }
        else
        {
            ValidateText(input.FirstName!, firstName, "firstName", MaximumNameLength, errors);
        }

        var lastName = input.LastName?.Trim();
        if (string.IsNullOrWhiteSpace(lastName))
        {
            errors.Add(new FieldError("lastName", "lastName is required."));
        }
        else
        {
            ValidateText(input.LastName!, lastName, "lastName", MaximumNameLength, errors);
        }

        var email = input.Email?.Trim();
        if (string.IsNullOrWhiteSpace(email))
        {
            errors.Add(new FieldError("email", "email is required."));
        }
        else if (ValidateText(input.Email!, email, "email", MaximumEmailLength, errors) && !IsPlausibleEmail(email))
        {
            errors.Add(new FieldError("email", "email is not a plausible email address."));
        }

        string? formattedDob = null;
        if (string.IsNullOrWhiteSpace(input.DateOfBirth))
        {
            errors.Add(new FieldError("dateOfBirth", "dateOfBirth is required."));
        }
        else if (input.DateOfBirth.Any(char.IsControl))
        {
            errors.Add(new FieldError("dateOfBirth", "dateOfBirth must not contain control characters."));
        }
        else if (!DateOnly.TryParseExact(
                     input.DateOfBirth.Trim(),
                     AcceptedDateFormats,
                     CultureInfo.InvariantCulture,
                     DateTimeStyles.None,
                     out var dateOfBirth))
        {
            errors.Add(new FieldError(
                "dateOfBirth",
                "dateOfBirth must be a valid date in yyyy-MM-dd or dd/MM/yyyy format."));
        }
        else if (dateOfBirth.Year < MinimumBirthYear || dateOfBirth.Year > timeProvider.GetUtcNow().Year)
        {
            errors.Add(new FieldError(
                "dateOfBirth",
                $"dateOfBirth must be in or after {MinimumBirthYear} and no later than the current UTC year."));
        }
        else
        {
            formattedDob = dateOfBirth.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        }

        string? planCode = null;
        var membershipType = input.MembershipType?.Trim();
        if (string.IsNullOrWhiteSpace(membershipType))
        {
            errors.Add(new FieldError("membershipType", "membershipType is required."));
        }
        else if (input.MembershipType!.Any(char.IsControl))
        {
            errors.Add(new FieldError("membershipType", "membershipType must not contain control characters."));
        }
        else if (!PlanCodeMap.TryGetValue(membershipType, out planCode))
        {
            errors.Add(new FieldError(
                "membershipType",
                "membershipType must be one of: Single, Family, Couple."));
        }

        if (errors.Count > 0)
        {
            return TranslationOutcome.Invalid(errors);
        }

        var payload = new LegacyMemberPayload
        {
            Member = new LegacyMember
            {
                GivenName = firstName ?? throw new InvalidOperationException("firstName was not validated."),
                FamilyName = lastName ?? throw new InvalidOperationException("lastName was not validated."),
                Dob = formattedDob ?? throw new InvalidOperationException("dateOfBirth was not validated."),
                Contact = new LegacyContact
                {
                    Email = email ?? throw new InvalidOperationException("email was not validated.")
                },
                PlanCode = planCode ?? throw new InvalidOperationException("membershipType was not validated.")
            }
        };

        return TranslationOutcome.Valid(payload);
    }

    private static bool ValidateText(string raw, string trimmed, string field, int maximumLength, List<FieldError> errors)
    {
        if (raw.Any(char.IsControl))
        {
            errors.Add(new FieldError(field, $"{field} must not contain control characters."));
            return false;
        }

        if (trimmed.Length > maximumLength)
        {
            errors.Add(new FieldError(field, $"{field} must not exceed {maximumLength} characters."));
            return false;
        }

        return true;
    }

    private static bool IsPlausibleEmail(string email)
    {
        if (email.Any(char.IsWhiteSpace))
        {
            return false;
        }

        try
        {
            var address = new MailAddress(email);
            if (!string.Equals(address.Address, email, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var localPart = address.User;
            if (Encoding.UTF8.GetByteCount(localPart) > 64 ||
                (!localPart.StartsWith('"') &&
                 (localPart.StartsWith('.') || localPart.EndsWith('.') || localPart.Contains("..", StringComparison.Ordinal))))
            {
                return false;
            }

            var domain = address.Host;
            var asciiDomain = new IdnMapping().GetAscii(domain);
            if (asciiDomain.Length > 253)
            {
                return false;
            }

            var labels = asciiDomain.Split('.');
            return labels.Length >= 2 && labels.All(label =>
                label.Length is > 0 and <= 63 &&
                char.IsAsciiLetterOrDigit(label[0]) &&
                char.IsAsciiLetterOrDigit(label[^1]) &&
                label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'));
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            return false;
        }
    }
}
