# Database schema

- `Jobs`: owner/API key identity, type, JSON payload, state, attempt limit, timestamps, result/error.
- `JobAttempts`: one row per execution attempt with outcome and error.
- `OutboxMessages`: durable pending publications, linked by JobId.

Indexes support owner/time listing, state/schedule polling, pending outbox scans, and unique attempt number per job. EF Core creates the schema at startup for this learning project; use reviewed migrations for production.
