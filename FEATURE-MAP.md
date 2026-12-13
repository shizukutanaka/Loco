# Loco Feature Map

Verified on 2026-12-14 against commit `bcbeb44` (`main` when audited). The repository documentation is predominantly English, so this map is in English. Values below come from direct execution or from the exact source identifiers cited here; values that could not be verified are marked **unverified**.

## 1. Feature inventory

### 1.1 Command-line interface (`src/Loco.Cli`)

| Feature | Entry point | Identifiers | Notes |
|---|---|---|---|
| Execute a workflow JSON file | `dotnet run --project src/Loco.Cli -- workflow <file>` or `... -- run <file>` | `Program.Main`, `WorkflowCommand`, `WorkflowLoader`, `SimpleLightEngine` | Measured: `workflow workflows/hello-loco.json` exits 0 after 3 `log` steps. CLI sequential execution uses `MaxConcurrentFlows = 1`, `DefaultTimeoutSeconds = 300`, `DefaultRetryCount = 0`. |
| Validate without executing | `workflow <file> --dry-run` / `-n` | `MainWorkflowValidator`, `WorkflowCommand` | Measured on `workflows/hello-loco.json`: validation passed, exit 0. |
| Visualize workflow | `workflow <file> --visualize <mode>` / `-v` | `WorkflowVisualizer.GenerateDiagram`, `GenerateCompactList`, `GenerateDependencyGraph` | Modes accepted in code: `full`/`diagram`, `compact`/`list`, `deps`/`dependencies`; unknown non-empty values fall back to full diagram. Measured: full diagram exits 0. |
| Health-check workflow | `workflow <file> --health` | `WorkflowHealthChecker`, `GenerateHealthReport` | Measured on hello workflow: score 99/100, exit 0. Exit is 1 when `IsHealthy` is false. |
| Lint workflow | `workflow <file> --lint` / `-l` | `WorkflowLinter`, `GenerateLintReport` | Measured on hello workflow: 15 rules ran, exit 0. Exit is 1 when critical violations exist. |
| Parallel execution | `workflow <file> --parallel <n>` / `-p <n>` | `ParallelExecutionEngine`, `ParallelExecutionEngine.GenerateExecutionReport` | `n > 0` selects the parallel engine; default option value 0 means sequential execution. The option description mentions “default when used=4”, but the code path never uses 4 because `maxParallelism > 0` is required to enter this branch. |
| Workflow test flag | `workflow <file> --test` / `-t` | `WorkflowCommand` | Present but intentionally disabled: prints “under maintenance” and exits 1. |
| Version/help | `version`, `--version`, `-v`; `help`, `--help`, `-h` | `Program.ShowVersion`, `Program.ShowHelp` | `-v` means version only as the first CLI command; inside `workflow` it means visualize. |
| Other command files | Not reachable through `Program.Main` in this revision | `AICommand`, `BackupCommand`, `BackupConfigCommand`, `DiagCommand`, `FilesCommand`, `HealthCommand`, `LogsCommand`, `PresetCommand`, `RuleCommand`, `SecretsCommand`, `SetupCommand`, `StartCommand`, `TestsCommand`, `UpdateCommand`, and `VersionCommand` under `src/Loco.Cli/Commands` | These files exist, but `Program.Main` dispatches only `workflow`/`run`, `version`, and `help`. Treat them as unwired code unless a caller is added. |

Supported workflow step types in the executable CLI/API path are exactly the strings handled by `MainWorkflowValidator` and `WorkflowStepAction`: `log`, `delay`, `file`, `process`, `command`, `http`, `api`. `process`/`command` are implemented through `ProcessAction` as `cmd.exe /c`, so they are Windows-oriented and are not expected to start on Linux/macOS as written.

### 1.2 HTTP API (`src/Loco.Api`)

The active API listens on `http://localhost:5000` by default. In the audit it was also run on a custom port with `ASPNETCORE_URLS`.

