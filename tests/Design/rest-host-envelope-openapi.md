# Thiết kế kiểm thử `Basil.Host.Rest.Tests`: Envelope, Error Shapes & OpenAPI

Tài liệu thiết kế test cho `tests/Hosts/Rest` sử dụng `WebApplicationFactory` kết hợp `PostgresFixture` (`Testcontainers.PostgreSql` hoặc `BASIL_TEST_POSTGRES`), mỗi test dùng một PostgreSQL database và `DataDirectory` riêng cùng `FakeTimeProvider`.

## Nguồn đặc tả (Specification-first)

- [Response envelope](../../docs/reference/servers/response-envelope.md) (trước đây là `docs/for-client/api/response-envelope.md`)
- `docs/user-stories.md` (absent from this checkout; story IDs below are historical labels) (`API-1`..`API-6`, `TR-3`, `ACC-6`)
- Tài liệu OpenAPI runtime tại `GET /openapi/v1.json` (từ `OpenApiSetup`, `EnvelopeSchemas`, `OpenApiErrors`)

## Bảng Test Cases

| ID | Nhóm | Đối tượng / Route | Đầu vào / Điều kiện | Expected value (từ spec) | Trait |
| --- | --- | --- | --- | --- | --- |
| `RH-01` | Envelope Success | `GET /health` | Host `api.basil.local`, không cần token | HTTP `200`, `success: true`, `code: 200`, `data: "healthy"`, `meta: null`, `errors: null`, `timestamp` khớp `FakeTimeProvider` | `Technique=EP`, `Source=response-envelope.md` |
| `RH-02` | Envelope Created | `POST /v1/auth/login` | Tài khoản hợp lệ | HTTP `201`, `success: true`, `code: 201`, `data` có `token`, `userId`, `sessionId`, `expiresAt`; `meta: null`, `errors: null` | `Technique=EP`, `Story=ACC-6`, `Source=response-envelope.md` |
| `RH-03` | Envelope Paged | `GET /v1/users?offset=0&limit=10` | Có Bearer token | HTTP `200`, `success: true`, `code: 200`, `data` là mảng JSON, `meta` là `{ offset: 0, limit: 10, hasNext: false }`, `errors: null` | `Technique=EP`, `Source=response-envelope.md` |
| `RH-04` | Envelope Done | `POST /v1/auth/logout` | Có Bearer token hợp lệ | HTTP `200`, `success: true`, `code: 200`, `data: null`, `meta: null`, `errors: null` | `Technique=EP`, `Source=response-envelope.md` |
| `RH-05` | 401 Missing Token | `GET /v1/auth/session`, `GET /v1/users/1`, `POST /v1/rooms` | Không gửi header `Authorization` | HTTP `401`, `success: false`, `code: 401`, `data: null`, `meta: null`, `errors: { code: "unauthorized" }` | `Technique=EP`, `Story=API-4`, `Source=response-envelope.md` |
| `RH-06` | 401 Invalid Token | `GET /v1/auth/session` | Header `Authorization: Bearer invalid-token` | HTTP `401`, `success: false`, `code: 401`, `data: null`, `meta: null`, `errors: { code: "unauthorized" }` | `Technique=EP`, `Story=API-4`, `Source=response-envelope.md` |
| `RH-07` | 403 `Denied` -> 403 | `POST /v1/rooms` | Người chơi chỉ có quyền `Player` (không có `Tournament`) | `LobbyResult.Denied` -> HTTP `403`, `success: false`, `code: 403`, `data: null`, `meta: null`, `errors: { code: "privilegeDenied" }` | `Technique=DT`, `Story=TR-3`, `Source=response-envelope.md` |
| `RH-08` | 403 `Denied` -> 403 | `POST /v1/users` | Người chơi chỉ có quyền `Player` (không có `Moderator`) | `UserActionResult.Denied` -> HTTP `403`, `success: false`, `code: 403`, `data: null`, `meta: null`, `errors: { code: "privilegeDenied" }` | `Technique=DT`, `Source=response-envelope.md` |
| `RH-09` | 404 Not Found | `GET /v1/does-not-exist`, `GET /v1/users/999999`, `GET /v1/rooms/999999` | Route không tồn tại hoặc tài nguyên không tồn tại | HTTP `404`, `success: false`, `code: 404`, `data: null`, `meta: null`, `errors: { code: "notFound" }` | `Technique=EP`, `Story=API-2`, `Source=response-envelope.md` |
| `RH-10` | 422 Path / Paging | `GET /v1/users/99999999999999`, `GET /v1/users?offset=-1` | Số path tràn `int` hoặc `offset < 0` | HTTP `422`, `success: false`, `code: 422`, `data: null`, `meta: null`, `errors: { code: "invalid" }` | `Technique=BVA`, `Source=response-envelope.md` |
| `RH-11` | 422 Validation / Body | `POST /v1/auth/login` với `{}` hoặc `POST /v1/users` với password < 8 ký tự | Thiếu trường bắt buộc hoặc vi phạm rule domain | HTTP `422`, `success: false`, `code: 422`, `data: null`, `meta: null`, `errors.code` là `"invalid"` / `"passwordTooShort"` | `Technique=BVA`, `Story=ACC-7`, `Source=response-envelope.md` |
| `RH-12` | OpenAPI vs Runtime | `GET /openapi/v1.json` + các route chính (`/v1/auth/login`, `/v1/auth/session`, `/v1/users`, `/v1/users/{id}`, `/v1/rooms`, `/v1/matches/{id}`) | Đối chiếu schema envelope, status code khai báo, các trường `data`/`meta`/`errors`, và error codes giữa OpenAPI document với response thật ở runtime | OpenAPI khai báo đầy đủ các status (`200`/`201`, `401`, `403`, `404`, `422`) và response thật khớp các trường required + kiểu dữ liệu trong schema | `Technique=EP`, `Source=response-envelope.md` |

