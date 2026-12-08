using System.Security.Cryptography;
using System.Text;
using JobPlatform.Core;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<JobsDbContext>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("Jobs")));
builder.Services.AddSingleton(new RabbitMqOptions { Host=builder.Configuration["RabbitMq:Host"] ?? "localhost", User=builder.Configuration["RabbitMq:User"] ?? "guest", Password=builder.Configuration["RabbitMq:Password"] ?? "guest" });
builder.Services.AddSingleton<RabbitConnection>();
builder.Services.AddHostedService<OutboxPublisher>();
builder.Services.AddEndpointsApiExplorer(); builder.Services.AddOpenApi();
var app = builder.Build();
using (var startupScope = app.Services.CreateScope())
{
    var db = startupScope.ServiceProvider.GetRequiredService<JobsDbContext>();
    await db.Database.EnsureCreatedAsync();
}
app.MapOpenApi();
app.Use(async (ctx,next) => {
    if (ctx.Request.Path == "/health") { await next(); return; }
    var expected = app.Configuration["ApiKey"] ?? ""; var supplied = ctx.Request.Headers["X-Api-Key"].ToString();
    if (string.IsNullOrWhiteSpace(expected) || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(supplied))) { ctx.Response.StatusCode=401; await ctx.Response.WriteAsJsonAsync(new { error="Valid X-Api-Key required." }); return; }
    ctx.Items["owner"] = supplied; await next();
});
app.MapGet("/health", () => Results.Ok(new { status="ok" }));
app.MapPost("/api/jobs", async (SubmitJobRequest request, HttpContext ctx, JobsDbContext db) => {
    var error=JobTypes.Validate(request.Type, request.Payload); if (error.Length>0) return Results.ValidationProblem(new Dictionary<string,string[]> { ["payload"]=[error] });
    var runAt=request.RunAt?.ToUniversalTime(); if (runAt is not null && runAt < DateTimeOffset.UtcNow.AddSeconds(-5)) return Results.BadRequest(new { error="RunAt must be in the future." });
    var job=new JobRecord { OwnerId=(string)ctx.Items["owner"]!, Type=request.Type, PayloadJson=request.Payload.GetRawText(), ScheduledAt=runAt, MaxAttempts=Math.Clamp(request.MaxAttempts ?? 4,1,10) };
    db.Jobs.Add(job); db.Outbox.Add(new OutboxMessage { JobId=job.Id }); await db.SaveChangesAsync(); return Results.Accepted($"/api/jobs/{job.Id}", new { job.Id, job.Status, job.CreatedAt });
});
app.MapGet("/api/jobs", async (HttpContext ctx, JobsDbContext db, string? status, string? type, string? search, int page=1, int pageSize=20) => {
    page=Math.Max(1,page); pageSize=Math.Clamp(pageSize,1,100); var q=db.Jobs.AsNoTracking().Where(j=>j.OwnerId==(string)ctx.Items["owner"]!);
    if(Enum.TryParse<JobStatus>(status,true,out var s)) q=q.Where(j=>j.Status==s); if(!string.IsNullOrWhiteSpace(type)) q=q.Where(j=>j.Type==type); if(!string.IsNullOrWhiteSpace(search)) q=q.Where(j=>j.Id.ToString().Contains(search)||j.Error!.Contains(search));
    var total=await q.CountAsync(); var items=await q.OrderByDescending(j=>j.CreatedAt).Skip((page-1)*pageSize).Take(pageSize).Select(j=>new {j.Id,j.Type,j.Status,j.Attempts,j.CreatedAt,j.ScheduledAt,j.StartedAt,j.CompletedAt,j.Error}).ToListAsync(); return Results.Ok(new {page,pageSize,total,items});
});
app.MapGet("/api/jobs/{id:guid}", async (Guid id,HttpContext ctx,JobsDbContext db)=> { var j=await db.Jobs.AsNoTracking().Include(x=>x.History).FirstOrDefaultAsync(x=>x.Id==id && x.OwnerId==(string)ctx.Items["owner"]!); return j is null?Results.NotFound():Results.Ok(j); });
app.MapPost("/api/jobs/{id:guid}/cancel", async (Guid id,HttpContext ctx,JobsDbContext db)=> { var j=await db.Jobs.FirstOrDefaultAsync(x=>x.Id==id&&x.OwnerId==(string)ctx.Items["owner"]!); if(j is null)return Results.NotFound(); if(j.Status is JobStatus.Processing or JobStatus.Completed or JobStatus.Failed or JobStatus.DeadLettered)return Results.Conflict(new {error="Job is already running or terminal; cancellation is not safe."}); j.Status=JobStatus.Cancelled; await db.SaveChangesAsync(); return Results.Ok(new {j.Id,j.Status}); });
app.MapGet("/api/metrics", async (HttpContext ctx,JobsDbContext db)=> { var owner=(string)ctx.Items["owner"]!; var jobs=await db.Jobs.Where(j=>j.OwnerId==owner).ToListAsync(); var completed=jobs.Where(j=>j.Status==JobStatus.Completed&&j.StartedAt!=null&&j.CompletedAt!=null).ToList(); return Results.Ok(new {total=jobs.Count,completed=jobs.Count(j=>j.Status==JobStatus.Completed),failed=jobs.Count(j=>j.Status is JobStatus.Failed or JobStatus.DeadLettered),queued=jobs.Count(j=>j.Status==JobStatus.Queued),averageDurationMs=completed.Count==0?0:completed.Average(j=>(j.CompletedAt!.Value-j.StartedAt!.Value).TotalMilliseconds)}); });
app.Run();
public partial class Program { }

public sealed class OutboxPublisher(IServiceScopeFactory scopes, RabbitConnection rabbit, ILogger<OutboxPublisher> logger) : BackgroundService
{
 protected override async Task ExecuteAsync(CancellationToken stoppingToken)
 {
  while(!stoppingToken.IsCancellationRequested) { try { using var scope=scopes.CreateScope(); var db=scope.ServiceProvider.GetRequiredService<JobsDbContext>(); var pending=await db.Outbox.Where(x=>x.PublishedAt==null).OrderBy(x=>x.CreatedAt).Take(50).ToListAsync(stoppingToken); if(pending.Count>0) { await using var ch=await rabbit.OpenChannelAsync(stoppingToken); foreach(var item in pending) { try { await ch.BasicPublishAsync(exchange:"",routingKey:"jobs.work",mandatory:true, basicProperties:new RabbitMQ.Client.BasicProperties { Persistent=true, MessageId=item.JobId.ToString() }, body:MessageCodec.Encode(new JobMessage(item.JobId)), cancellationToken:stoppingToken); item.PublishedAt=DateTimeOffset.UtcNow; item.PublishAttempts++; } catch(Exception ex) { item.PublishAttempts++; logger.LogWarning(ex,"Outbox publish failed for {JobId}",item.JobId); } } await db.SaveChangesAsync(stoppingToken); } } catch(Exception ex) { logger.LogError(ex,"Outbox publisher cycle failed"); } await Task.Delay(TimeSpan.FromSeconds(2),stoppingToken); }
 }
}
