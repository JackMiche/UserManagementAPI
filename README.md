# User Management API

A small ASP.NET Core Web API built for TechHive Solutions so the HR and IT
departments can create, read, update, and delete internal user records.

- **Framework:** ASP.NET Core (minimal APIs) on .NET 9
- **Storage:** in-memory repository (no database) — data resets when the app stops
- **OpenAPI:** JSON document at `/openapi/v1.json` (development only)

## Project layout

```
User Management API/
├─ UserManagementAPI.sln
├─ nuget.config                     # repo-scoped feed config (nuget.org only)
└─ UserManagementAPI/
   ├─ Program.cs                     # DI, CRUD endpoints, middleware pipeline
   ├─ Data/UserStore.cs              # thread-safe in-memory repository (O(1) lookups)
   ├─ Models/User.cs                 # domain entity
   ├─ Models/UserRequests.cs         # create/update request DTOs
   ├─ Models/UserRequestValidator.cs # field / length / email validation
   ├─ Middleware/
   │  ├─ ExceptionHandlingMiddleware.cs    # consistent JSON error responses
   │  ├─ TokenAuthenticationMiddleware.cs  # bearer-token authentication
   │  └─ RequestLoggingMiddleware.cs       # request/response audit log
   └─ UserManagementAPI.http         # ready-to-run requests for each endpoint
```

## Run it

```powershell
dotnet run --project UserManagementAPI --launch-profile http
# listening on http://localhost:5210
```

The store is seeded with two users (Ada Lovelace, Alan Turing) so the API is
usable immediately.

## Endpoints

| Method | Route              | Description                     | Success | Errors |
|--------|--------------------|---------------------------------|---------|--------|
| GET    | `/api/users`       | List all users                  | 200     | — |
| GET    | `/api/users/{id}`  | Get one user by id              | 200     | 404 |
| POST   | `/api/users`       | Create a user                   | 201 + `Location` | 400, 409 |
| PUT    | `/api/users/{id}`  | Update an existing user         | 200     | 400, 404, 409 |
| DELETE | `/api/users/{id}`  | Delete a user by id             | 204     | 404 |

### Request/response bodies

Create/update body:

```json
{
  "firstName": "Grace",
  "lastName": "Hopper",
  "email": "grace.hopper@techhive.com",
  "department": "IT"
}
```

User resource:

```json
{
  "id": 3,
  "firstName": "Grace",
  "lastName": "Hopper",
  "email": "grace.hopper@techhive.com",
  "department": "IT",
  "createdAt": "2026-12-10T14:33:23.2358232Z"
}
```

Validation failures return a standard RFC 9110 problem document:

```json
{
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": {
    "firstName": ["First name is required."],
    "email": ["Email format is invalid."]
  }
}
```

## Verified behavior

All endpoints were exercised against a running instance:

| Request                         | Expected | Result |
|---------------------------------|----------|--------|
| `GET /api/users`                | 200      | ✅ 200 |
| `GET /api/users/1`              | 200      | ✅ 200 |
| `GET /api/users/999`            | 404      | ✅ 404 |
| `POST /api/users` (valid)       | 201      | ✅ 201 |
| `PUT /api/users/1`              | 200      | ✅ 200 |
| `POST /api/users` (invalid)     | 400      | ✅ 400 |
| `DELETE /api/users/2`           | 204      | ✅ 204 |
| `GET /api/users/2` (deleted)    | 404      | ✅ 404 |

You can reproduce these from Visual Studio / Rider using `UserManagementAPI.http`,
or from Postman by importing the same requests.

## How Microsoft Copilot assisted the build

Microsoft Copilot was used as an AI pair-programmer throughout the project. I
drove the work — deciding the architecture, reviewing every suggestion, and
verifying the result with real requests — while Copilot accelerated the
mechanical, repetitive parts. Concretely:

1. **Scaffolding** — Copilot helped generate the Web API project and the initial
   `Program.cs` boilerplate, and suggested the repo-scoped `nuget.config` that
   silences the unreachable corporate NuGet feeds.
2. **Endpoint boilerplate** — Copilot drafted the CRUD route group; I reviewed it,
   tightened the HTTP semantics (`201 Created` + `Location`, `204 No Content`,
   `404 Not Found`) and split the code into domain, DTO, and repository layers so
   the endpoints stay thin.
3. **Pattern suggestions** — Copilot proposed the thread-safe store with defensive
   copies, request DTOs that hide `Id`/`CreatedAt`, and the validation skeleton.
   I then refined the rules (length caps, real email-domain check, duplicate-email
   `409`) after reviewing the edge cases.
4. **Tests** — with me defining the scenarios, Copilot helped produce the `.http`
   request file and the HTTP test checks; I ran them against a live instance and
   confirmed every status code.

Every suggestion was reviewed before adoption: the design decisions, the
trade-offs, and the final verification were mine.

## Debugging & hardening pass

A reliability review of the first version surfaced the issues below. Each one was
fixed and re-tested against a live instance (run in the Production environment so
the error-handling middleware is the one under test).

