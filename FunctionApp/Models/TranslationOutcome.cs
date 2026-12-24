namespace MemberRegistration.Models;

public sealed record TranslationOutcome
{
    public bool IsValid { get; init; }
    public LegacyMemberPayload? Payload { get; init; }
    public IReadOnlyList<FieldError> Errors { get; init; } = [];

    public static TranslationOutcome Valid(LegacyMemberPayload payload) =>
        new() { IsValid = true, Payload = payload };

    public static TranslationOutcome Invalid(IEnumerable<FieldError> errors) =>
        new() { IsValid = false, Errors = errors.ToList() };
}
