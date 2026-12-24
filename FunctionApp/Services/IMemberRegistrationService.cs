using MemberRegistration.Models;

namespace MemberRegistration.Services;

public interface IMemberRegistrationService
{
    TranslationOutcome Translate(MemberRegistrationRequest? input);
}
