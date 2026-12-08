# Architecture

```mermaid
flowchart LR
  Client -->|X-Api-Key| API[ASP.NET Core API]
  API --> DB[(PostgreSQL)]
  API --> OB[Outbox publisher]
  OB --> MQ[(RabbitMQ durable work queue)]
  MQ --> W[Worker Service]
  W --> DB
  W --> H[Allow-listed job handlers]
```

The API stores a job and an outbox row in one PostgreSQL transaction. A hosted publisher polls unpublished rows and publishes persistent messages. The worker consumes with manual acknowledgements and records attempts. PostgreSQL is the source of truth; RabbitMQ is a delivery mechanism.
