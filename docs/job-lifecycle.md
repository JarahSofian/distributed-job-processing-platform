# Job lifecycle

```mermaid
stateDiagram-v2
 [*] --> Queued
 Queued --> Processing
 Processing --> Completed
 Processing --> Queued: transient error and retries remain
 Processing --> DeadLettered: attempts exhausted
 Queued --> Cancelled: cancellation before execution
```

A scheduled job is accepted and persisted immediately; the worker waits until its scheduled time after receiving the message. For large schedules, use a dedicated scheduler rather than holding a worker delivery.
