using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MemberRegistration.Functions;
using MemberRegistration.Models;
using MemberRegistration.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using static MemberRegistration.Tests.RegistrationTestData;

namespace MemberRegistration.Tests;

public class MemberRegistrationFunctionTests
{
    private readonly MemberRegistrationService _service = new(TimeProvider.System);

    [Fact]
    public async Task UnexpectedJsonField_IsIgnored()
    {
        const string json = """
            {
              "firstName": "Alex",
              "lastName": "Nguyen",
              "dateOfBirth": "1990-04-12",
              "email": "alex.nguyen@example.com",
              "membershipType": "Single",
              "registeredAt": "2026-06-01T09:00:00Z",
              "unexpectedField": { "nested": "ignored" }
            }
            """;

        var request = new DefaultHttpContext().Request;
        var bytes = Encoding.UTF8.GetBytes(json);
        using var body = new MemoryStream(bytes);
        request.Body = body;
        request.ContentLength = bytes.Length;
        var function = new MemberRegistrationFunction(_service, NullLogger<MemberRegistrationFunction>.Instance);

        var result = Assert.IsType<OkObjectResult>(await function.Run(request));
        var payload = Assert.IsType<LegacyMemberPayload>(result.Value);
        AssertLegacyPayload(payload);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("", false)]
    [InlineData("null", false)]
    public async Task EmptyOrNullBody_ReturnsBodyValidationError(string json, bool includeContentLength)
    {
        var result = Assert.IsType<BadRequestObjectResult>(await RunRequestAsync(json, includeContentLength));
        AssertErrorResponse(result, """
            {"error":"Validation failed","errors":[{"field":"body","message":"Request payload cannot be null."}]}
            """);
    }

    [Theory]
    [InlineData("{")]
    [InlineData(" ")]
    public async Task MalformedBodyWithoutContentLength_ReturnsInvalidJson(string json)
    {
        var result = Assert.IsType<BadRequestObjectResult>(await RunRequestAsync(json, false));
        AssertErrorResponse(result, """
            {"error":"Invalid JSON","errors":[{"field":"body","message":"Request body is not valid JSON."}]}
            """);
    }

    [Fact]
    public async Task ValidBodyWithoutContentLength_IsTranslated()
    {
        var json = JsonSerializer.Serialize(ValidInput());

        var result = Assert.IsType<OkObjectResult>(await RunRequestAsync(json, false));
        AssertLegacyPayload(Assert.IsType<LegacyMemberPayload>(result.Value));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("{}")]
    [InlineData("[]")]
    public async Task IgnoredRegisteredAt_AcceptsAnyJsonValue(string value)
    {
        var json = JsonSerializer.Serialize(ValidInput());
        json = json[..^1] + ",\"registeredAt\":" + value + "}";

        var result = Assert.IsType<OkObjectResult>(await RunRequestAsync(json, false));
        AssertLegacyPayload(Assert.IsType<LegacyMemberPayload>(result.Value));
    }

    [Fact]
    public async Task WrongFieldType_ReturnsFieldValidationError()
    {
        const string json = """{"membershipType":1}""";

        var result = Assert.IsType<BadRequestObjectResult>(await RunRequestAsync(json, false));
        AssertErrorResponse(result, """
            {"error":"Validation failed","errors":[{"field":"membershipType","message":"membershipType has an invalid value type."}]}
            """);
    }

    [Theory]
    [InlineData(65536, true, true)]
    [InlineData(65536, false, true)]
    [InlineData(65537, true, false)]
    [InlineData(65537, false, false)]
    public async Task RequestBodySize_IsLimitedInBytes(int size, bool includeContentLength, bool valid)
    {
        var prefix = JsonSerializer.Serialize(ValidInput())[..^1] + ",\"padding\":\"";
        const string suffix = "\"}";
        var json = prefix + new string('a', size - Encoding.UTF8.GetByteCount(prefix + suffix)) + suffix;

        var result = await RunRequestAsync(json, includeContentLength);

        if (valid)
        {
            Assert.IsType<OkObjectResult>(result);
        }
        else
        {
            var response = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status413PayloadTooLarge, response.StatusCode);
            Assert.Equal("Payload too large", Assert.IsType<ErrorResponse>(response.Value).Error);
        }
    }

    [Fact]
    public async Task BodyLimit_CountsUtf8BytesNotCharacters()
    {
        var prefix = JsonSerializer.Serialize(ValidInput())[..^1] + ",\"padding\":\"";
        const string suffix = "\"}";
        var paddingBytes = 65537 - Encoding.UTF8.GetByteCount(prefix + suffix);
        var json = prefix + new string('é', paddingBytes / 2) +
                   new string('a', paddingBytes % 2) + suffix;

        var response = Assert.IsType<ObjectResult>(await RunRequestAsync(json, false));

        Assert.Equal(StatusCodes.Status413PayloadTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task BodyLimit_DoesNotTrustUnderreportedContentLength()
    {
        var json = new string(' ', 65537);

        var response = Assert.IsType<ObjectResult>(await RunRequestAsync(json, true, 1));

        Assert.Equal(StatusCodes.Status413PayloadTooLarge, response.StatusCode);
    }

    private static void AssertErrorResponse(BadRequestObjectResult result, string expectedJson)
    {
        var response = Assert.IsType<ErrorResponse>(result.Value);
        var json = JsonSerializer.Serialize(response);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expectedJson), JsonNode.Parse(json)),
            $"Unexpected error JSON: {json}");
    }

    private async Task<IActionResult> RunRequestAsync(string json, bool includeContentLength, long? contentLength = null)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        var pipe = new Pipe(new PipeOptions(pauseWriterThreshold: 0));
        await pipe.Writer.WriteAsync(bytes);
        await pipe.Writer.CompleteAsync();
        await using var body = pipe.Reader.AsStream();
        var request = new DefaultHttpContext().Request;
        request.Body = body;
        if (includeContentLength)
        {
            request.ContentLength = contentLength ?? bytes.Length;
        }

        var function = new MemberRegistrationFunction(_service, NullLogger<MemberRegistrationFunction>.Instance);
        return await function.Run(request);
    }
}
