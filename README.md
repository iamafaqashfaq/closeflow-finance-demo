# CloseFlow — Financial month-end close demonstration

A private, AI-assisted portfolio demonstration of financial workflow orchestration, using entirely synthetic ledgers and simulated notifications. This is not a reproduction of an employer system, actual financial data, an accounting product, or proof of unaided authorship. It has no connection to any ERP or external messaging service.

## Run locally
Requires .NET 10 SDK. From repository root:
```sh
dotnet run --project src/CloseFlow.Api --urls http://localhost:5080
```
Open http://localhost:5080. SQLite initializes automatically in the process working directory. To select a different local database, set `CloseFlow__Database=/path/to/local.db`. No credentials necessary.

## Demo
1. Choose an accounting period, click **Start close**.
2. Click **Next step** to advance one checkpoint or **Run to checkpoint** to advance to completion or failure.
3. Observe validated synthetic journal data, equal debit and credit totals, financial summary, chronological audit, and a simulated outbox record. Export the generated report as CSV.
4. Choose a fresh period and enable **Simulate reconciliation fault** before starting. Run to checkpoint. The run stops at reconciliation, with no report or notification created. Retry resumes from the last committed step rather than starting over. The demo does not send notifications.

![Completed close dashboard, synthetic example](docs/closeflow-completed.png)

## Architecture

Browser HTML/CSS/JavaScript → ASP.NET Core minimal HTTP API → CloseStore transaction orchestrator → SQLite runs, report, audit and outbox tables. No remote dependencies at runtime.

- Each period is a unique run. Start, retry and replay after completion are idempotent.
- Each explicit advance commits one checkpoint in a database write transaction. In the same transaction the workflow persists state, audit and any output. A competing request serializes on SQLite's immediate write transaction. A retry resumes at the failed checkpoint. A period-keyed report and outbox key prohibit duplicate artifacts.
- Financial amounts are signed 64-bit integer cents. Every journal is balanced before reports are generated. Revenue, expense, net income and total journal debit/credit are calculated from explicit seeded lines.
- The notification is a simulated transactional outbox record, not an external email or claimed delivery.
- Ledger data is a fixed, immutable synthetic fixture; a new period creates an independent workflow over that fixture.

API: GET /api/periods, GET /api/periods/{YYYY-MM}, POST /api/periods/{YYYY-MM}/start with `{"simulateFailure":true}`, POST /advance, POST /retry, GET /health. Period operations use the same /api/periods/{YYYY-MM} prefix. Invalid periods receive 400. A period never started returns NotStarted.

## Verification

```sh
dotnet test tests/CloseFlow.Tests
```

Tests exercise duplicate starts, precise financial totals, pause/retry, no duplicate audit/output, process restart, parallel advances, independent periods, invalid periods and read-only unstarted state. A browser dashboard and HTTP smoke test use the same endpoint as the user. For a repeatable browser check, start a fresh test database and run the app on port 5087, install Node.js Playwright separately, and run `node tests/browser-smoke.cjs`. Optionally set `CHROME_PATH` and `CLOSEFLOW_URL`. Example screenshots in docs were captured from the real local app after a simulated fault and successful retry. The included GitHub Actions workflow runs the .NET test suite; see the repository Actions tab for the exact run result. Browser smoke verification is local.

## Boundaries
This local demonstration deliberately omits actual posting, production-grade tenant authentication/authorization, job queue workers and retry backoff, an immutable source ledger snapshot store, fiscal-calendar policy, ERP adapters, accounting controls, financial approvals, secret management, telemetry and notification delivery. A deployed system would need these along with security, financial and operational review. Do not expose the unauthenticated local demo on the internet. Repeated advance calls while Running intentionally move to the next distinct checkpoint; they are not request-ID deduplicated.