| Feature | Entry point | Identifiers | Notes |
|---|---|---|---|
| Obtain JWT | `POST /api/v1/authentication/token` | `AuthenticationController.GetToken` | Measured: HTTP 200, `TokenType` Bearer, `ExpiresIn` 3600. Any non-empty username/password is accepted by `ValidateCredentials` (explicit placeholder behavior). JWT lifetime is 1 hour. |
| Refresh JWT | `POST /api/v1/authentication/refresh` | `AuthenticationController.RefreshToken` | Active endpoint. It only requires a non-empty `refreshToken` string and returns a new token for user `system`; not measured end-to-end. |
| Validate API-key-shaped string | `POST /api/v1/authentication/validate-key` | `AuthenticationController.ValidateApiKey` | Active endpoint; returns valid only for strings beginning `loco_`. This is **not** an API-key authentication mechanism for the workflow endpoints: workflow endpoints require JWT Bearer authorization. An `X-Api-Key` header alone was measured as HTTP 401. |
| List workflows | `GET /api/v1/workflows?skip=&take=` | `WorkflowsController.GetWorkflows` | Measured HTTP 200. `skip` is clamped to minimum 0; `take` is clamped to 1–100. |
| Get workflow | `GET /api/v1/workflows/{id}` | `WorkflowsController.GetWorkflow` | Requires JWT policy `CanViewWorkflows`. |
| Create workflow | `POST /api/v1/workflows` | `WorkflowsController.CreateWorkflow`, `CreateWorkflowRequest`, `WorkflowStepRequest` | Measured HTTP 201. Body shape is `name`, `description`, `steps[]`; steps use `order`, `type`, `actionName`, `configuration`. Optional `X-Idempotency-Key` header is declared as a parameter, but grep shows no use of `idempotencyKey` in the current method body; do not rely on idempotency behavior. |
| Update workflow | `PUT /api/v1/workflows/{id}` | `WorkflowsController.UpdateWorkflow`, `UpdateWorkflowRequest` | Requires JWT policy `CanManageWorkflows`. Not measured end-to-end. |
| Delete workflow | `DELETE /api/v1/workflows/{id}` | `WorkflowsController.DeleteWorkflow` | Requires JWT policy `CanManageWorkflows`. Not measured end-to-end. |
| Execute workflow | `POST /api/v1/workflows/{id}/execute` | `WorkflowsController.ExecuteWorkflow`, `ExecuteWorkflowRequest` | Measured HTTP 202. `parameters` are forwarded to the engine. `asyncExecution` defaults true; false waits for completion. Even the synchronous path returns the controller’s accepted result shape. |
| Execution status | `GET /api/v1/workflows/{id}/executions/{executionId}` | `WorkflowsController.GetExecutionStatus`, `ExecutionStatusDto` | Measured HTTP 200 with `Status: Completed` and `Progress: 100`. Note the route includes both workflow id and execution id. |
| Basic health | `GET /health` | ASP.NET health checks, `SimpleHealthCheckService` | Measured HTTP 200, body `Healthy`. |
| Detailed health | `GET /health/detailed` | ASP.NET health checks | Measured HTTP 200 JSON. |
| Swagger UI | `/docs` | `Program`, Swagger configuration | `UseSwaggerUI` is inside `app.Environment.IsDevelopment()` with route prefix `docs`, although the startup log prints “Swagger UI available at: /docs” unconditionally. Not measured in a browser. |

Important API boundaries:

- API JSON responses use CLR PascalCase property names because `JsonSerializerOptions.PropertyNamingPolicy` is explicitly null. Request binding is case-insensitive.
- Workflow and execution storage is in static in-memory `ConcurrentDictionary` fields in `WorkflowsController`; it is not a durable database.
- `BpmnController`, `SchedulingController`, `OAuthEndpoints`, `WorkflowEndpoints`, `MinimalWorkflowEndpoints`, and gRPC service files are excluded from compilation in `src/Loco.Api/Loco.Api.csproj`; do not treat their routes as active.
- Rate limiting is active. Program-level fixed-window values: global partition limit 1000 requests/minute, `strict` policy 10/minute, `moderate` policy 100/minute. Active workflow endpoints use `moderate`; no active endpoint using `strict` was found by grep.
- JWT secret resolution is in `JwtSecretResolver`: environment/configuration `Jwt__SecretKey` wins as-is; otherwise a persisted per-installation secret file is generated/read. Persisted-file secrets shorter than 32 characters are rejected; newly generated secrets are 48 random bytes base64-encoded (64 characters).