## Review and completion record

Audience: Developers

The pre-existing RH-01 through RH-11 cases cover success envelopes, missing/invalid tokens, two privilege refusals,
missing routes/resources, invalid path/paging and validation errors. Their presence did not establish a passing suite.
The old RH-12 only checked status, fixed envelope fields and error codes; it did not validate payload schemas.
The factory imported BotSessions from a namespace that no longer exists and left I2's temporary directory unused.

The factory now explicitly composes AddBasil and the real REST pipeline through WebApplicationFactory, without
executing Program, the CLI, shipped-file copying or data-layout migration. It uses I2's PostgresFixture with a fresh
database per test, clears an inherited read connection and replaces the clock. DataPaths snapshots a temporary base
directory during construction, then restores the process setting in a finally block. The PostgreSQL collection is
serialized and does not run alongside other collections because the host also sets the static API clock.
The process override follows [AppContext.BaseDirectory in the .NET runtime](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Private.CoreLib/src/System/AppContext.cs).

| Case | Added or strengthened check |
| --- | --- |
| RH-00 | The running host resolves DataPaths under I2's temporary directory and restores AppContext.BaseDirectory. |
| RH-12 | Compare actual JSON against each operation's response schema, including data, meta, errors, required properties, array elements, enum values, local references, alternatives and date-time formats. Add room/match 404, match 401/list and logout success. |
| RH-13 | Hand-written matching/mismatching payloads prove the schema checker catches missing fields, wrong types and invalid enum values behind a reference. |
| RH-14 | Hand-written matching/mismatching metadata proves nullable alternatives, composition and date-time checks. |
| RH-15 | Authorized Tournament and Moderator callers succeed on the same actions whose plain-player calls must return Denied/403. |
| Error envelopes | Require exactly the code field inside errors, in addition to the seven envelope fields. |

ResponseSchema implements a structural subset, not full JSON Schema validation. It does not validate numeric bounds,
regular expressions or every format. Successful room/match resource reads are SSE, so RH-12 validates their JSON error
responses only; it does not treat a live stream as an envelope. Paginated users and rooms contain seeded resources,
so their item schemas are exercised. The normative envelope source is the current
[response envelope reference](../../docs/reference/servers/response-envelope.md).

## Validation status

The user-run [REST execution log](rest-host-run.log) records a successful Release build of the REST project and its
dependencies followed by 28 passing tests, 0 failures and 0 skipped tests. The run took 1 minute 28 seconds.
Testcontainers created and removed its PostgreSQL container. No test source changed after that successful run.

| Assigned requirement | Passing evidence |
| --- | --- |
| WebApplicationFactory with I2 PostgreSQL | PostgreSQL collection, per-test databases and RH-00 storage isolation |
| Success and error envelopes | RH-01 through RH-04 plus error-envelope assertions |
| 401, 403, 404, 422; Denied maps to 403; no token is refused | RH-05 through RH-11; RH-15 provides authorized positive controls |
| Compare OpenAPI with actual primary-route responses | RH-12; RH-13 and RH-14 check the schema comparison with valid and invalid examples |
| Every requested error status has a test and OpenAPI matches runtime | All 28 tests passed; structural schema coverage is limited as described above |

The assigned REST acceptance criteria are met for the exercised cases. The successful run has analyzer warnings in
server code outside this assignment; they were not changed. No runtime Finding was observed by these tests.

[Earlier agent execution attempts](rest-host-validation.txt) document environment restrictions, not failing REST
assertions. An additional filtered rerun in the agent was blocked at the testing platform's named-pipe handshake before
any test executed. It does not supersede the successful user-run result.

The broader repository Release solution build remains unverified. The attempted
[solution build](rest-solution-build.log), using --no-restore, failed with NETSDK1004 because ten other projects lack
project.assets.json. These include other test projects and the load-test clients. This is separate from the successful
Release build and test run of the REST project. No changes were made to those other projects.

To reproduce the assigned REST check and retain console evidence:

```powershell
dotnet test tests/Hosts/Rest/Basil.Host.Rest.Tests.csproj -c Release --nologo -v minimal 2>&1 | Tee-Object tests/Design/rest-host-run.log
```