# Distributed Job Processing Platform

A learning/portfolio modular monolith: ASP.NET Core API, PostgreSQL persistence, RabbitMQ delivery, and a separate .NET Worker Service. Only allow-listed handlers execute; user-supplied code is never executed.

## Requirements
.NET 10 SDK, Docker Engine with Compose v2. The project targets .NET 10 (LTS).

## Local setup
1. Copy `.env.example` to `.env` and replace every placeholder with strong local-only values. Never commit `.env`.
2. Run `docker compose up --build`.
3. API base URL: `http://localhost:8080`; OpenAPI document: `/openapi/v1.json`; health: `/health`. RabbitMQ management UI: `http://localhost:15672`.
4. Send `X-Api-Key: <your API_KEY>` on API requests. This starter uses one configured API key as the owner identity.

## Submit a job
```bash
curl -X POST http://localhost:8080/api/jobs \
  -H 'Content-Type: application/json' -H 'X-Api-Key: replace-with-your-key' \
  -d '{"type":"report.generate","payload":{"name":"sample","columns":["id","label"],"rows":[["1","hello"]]}}'
```
Supported types: `report.generate` (creates CSV result content) and `file.process` (validates Base64 bytes and returns size + SHA-256). Payload schemas are enforced before persistence.

## API
- `POST /api/jobs` submit (`type`, `payload`, optional `runAt`, `maxAttempts`).
- `GET /api/jobs` list with `status`, `type`, `search`, `page`, `pageSize`.
- `GET /api/jobs/{id}` details and attempts.
- `POST /api/jobs/{id}/cancel` cancels queued jobs only.
- `GET /api/metrics` basic owner-scoped counts and average completed duration.
All routes except `/health` require `X-Api-Key`; each key scopes access to its own jobs. Rotate/configure keys out-of-band.

## Reliability model
The job and outbox row are committed together before publication. The publisher retries pending rows on subsequent polls. RabbitMQ uses durable queue and persistent messages; the worker uses manual ack. Delivery is **at least once**, not exactly once: a worker may complete side effects and crash before ack, so duplicate delivery is possible. Handlers must be idempotent. Current built-in handlers are deterministic computations and persist their result on the job record. A bounded attempt count uses exponential delay; exhausted jobs become `DeadLettered` and are retained in PostgreSQL for inspection. The `jobs.dead` queue is provisioned for operational dead-letter routing, while terminal job state is the canonical dead-letter record.

## Tests
Run `dotnet test` from repository root. Tests cover payload validation and allow-listing. Integration tests requiring PostgreSQL/RabbitMQ are not included in this initial snapshot and should be added before production use.

## Migrations
The API currently creates the schema at startup using EF Core `EnsureCreated` for local evaluation. For production, generate and apply reviewed migrations after installing the .NET SDK: `dotnet tool install --global dotnet-ef --version 10.0.0`, then `dotnet ef migrations add InitialCreate --project src/JobPlatform.Core --startup-project src/JobPlatform.Api`, followed by `dotnet ef database update --project src/JobPlatform.Core --startup-project src/JobPlatform.Api`. Review generated migrations before deployment.

## Security and limitations
This starter API-key scheme is a single shared key per deployment, not a user registration/key-management service. Do not expose it publicly as-is. Use a secret manager, per-user hashed API keys, rate limiting, payload-size limits, migrations, observability, and integration/load tests before production. Cancellation is only safe before processing begins. Scheduled jobs currently wait in a worker after delivery; long-horizon scheduling should use a scheduler/outbox dispatcher. Publisher concurrency and worker crash recovery need further hardening for multi-replica production deployment.

## Architecture
See [architecture](docs/architecture.md), [job lifecycle](docs/job-lifecycle.md), and [schema](docs/schema.md). Import `postman/Distributed-Job-Platform.postman_collection.json` into Postman.