### 1.3 Core workflow library (`src/Loco.Core`)

| Feature area | Entry identifiers | Notes |
|---|---|---|
| Executable JSON workflow path | `WorkflowLoader`, `SimpleLightEngine`, `WorkflowStepAction`, `WorkflowDefinition` | This is the path used by the active CLI and API. |
| Alternate workflow parser/executor model | `WorkflowParser`, `WorkflowExecutor` | Present and covered by core tests, but grep found no production CLI/API caller in this revision; do not confuse it with the active `WorkflowLoader`/`SimpleLightEngine` path. |
| Validation/lint/health | `MainWorkflowValidator`, `WorkflowLinter`, `WorkflowHealthChecker` | Used by CLI `--dry-run`, `--lint`, and `--health`. |
| Parallel execution | `ParallelExecutionEngine` | Reachable through CLI `--parallel <n>`; step timeout default is 5 minutes in this engine. |
| Retry/circuit/resilience | `RetryPolicy`, `RetryableAction`, `CircuitBreaker`, `AdvancedErrorHandler`, `AutoRollback` | Library-level building blocks; not all are exposed as standalone CLI/API features. |
| Durable execution/persistence | `DurableWorkflow`, `EventStore`, `DistributedLockManager`, `SqlServerBackupRestoreManager`, `DisasterRecoveryManager` | Library modules. No active CLI/API route wires these as end-user features in this revision. |
| Orchestration/scheduling/triggers | `AdvancedWorkflowOrchestrator`, `IntelligentWorkflowAutomationEngine`, `AdvancedSchedulingEngine`, `TriggerManager`, `WorkflowVersioningEngine` | Library modules; the API scheduling controller is excluded from compilation. |
| Intelligence/analytics | `AdvancedAnalyticsEngine`, `PredictiveAnalyticsEngine`, `AdvancedBusinessIntelligence`, `WorkflowAnalyzer`, `WorkflowGenerator`, `WorkflowRecommendationEngine` | Library modules. “AI” editor assistance is client-side analysis, not a server AI call. |
| Governance/organization/cost | `AccessControlEngine`, `EnterpriseOrganizationFederationEngine`, `AdvancedCostManagementFinOpsEngine`, `BillingAndRateLimiting`, `CostOptimizationManager` | Library modules; no active CLI/API feature surface found. |
| Integrations/extensibility | `ConnectorRegistry`, `WorkflowConnectorBridge`, `ExtensibilityAndPluginManager`, `LegacySystemBridge`, `ComprehensiveAuditLogger` | Connector registration is library-level. See connector caveat below. |
| Notifications/reporting/templates/testing | `NotificationAlertManager`, `RealTimeAlertingIncidentResponseEngine`, `CustomReportingEngine`, `WorkflowTemplateLibrary`, `WorkflowTemplates`, `IntegrationTestFramework`, `UniversalOcrService` | Library modules. The static catalog is `WorkflowTemplates`; `WorkflowTemplateLibrary` is a separate tenant-scoped in-memory template library service. |
| Practical low-dependency patterns | `SimpleHttpServer`, `SimpleDatabase`, `SimpleCache<T>`, `SimpleJobSystem`, `SimpleMonitor`, `SimpleHealthCheckService` | Located mainly under `src/Loco.Core/Practical` and related simple-pattern files. Some names do not correspond one-to-one to file/class names: for example `SimpleMonitoring.cs` defines `SimpleMonitor`, and no `SimpleAuth` class was found by grep. Verify the class before use. |
| Infrastructure utilities | `RedisCacheManager`, `OpenTelemetryProvider`, `UsageAnalytics`, `AsyncOperationManager`, `ConfigBackup`, `ConfigurationValidator`, `StateMachineVisualizer`, `AccessibilityManager` | Library-level utilities, mostly not exposed directly through CLI/API. |

Connector inventory: 28 connector implementation files exist under `src/Loco.Core/Integrations/Connectors`: `airtable`, `azure-blob-storage`, `calendly`, `discord`, `email`, `github`, `google-sheets`, `http`, `hubspot`, `intercom`, `jira`, `linear`, `mongodb`, `mysql`, `notion`, `postgresql`, `redis`, `s3`, `salesforce`, `sendgrid`, `shopify`, `slack`, `stripe`, `teams`, `trello`, `twilio`, `zendesk`, `zoom`.

