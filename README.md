# Member Registration Azure Function

## 1. Project Overview

This project demonstrates a lightweight integration layer built using **C#/.NET
and Azure Functions (HTTP Trigger)**.

It receives a member registration JSON payload from a CRM system (simulated
using an HTTP request), validates the incoming data, transforms it into the
legacy membership system's expected JSON contract, and returns the transformed
payload.

The solution demonstrates:

- HTTP-triggered Azure Functions.
- JSON deserialization and serialization using `System.Text.Json`.
- Input validation and business rule enforcement.
- Data mapping between different API contracts.
- Date format conversion.
- Automated testing.

## 2. Integration Architecture

```text
CRM Registration
       |
       | HTTP POST (JSON)
       v
Azure Function (HTTP Trigger)
       |
       v
Deserialize CRM JSON ---- invalid JSON ----> HTTP 400
       |
       v
Validate Input ---------- invalid input ----> HTTP 400
       |
       v
Map CRM Fields to Legacy Contract
       |
       v
Serialize Legacy JSON
       |
       v
Return Transformed JSON (HTTP 200)
```

The current implementation receives and transforms registrations. It does not
call a live legacy membership API.

### Project Structure

- [FunctionApp/Functions](FunctionApp/Functions): HTTP request handling.
- [FunctionApp/Services](FunctionApp/Services): validation and translation.
- [FunctionApp/Models](FunctionApp/Models): CRM, legacy and error contracts.
- [Tests](Tests): service and function tests.

## 3. Data Transformation

Example CRM registration:

```json
{
  "firstName": "Alex",
  "lastName": "Nguyen",
  "dateOfBirth": "1990-04-12",
  "email": "alex.nguyen@example.com",
  "membershipType": "Single",
  "registeredAt": "2026-06-01T09:00:00Z"
}
```

Resulting legacy payload:

```json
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
```

### Field Mapping

| CRM field | Legacy field | Transformation |
| --- | --- | --- |
| `firstName` | `member.given_name` | Rename |
| `lastName` | `member.family_name` | Rename |
| `dateOfBirth` | `member.dob` | Format as `dd/MM/yyyy` |
| `email` | `member.contact.email` | Nest under `contact` |
| `membershipType` | `member.plan_code` | Map to legacy plan code |
| Not provided | `member.source` | Fixed value: `MILKYWAY` |

`registeredAt` is not included in the legacy contract and is not mapped.

### Membership Plan Mapping

| CRM membership type | Legacy plan code |
| --- | --- |
| Single | S |
| Couple | C |
| Family | F |

## 4. Input Validation

The registration is validated before the legacy payload is created.

| Field | Validation |
| --- | --- |
| `firstName` | Required; maximum 100 UTF-16 code units |
| `lastName` | Required; maximum 100 UTF-16 code units |
| `dateOfBirth` | Required; valid date from 1900 through the end of the current UTC year |
| `email` | Required; maximum 254 UTF-16 code units; plausible address with a local part of at most 64 UTF-8 bytes and valid domain labels |
| `membershipType` | Required; must be Single, Couple or Family |

Membership types are matched without regard to case. Accepted date of birth
formats are `yyyy-MM-dd` and `dd/MM/yyyy`; slash-separated input is always
interpreted as day/month/year. The output is formatted as `dd/MM/yyyy`; for
example, `04/05/1990` remains `04/05/1990`. Dates later than today are accepted
if they are within the current UTC year. Required fields are trimmed before
validation and mapping. Control characters are rejected in all recognized
fields. The name and email length limits are application defaults, not verified
legacy-contract limits; confirm them with the legacy system owner.

CRM property names are matched case-insensitively and unexpected JSON fields
are ignored, including `registeredAt` regardless of its JSON value. Request
bodies are limited to 65,536 bytes; larger bodies return HTTP 413. Invalid input
returns HTTP 400 and can contain multiple field errors. For a JSON value of the
wrong type, the response identifies the field; deserialization stops at the
first such error. An empty body and a JSON `null` body return a body validation
error; malformed JSON returns HTTP 400 with `error` set to `Invalid JSON`.

For example, a null request body returns:

```json
{
  "error": "Validation failed",
  "errors": [
    { "field": "body", "message": "Request payload cannot be null." }
  ]
}
```

## 5. Technology Stack

