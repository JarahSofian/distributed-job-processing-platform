namespace JobPlatform.Core;

public enum JobStatus { Queued, Processing, Completed, Failed, DeadLettered, Cancelled }
public sealed class JobRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string OwnerId { get; set; } = "";
    public string Type { get; set; } = "";
    public string PayloadJson { get; set; } = "{}";
    public JobStatus Status { get; set; } = JobStatus.Queued;
    public int Attempts { get; set; }
    public int MaxAttempts { get; set; } = 4;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ScheduledAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? ResultJson { get; set; }
    public string? Error { get; set; }
    public List<JobAttempt> History { get; set; } = [];
}
public sealed class JobAttempt
{
    public long Id { get; set; }
    public Guid JobId { get; set; }
    public int Number { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string Outcome { get; set; } = "Started";
    public string? Error { get; set; }
}
public sealed class OutboxMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid JobId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PublishedAt { get; set; }
    public int PublishAttempts { get; set; }
}
public sealed record SubmitJobRequest(string Type, System.Text.Json.JsonElement Payload, DateTimeOffset? RunAt = null, int? MaxAttempts = null);
public sealed record JobMessage(Guid JobId);
public sealed record ReportPayload(string Name, string[] Columns, string[][] Rows);
public sealed record FileProcessPayload(string FileName, string ContentBase64);