Connector caveat: grep found no reference to `ConnectorRegistry` or `WorkflowConnectorBridge` outside `src/Loco.Core/Integrations/Core` itself, and no reference from the active CLI/API execution path. Therefore the 28 connectors are present as library code but are **not verified as reachable end-user integrations** through the CLI, the active API, or the visual editor.

Backend template ids in `WorkflowTemplates.GetAllTemplates()`: `database-backup-email`, `api-health-slack`, `github-issue-slack`, `data-etl-pipeline`, `ai-content-moderation`, `multi-channel-notification`, `social-media-monitoring`, `customer-onboarding`, `error-tracking`, `compliance-reporting`. These factories build `VisualWorkflow` objects; grep found use in examples but no active CLI/API endpoint or command exposing them in this revision.

### 1.4 Visual editor (`src/Loco.VisualEditor`)

| Feature | Entry point | Identifiers | Notes |
|---|---|---|---|
| Start editor | `cd src/Loco.VisualEditor && npm run dev` | Vite config | Development port is 3000. In this audit, plain `npm ci` failed because package.json/package-lock.json were out of sync; dependency installation eventually completed (440 packages) after an initial npm `edgesOut` error. The exact npm resolution problem was not investigated further. |
| Canvas workflow editing | Browser UI | `Toolbar`, `WorkflowCanvas`, `NodePalette`, `PropertyPanel`, `WorkflowList`, `ExecutionPanel`, `SettingsPanel` | Components exist. Browser-driven first-success operation count is **unverified** because the editor production build currently fails. |
| Template gallery | Browser UI | `TemplateGallery`, `src/data/templates.ts` | 10 canvas templates: `slack-notification`, `database-to-email`, `conditional-workflow`, `data-transform`, `multi-channel`, `github-issue`, `s3-upload`, `redis-cache`, `loop-processing`, `stripe-payment`. These ids differ from the 10 backend `WorkflowTemplates` catalog ids. |
| Integration palette | Browser UI | `src/data/integrations.ts` | 16 editor palette integrations: `http`, `database`, `email`, `slack`, `github`, `discord`, `twilio`, `sendgrid`, `telegram`, `s3`, `redis`, `googlesheets`, `stripe`, `webhook`, `ftp`, `transform`. These are editor metadata, not proof of backend execution support. |
| Client-side workflow test/simulation | Browser UI | `WorkflowTester`, `workflowSimulator`, `workflowValidationService` | Simulation is client-side. It is not the same as executing through `SimpleLightEngine`. |
| Client-side AI assistant | Browser UI | `AIAssistant`, `workflowAnalysisEngine`, `aiAnalyzer` | Client-side heuristic analysis; no server AI endpoint was found in the active API. |
| Backend API client | `src/api/client.ts`, `src/api/workflows.ts` | `LocoApiClient` | Base URL `/api/v1`, timeout 30 seconds, retry max 2. The client can send `X-API-Key` or Bearer token, but active workflow endpoints accept JWT Bearer auth; API key alone was measured as 401. Several frontend methods do not match active routes/data shape: `/executions/{id}` versus active `/workflows/{id}/executions/{executionId}`, `/executions/{id}/cancel` and `/workflows/validate` have no active controller route, create/update sends `nodes`/`edges` rather than backend `steps`, and `LocoApiClient` expects an `ApiResponse<T>` envelope while the measured controller returns raw DTOs. End-to-end editor-backend execution is therefore **not verified**. |

Visual editor verification result in this environment:

- `npm test -- --run` (vitest): 5 test files passed, 159 tests passed, 0 failed.
- `npm run build`: fails before bundling with existing TypeScript syntax errors in `src/hooks/useOptimistic.ts` (notably tuple element label `delete` at lines 112–113) and `src/hooks/useOptimizedReactFlow.ts` (JSDoc example is terminated early by the `*/` inside `{/* ... */}` around lines 278–281). These are pre-existing source errors; this map does not change them.

### 1.5 SDKs (`sdks/`)