- C# / .NET 10
- Azure Functions v4 (.NET isolated worker)
- HTTP trigger with ASP.NET Core `HttpRequest` and `IActionResult`
- `System.Text.Json`
- xUnit

## 6. Run Locally

### Prerequisites

- .NET 10 SDK and runtime
- Azure Functions Core Tools v4
- Azurite for local storage when using the settings below
- Visual Studio Code or another HTTP client

Create `FunctionApp\local.settings.json` if it does not already exist:

```json
{
  "IsEncrypted": false,
  "Values": {
    "AzureWebJobsStorage": "UseDevelopmentStorage=true",
    "FUNCTIONS_WORKER_RUNTIME": "dotnet-isolated"
  }
}
```

This file is ignored by Git. `UseDevelopmentStorage=true` refers to Azurite;
start Azurite if local storage is needed by your Functions host.

### Start the Azure Function

From the repository root:

```powershell
cd FunctionApp
func start --port 7071
```

The local endpoint is:

```text
POST http://localhost:7071/api/registrations/translate
```

The trigger uses function-level authorization. Core Tools normally bypasses
the function key requirement locally; a deployed function requires a key.
The checked-in launch profile specifies port `7195`; use that port when
launching with the profile rather than the command above.

### Test the Endpoint

Send the request in [MemberRegistration.http](FunctionApp/MemberRegistration.http)
using an HTTP client, or run this in PowerShell:

```powershell
$body = @{
    firstName = "Alex"
    lastName = "Nguyen"
    dateOfBirth = "1990-04-12"
    email = "alex.nguyen@example.com"
    membershipType = "Single"
    registeredAt = "2026-06-01T09:00:00Z"
} | ConvertTo-Json

Invoke-RestMethod -Method Post `
    -Uri "http://localhost:7071/api/registrations/translate" `
    -ContentType "application/json" -Body $body
```

The function returns the transformed legacy JSON payload.

## 7. Automated Tests

From the repository root:

```powershell
dotnet test
```

The repository includes a conventional `.sln` file and also supports specifying
the test project directly:

```powershell
dotnet test .\Tests\Tests.csproj
```

[MemberRegistrationServiceTests.cs](Tests/MemberRegistrationServiceTests.cs)
covers validation and mapping.
[MemberRegistrationFunctionTests.cs](Tests/MemberRegistrationFunctionTests.cs)
calls the function directly to test request and response handling; it does not
start the Functions host or test authorization. The tests also compare the
serialized legacy payload against its JSON contract.

## 8. Real Outbound API Integration (Production Considerations)

The current function returns the transformed payload. To forward it to a real
legacy API, the following would be production enhancements, not existing
functionality:

For a future integration, API Management could provide an API front door and
Service Bus could queue the handoff if asynchronous delivery is needed. Event
Grid could notify other systems after a member is registered, while Logic Apps
could orchestrate connector-based workflows. None are implemented here.

### HTTP Client and Configuration

- Register a typed `HttpClient` using `IHttpClientFactory`.
- Store the legacy API HTTPS base URL in Function App settings or Azure App Configuration.
- Set a finite request timeout and pass through the request cancellation token.
- Check the legacy API response and report failures explicitly.

### Authentication and Security

- Use the authentication required by the legacy API, such as OAuth 2.0 where supported.
- Use managed identity to obtain an access token where supported, or to access
  credentials stored in Azure Key Vault.
- Keep secrets out of application code and logs, and use HTTPS.

### Retry and Resilience

- Retry transient network errors, HTTP 429 or selected 5xx responses with a
  maximum attempt count, exponential backoff and jitter; respect `Retry-After`.
- Do not retry validation or authentication failures.
- Retry registration POSTs only if the legacy API supports an idempotency key
  or another reliable deduplication mechanism, to avoid duplicate members.
- Consider a circuit breaker for prolonged downstream outages.

### Logging

- Record correlation identifiers and outcomes, but do not log member names,
  email addresses, dates of birth, or credentials.

### Proposed Production Integration Flow

```text
CRM Registration
       |
       v
Azure Function
       |
       v
Validate and Transform JSON
       |
       v
Authenticate and POST via HttpClient
       |
       v
Handle Legacy API Response
       |
       v
Return Result to Caller
```

## 9. Design Approach

HTTP request handling is separated from validation and data transformation. The
translation service can therefore be tested independently of the Azure Functions
host, and changes to either data contract can be addressed in the integration layer.
