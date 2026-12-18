# Claim Settlement API (.NET 8)

## Architecture
- `SettlementEvaluator`: pure, deterministic business rules and reason precedence.
- `ClaimSettlementService`: application orchestration (lookup, evaluate, record).
- `IPolicyGateway` / `HttpPolicyGateway`: external `GET /policies/{policyNumber}` integration.
- `IDecisionRecorder` / `InMemoryDecisionRecorder`: injectable storage boundary, process-local and nonpersistent.
- `Program.cs`: HTTP boundary, validation, dependency injection and HTTP error mapping.

## Prerequisites and run
Install the .NET 8 SDK, then from this directory:
Bruno for manual API testing
Two available local ports: 5000 and 5055

```bash
dotnet restore tests/ClaimSettlement.Tests/ClaimSettlement.Tests.csproj
dotnet test tests/ClaimSettlement.Tests/ClaimSettlement.Tests.csproj
dotnet run --project src/ClaimSettlement.Api --urls http://localhost:5000
```

Set `PolicyAdmin__BaseUrl` (environment variable) or `PolicyAdmin:BaseUrl` in `appsettings.json` to the **external** Policy Admin System root, including scheme. Default is `http://localhost:5055/`. The API does not implement that external service. Automated tests replace it with in-process fakes and a stubbed `HttpMessageHandler`; they require no running Policy Admin System.

Example request:

```bash
curl -i http://localhost:5000/claim-settlement -H 'Content-Type: application/json' \
  -d '{"policyNumber":"P1","claimAmount":2500,"propertyAgeYears":10}'
```

Example policy JSON from the external service: `{ "coverageLimit": 10000, "isActive": true }`.

Successful response (given the example policy):

```json
{"policyNumber":"P1","isApproved":true,"statusReason":"Auto-Settled"}
```

## HTTP outcomes
- `200 OK`: settlement decision (both approved and review-required decisions are recorded).
- `400 Bad Request`: invalid request values; malformed JSON is rejected by ASP.NET Core.
- `404 Not Found`: external policy not found; no decision recorded.
- `502 Bad Gateway`: upstream transport, timeout, invalid JSON or non-success status; no decision recorded.
- Client cancellation is propagated to lookup and recording. The endpoint uses status `499` if a cancelled request can still be answered; typically the client is already disconnected.

## Cancellation and recording semantics
The cancellation token flows from ASP.NET Core through the application service, `HttpClient`, JSON deserialization and recorder. The in-memory queue append is atomic and checks cancellation immediately beforehand. Cancellation *after* the atomic append cannot undo an already recorded decision. For durable transactional/exactly-once semantics, replace `IDecisionRecorder` with a transactional implementation.

## Rules
1. Inactive policy -> `Policy Inactive`.
2. Claim amount greater than coverage -> `Coverage Limit Exceeded`.
3. Claim amount greater than 3000 (property age <= 30), or greater than 1000 (age > 30) -> `Adjuster Review Required`.
4. Otherwise -> `Auto-Settled` (`isApproved=true`).

Threshold excess is a review referral, not a rejection. Tests cover supplied examples, threshold boundaries, precedence, API validation, policy not found, upstream errors, and cancellation.


## Mock Policy Admin API

### Overview

The Claim Settlement API depends on an external Policy Admin System
to retrieve policy information before evaluating settlement decisions.

For local development and testing, a separate Mock Policy Admin API
has been implemented using ASP.NET Core (.NET 8).

This mock service simulates the external Policy Admin System and
eliminates the need for a real external service during local testing.

### Project Structure

```text
ClaimSettlement/
│
├── src/
│   └── ClaimSettlement.Api/
│       ├── Program.cs
│       ├── SettlementEvaluator.cs
│       ├── ClaimSettlementService.cs
│       ├── HttpPolicyGateway.cs
│       └── appsettings.json
│
├── tests/
│   └── ClaimSettlement.Tests/
│
├── MockPolicyAdmin/
│   └── Program.cs
│
└── README.md
```

### Mock API Endpoint

Method: GET

Endpoint:

http://localhost:5055/policies/{policyNumber}

Example:

http://localhost:5055/policies/POL123

### Sample Response

For policy number `POL123`, the mock API returns:

```json
{
  "coverageLimit": 10000,
  "isActive": true
}
```

For any other policy number, the mock API returns:

HTTP 404 Not Found.

### Configuration

The Claim Settlement API connects to the Mock Policy Admin API
using the following configuration in:

`src/ClaimSettlement.Api/appsettings.json`

```json
{
  "PolicyAdmin": {
    "BaseUrl": "http://localhost:5055/"
  }
}
```

The base URL can also be overridden using the environment variable:

`PolicyAdmin__BaseUrl`

### Running the Applications

Both applications must be running simultaneously for local
end-to-end testing.

#### Step 1: Start Mock Policy Admin API

Open a terminal in the solution root directory.

Run:

```bash
dotnet run --project MockPolicyAdmin --urls http://localhost:5055
```

Verify the mock service by opening:

http://localhost:5055/policies/POL123

#### Step 2: Start Claim Settlement API

Open another terminal in the solution root directory.

Run:

```bash
dotnet run --project src/ClaimSettlement.Api --urls http://localhost:5000
```

### Testing with Bruno

Method: POST

URL:

http://localhost:5000/claim-settlement

Request Body:

```json
{
  "policyNumber": "POL123",
  "claimAmount": 2500,
  "propertyAgeYears": 10
}
```

Expected Response:

HTTP 200 OK

```json
{
  "policyNumber": "POL123",
  "isApproved": true,
  "statusReason": "Auto-Settled"
}
```

### Error Handling

| HTTP Status | Description |
|-------------|-------------|
| 200 OK | Settlement decision successfully generated |
| 400 Bad Request | Invalid claim request |
| 404 Not Found | Policy does not exist |
| 502 Bad Gateway | Policy Admin API unavailable or returned an error |

### Automated Testing

The automated tests use fake implementations of the policy
gateway and a stub HTTP handler.

Therefore, the Mock Policy Admin API does not need to be
running when executing unit and integration tests.

Run tests using:

```bash
dotnet test tests/ClaimSettlement.Tests
```

### Important Notes

- The Mock Policy Admin API is intended for local development only.
- It does not use a database.
- It returns predefined policy information.
- It simulates the external Policy Admin System.
- The Claim Settlement API communicates with it using HttpClient.
- The settlement business rules remain independent of the mock service.
- In production, configure the actual Policy Admin System URL.