| SDK | Entry identifiers | Notes |
|---|---|---|
| Python | `sdks/python/loco_client.py`, `LocoClient` | Async `httpx` client with list/get/create/update/delete/execute/status/wait/health methods against `/api/v1/workflows`. Exact live SDK call was not measured. Note: the SDK reads token fields as `access_token`/`expires_in`, while the measured API response is PascalCase (`AccessToken`/`ExpiresIn`) because API JSON naming policy is null; automatic token parsing is therefore unverified/likely incompatible without normalization. Its `api_key` mode sends `X-Api-Key`, which was measured as HTTP 401 on active workflow endpoints. |
| TypeScript | `sdks/typescript/src/index.ts` | Implements corresponding workflow methods against `/api/v1/workflows`. Exact live SDK call was not measured. It also expects snake_case token fields while the measured API response is PascalCase, and its API-key mode sends `X-Api-Key`, which active workflow endpoints do not accept as authentication. |

## 2. Core flows and operation counts

### 2.1 CLI: first successful workflow execution (measured)

Starting state: repository present, .NET 8 SDK available, dependencies not yet built.

| Operation count | Operation | Identifier / command | Measured result |
|---:|---|---|---|
| 1 | Build CLI project | `dotnet build src/Loco.Cli/Loco.Cli.csproj` | Measured cold restore/build: 0 errors, 44 warnings, 2 min 34 s in this environment (environment-dependent, not a product limit). The README alternatively uses repository-root `dotnet build`. |
| 2 | Execute hello workflow | `dotnet run --project src/Loco.Cli -- workflow workflows/hello-loco.json` | Exit 0; three `log` steps completed. The CLI-reported workflow duration was about 0.07 seconds. |

No prompts or manual UI operations are involved. If counting only operations after a successful build, the first success is **1 CLI invocation**.

Related measured checks on `workflows/hello-loco.json`:

| Command | Result |
|---|---|
| `workflow workflows/hello-loco.json --dry-run` | Exit 0, validation passed |
| `workflow workflows/hello-loco.json --health` | Exit 0, score 99/100 |
| `workflow workflows/hello-loco.json --lint` | Exit 0, 15 rules run |
| `workflow workflows/hello-loco.json --visualize full` | Exit 0, diagram printed |

### 2.2 API: first successful workflow execution (measured)

The measured run used a custom port and a long test JWT secret supplied through `Jwt__SecretKey`. This is the shortest measured path including a health check; strictly speaking the health operation is optional, so the minimum measured create-to-status path after server start is 4 API calls.

| Operation count | Operation | Identifier / command | Measured result |
|---:|---|---|---|
| 1 | Start server | `dotnet run --project src/Loco.Api` (or built DLL) | Listening on configured HTTP URL |
| 2 | Check health | `GET /health` | HTTP 200 `Healthy` |
| 3 | Get token | `POST /api/v1/authentication/token` with non-empty username/password | HTTP 200; Bearer JWT; `ExpiresIn` 3600 |
| 4 | Create workflow | `POST /api/v1/workflows` with one `log` step | HTTP 201; measured workflow id `189d2512-b4d4-4180-a59f-6020f76cfca4` |
| 5 | Execute workflow | `POST /api/v1/workflows/{id}/execute` | HTTP 202; execution id returned |
| 6 | Poll status | `GET /api/v1/workflows/{id}/executions/{executionId}` | HTTP 200; `Status: Completed`, `Progress: 100` |

The measured log execution itself completed in about 71 ms inside the API process; this is environment-dependent and not a guaranteed latency.

### 2.3 Visual editor: first success (unverified end-to-end)

Design-level path only:

1. `cd src/Loco.VisualEditor`
2. `npm install` (in this audit, installation eventually completed after initial npm errors)
3. `npm run dev`
4. Open `http://localhost:3000`
5. Use `NodePalette`/`WorkflowCanvas` to place nodes and configure them

This is **unverified** as a first-success execution path because `npm run build` currently fails and because the editor API client does not match several active backend routes/data shapes. The vitest suite does pass.

## 3. Limits and constants