| # | Symptom | Root cause | Fix | Verified |
|---|---------|-----------|-----|----------|
| 1 | API crashed (500) on `"department": null` | validator never checked `department`; store called `.Trim()` on null | null-safe trim in the store **and** explicit `department` handling in the validator | `POST` with `department:null` → 201 |
| 2 | Inconsistent/opaque errors, potential crash on unhandled exceptions | no centralized exception handling | error-handling middleware returns a consistent `{ "error": "Internal server error." }` 500 (and 400 for malformed requests) and logs the exception | simulated exception → 500 JSON, server stayed up |
| 3 | Oversized values accepted | no length limits | name/email/department length caps in the validator | 150-char name → 400 |
| 4 | Obviously invalid email `a@b` accepted | `MailAddress` accepts a host without a domain | require a dot in the host | `a@b` → 400 |
| 5 | Duplicate emails allowed | no uniqueness rule | case-insensitive email index + `409 Conflict` on create/update | duplicate → 409, reused-after-delete → 201 |
| 6 | Linear scans on single-record operations | `List` + `FirstOrDefault` | `Dictionary<int,User>` (O(1)) + `HashSet<string>` email index (O(1)) | regression suite green |

Fix-ordering detail: a `PUT` to an unknown id now returns `404` **before** any
email-conflict check, so "resource missing" always wins over "email taken".

### Edge-case results

| Request | Expected | Result |
|---------|----------|--------|
| `POST` `department: null` | 201 | ✅ |
| `POST` duplicate email | 409 | ✅ |
| `POST` name > 100 chars | 400 | ✅ |
| `POST` email `a@b` | 400 | ✅ |
| `POST` malformed JSON | 400 | ✅ (no crash) |
| `PUT` unknown id with existing email | 404 | ✅ |
| `PUT` same email (self) | 200 | ✅ |
| `DELETE` then reuse email | 201 | ✅ |
| simulated unhandled exception | 500 JSON, app alive | ✅ |

### How Copilot assisted the debugging

Copilot was used as a debugging aid. I reproduced the failure and worked with
Copilot to trace it: together we narrowed the `department: null` crash down to an
unguarded `.Trim()`, settled on a null-safe trim plus explicit validation, and
standardized errors behind the exception-handling middleware. Copilot also helped
draft the edge-case test matrix; I ran every case against a running instance,
caught an ordering issue in the first `PUT` fix (a `409` returned before the
expected `404`), and corrected it. Each fix in the table above was ultimately
verified with a real HTTP request — not just a code read.

## Middleware pipeline

Three custom middleware components live in `UserManagementAPI/Middleware/` and are
registered in `Program.cs` in this order (the order is significant):

```csharp
app.UseMiddleware<ExceptionHandlingMiddleware>();   // 1. error handling (outermost)
app.UseMiddleware<TokenAuthenticationMiddleware>(); // 2. authentication
app.UseMiddleware<RequestLoggingMiddleware>();      // 3. request logging (innermost)
```

The first registered middleware is the outermost, so a request flows
`error → auth → logging → endpoint`, and the response bubbles back the other way.

### 1. Exception handling — `ExceptionHandlingMiddleware`

Catches anything unhandled by the rest of the pipeline and returns a consistent
JSON body instead of a crash:

```json
{ "error": "Internal server error." }
```

with HTTP 500. Malformed request bodies that surface as `BadHttpRequestException`
become a 400 `{ "error": "Invalid request." }`. The exception is always logged.

### 2. Authentication — `TokenAuthenticationMiddleware`

Guards every `/api/...` route (docs and other paths pass through). A request must
send:

```
Authorization: Bearer techhive-dev-token-12345
```

The token comes from configuration (`ApiAuth:Token`); anything missing or wrong
gets `401` with `{ "error": "Unauthorized." }` and a `WWW-Authenticate: Bearer`
header. Comparison is constant-time (`FixedTimeEquals` over SHA-256 digests) so it
cannot leak the token via timing, and the middleware **fails closed** if the token
is not configured. In production, source the token from an environment variable or
user-secrets, never a checked-in file.

### 3. Request logging — `RequestLoggingMiddleware`

Writes one audit line per request with method, path, final status code, and
elapsed time:

```
HTTP GET /api/users responded 200 in 16.2 ms
```

It logs from `Response.OnCompleted`, so the recorded status is the **final** one —
even when the outer error handler later rewrites a failed request to 500.

### Pipeline tradeoff

The requested order puts logging **innermost**, so requests rejected by
authentication (401) never reach it. To keep the audit complete, the auth
middleware itself logs every rejection as a security event:

```
Unauthorized attempt blocked: GET /api/users.
```

(Moving logging before authentication would capture 401s in one place, but that
contradicts the order specified for this activity, so the security event is logged
at the auth layer instead.)

### Middleware test results

All verified against a live instance in the Production environment:

| Request | Expected | Result |
|---------|----------|--------|
| `GET /api/users` no token | 401 `{"error":"Unauthorized."}` | ✅ |
| wrong token | 401 | ✅ |
| token without `Bearer` scheme | 401 | ✅ |
| valid token | 200 | ✅ |
| `POST` valid body + token | 201 | ✅ |
| `POST` invalid body + token | 400 | ✅ |
| malformed JSON + token | 400 (no crash) | ✅ |
| simulated unhandled exception | 500 `{"error":"Internal server error."}`, app alive | ✅ |
| non-API path, no token | 404 (not 401) | ✅ |
| audit line for each request | method/path/status/time logged | ✅ |
| audit line for a failed request | logs final `500`, not `200` | ✅ |
