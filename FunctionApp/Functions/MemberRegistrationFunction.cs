using System.Text.Json;
using System.Text.Json.Serialization;
using MemberRegistration.Models;
using MemberRegistration.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace MemberRegistration.Functions;

public sealed class MemberRegistrationFunction(
    IMemberRegistrationService registrationService,
    ILogger<MemberRegistrationFunction> logger)
{   
    private const int MaximumBodyBytes = 64 * 1024;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip
    };

    [Function("MemberRegistration")]
    public async Task<IActionResult> Run(
        [HttpTrigger(
            AuthorizationLevel.Function,
            "post",
            Route = "registrations/translate")] HttpRequest req)
    {
        if (req.ContentLength > MaximumBodyBytes)
        {
            return PayloadTooLarge();
        }

        var buffer = new byte[MaximumBodyBytes + 1];
        var bytesRead = 0;
        while (bytesRead < buffer.Length)
        {
            var count = await req.Body.ReadAsync(buffer.AsMemory(bytesRead), req.HttpContext.RequestAborted);
            if (count == 0)
            {
                break;
            }

            bytesRead += count;
        }

        if (bytesRead > MaximumBodyBytes)
        {
            return PayloadTooLarge();
        }

        MemberRegistrationRequest? model = null;
        if (bytesRead > 0)
        {
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(buffer.AsMemory(0, bytesRead));
            }
            catch (JsonException)
            {
                logger.LogWarning("Malformed JSON payload received.");
                return new BadRequestObjectResult(new ErrorResponse(
                    "Invalid JSON",
                    [new FieldError("body", "Request body is not valid JSON.")]));
            }

            using (document)
            {
                try
                {
                    model = document.RootElement.Deserialize<MemberRegistrationRequest>(SerializerOptions);
                }
                catch (JsonException ex)
                {
                    var field = ex.Path is { Length: > 2 } path && path.StartsWith("$.", StringComparison.Ordinal)
                        ? path[2..]
                        : "body";
                    logger.LogWarning("Invalid JSON value received at {Field}.", field);
                    return new BadRequestObjectResult(new ErrorResponse(
                        "Validation failed",
                        [new FieldError(field, $"{field} has an invalid value type.")]));
                }
            }
        }

        var outcome = registrationService.Translate(model);

        if (!outcome.IsValid)
        {
            return new BadRequestObjectResult(new ErrorResponse("Validation failed", outcome.Errors));
        }

        return new OkObjectResult(outcome.Payload);
    }

    private static ObjectResult PayloadTooLarge() => new(new ErrorResponse(
        "Payload too large",
        [new FieldError("body", $"Request body must not exceed {MaximumBodyBytes} bytes.")]))
    {
        StatusCode = StatusCodes.Status413PayloadTooLarge
    };
}