| Limit / constant | Effective value | Identifier / location | Notes |
|---|---:|---|---|
| CLI sequential workflow timeout | 300 seconds | `WorkflowCommand`, `LocoConfig.DefaultTimeoutSeconds` | CLI overrides core default. |
| Core default timeout | 30 seconds | `LocoConfig.DefaultTimeoutSeconds` | Used when consumers do not override. The API registers the default `LocoConfig` singleton, so this is the API engine default. |
| Core default concurrent flows | 5 | `LocoConfig.MaxConcurrentFlows` | CLI overrides to 1. |
| Core default retry count | 2 | `LocoConfig.DefaultRetryCount` | CLI overrides to 0. |
| HTTP step client timeout | 30 seconds | `WorkflowStepAction` HTTP client setup | Hard-coded in the action path. |
| Parallel step timeout | 5 minutes | `ParallelExecutionEngine` | Default per-step timeout in parallel engine. |
| API pagination `take` | default 20; clamped 1–100 | `WorkflowsController.GetWorkflows` | Out-of-range values are clamped, not rejected. |
| API pagination `skip` | minimum 0 | `WorkflowsController.GetWorkflows` | Negative values become 0. |
| JWT lifetime | 3600 seconds / 1 hour | `AuthenticationController`, `ExpiresIn` | Both token and refresh responses use 3600. |
| Persisted JWT secret file minimum | 32 characters | `JwtSecretResolver.MinimumSecretLength` | Applies when reading the persisted file. Explicitly configured `Jwt__SecretKey` is returned as-is by the resolver; use at least 32 characters operationally. |
| Global rate limit | 1000 requests/minute/partition | `Program.cs` fixed-window limiter | Partition key is JWT `sub` when present, otherwise remote IP address, otherwise literal `anonymous`. |
| `moderate` rate limit | 100 requests/minute | `Program.cs`, `[EnableRateLimiting("moderate")]` | Applied to active workflow endpoints. |
| `strict` rate limit | 10 requests/minute | `Program.cs` | Defined, but no active compiled endpoint using it was found. |
| Workflow validation warning thresholds | id length >100; retryCount >10; retryDelay >300s; timeout >3600s | `MainWorkflowValidator` | These are validation warnings, not hard execution limits. |
| Workflow health warning threshold | steps >100 | `WorkflowHealthChecker` | Health-check warning, distinct from validator warnings. |
| Editor API timeout | 30 seconds | `LocoApiClient` | Axios timeout. |
| Editor API retry count | max 2 retries | `retryNetworkOperation` call in `LocoApiClient` | Initial delay 1000 ms. |
| Editor undo history | 50 entries | `MAX_HISTORY_SIZE` | Used by `workflowStore`. |
| Editor execution polling interval | 2000 ms | `EXECUTION_POLLING_INTERVAL` | Constant in editor. |
| Editor maximum displayed nodes | 100 | `MAX_NODES_DISPLAY` | Display/performance constant, not necessarily a hard validation failure. |
| Editor log buffers | 100 entries | `MAX_LOG_BUFFER_SIZE`, `truncateLogs` default | Client-side constants. |
| Editor node label default maximum | 100 characters | `validateLabel` | Validation helper default. |
| Editor validation score | 0–100 | `workflowValidationService` | Score is heuristic. |
| Backend connector implementations | 28 | `src/Loco.Core/Integrations/Connectors` | Present as code; not verified as wired into active execution. |
| Backend workflow templates | 10 | `WorkflowTemplates.GetAllTemplates()` | Backend ids listed above; static `VisualWorkflow` factories, not active API/CLI templates. |
| Editor palette integrations | 16 | `src/data/integrations.ts` | Editor metadata only. |
| Editor canvas templates | 10 | `src/data/templates.ts` | Different template set from backend. |

## 4. How to re-verify

### 4.1 Static identifier checks

Run from the repository root:

```bash
# Active CLI dispatch
rg -n '"workflow" or "run"|"version"|"help"' src/Loco.Cli/Program.cs

# CLI options and execution branches
rg -n 'visualizeOption|dryRunOption|healthOption|lintOption|testOption|parallelOption' src/Loco.Cli/Commands/WorkflowCommand.cs

# Supported step types
rg -n '"log"|"delay"|"file"|"process"|"command"|"http"|"api"' src/Loco.Core/Workflows src/Loco.Core/Workflow

# Active API routes
rg -n '\[Route|\[Http(Get|Post|Put|Delete)' src/Loco.Api/Controllers/AuthenticationController.cs src/Loco.Api/Controllers/WorkflowsController.cs

# Compilation exclusions for inactive API surfaces
rg -n 'Compile Remove' src/Loco.Api/Loco.Api.csproj

# Connector count and ids
rg -l 'class .*Connector' src/Loco.Core/Integrations/Connectors -g '*.cs' | wc -l
rg -n 'ConnectorId|connectorId|Id\s*=' src/Loco.Core/Integrations/Connectors -g '*.cs'

# Constants
rg -n 'PermitLimit|TimeSpan.FromMinutes|Math.Clamp\(take|ExpiresIn = 3600|MAX_HISTORY_SIZE|EXECUTION_POLLING_INTERVAL|MAX_NODES_DISPLAY' src/Loco.Api src/Loco.VisualEditor/src
```

### 4.2 Build and test commands

The solution projects target .NET 8; the audit machine’s SDK 8 was at `/home/hatch/.dotnet/dotnet` (substitute `dotnet` when it is on `PATH`). `tests/Loco.E2E.Tests` is not part of `Loco.sln` and separately targets `net9.0`, so it is not covered by the solution test command below. It expects a live API at `http://localhost:5000`. In this audit, even after installing a .NET 9 SDK in a temporary directory, restore stopped before test execution with pre-existing `NU1008` central-package-management errors because the E2E project specifies package versions directly; therefore no E2E test count was measured.

```bash
dotnet build Loco.sln
DOTNET_SYSTEM_NET_DISABLEIPV6=1 dotnet test Loco.sln
```

Known environment caveat found during this audit: without an IPv6-disable setting, `dotnet test` aborted before running tests because `vstest.console` could not connect to `testhost` within 90 seconds. Diagnostic logs showed the testhost connection being redirected to the environment proxy endpoint (`...:3128`) and receiving non-JSON proxy data. Setting `DOTNET_SYSTEM_NET_DISABLEIPV6=1` made the testhost connect normally in this environment; use it when reproducing the audit results here. This is an environment/toolchain workaround, not a repository code change. Measured here after adding this map: solution test assemblies totaled 244 tests, 244 passed, 0 failed, 0 skipped (`Loco.Core.Tests` 125, `Loco.Api.Tests` 96, `Loco.Cli.Tests` 23).

Visual editor:

```bash
cd src/Loco.VisualEditor
npm install
npm test -- --run
npm run build
```

Measured here: vitest 159/159 passed; `npm run build` fails with the TypeScript syntax errors listed above.

### 4.3 CLI smoke re-measurement

```bash
dotnet run --project src/Loco.Cli -- workflow workflows/hello-loco.json
dotnet run --project src/Loco.Cli -- workflow workflows/hello-loco.json --dry-run
dotnet run --project src/Loco.Cli -- workflow workflows/hello-loco.json --health
dotnet run --project src/Loco.Cli -- workflow workflows/hello-loco.json --lint
dotnet run --project src/Loco.Cli -- workflow workflows/hello-loco.json --visualize full
```

### 4.4 API smoke re-measurement

Use a throwaway secret of at least 32 characters and a free local port:

```bash
Jwt__SecretKey='replace-with-at-least-32-characters' \
ASPNETCORE_URLS='http://127.0.0.1:5123' \
dotnet run --project src/Loco.Api
```

Then, in another shell:

```bash
curl -i http://127.0.0.1:5123/health

curl -i -X POST http://127.0.0.1:5123/api/v1/authentication/token \
  -H 'Content-Type: application/json' \
  -d '{"username":"audit","password":"audit"}'
```

Use the returned bearer token for workflow creation, execution, and status. The status route is `/api/v1/workflows/{workflowId}/executions/{executionId}`.

### 4.5 File-existence test invariant check

Before adding this file, the repository was checked for tests that fix root file existence or directory listings as invariants. Grep across `tests/` found no assertion on `FEATURE-MAP.md`, root README presence, or fixed root directory listings; test file paths use temporary directories. One `workflows` path reference in `tests/Loco.Cli.Tests/SimpleCommandTests.cs` is trivial/always-passing rather than a root-file invariant. Therefore adding `FEATURE-MAP.md` is not expected to change test results.
