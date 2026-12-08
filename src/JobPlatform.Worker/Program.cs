using System.Text.Json;
using JobPlatform.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var host=Host.CreateApplicationBuilder(args);
host.Services.AddDbContext<JobsDbContext>(o=>o.UseNpgsql(host.Configuration.GetConnectionString("Jobs")));
host.Services.AddSingleton(new RabbitMqOptions { Host=host.Configuration["RabbitMq:Host"]??"localhost", User=host.Configuration["RabbitMq:User"]??"guest", Password=host.Configuration["RabbitMq:Password"]??"guest" });
host.Services.AddSingleton<RabbitConnection>(); host.Services.AddHostedService<JobWorker>(); await host.Build().RunAsync();

public sealed class JobWorker(RabbitConnection rabbit,IServiceScopeFactory scopes,ILogger<JobWorker> log):BackgroundService
{
 protected override async Task ExecuteAsync(CancellationToken stoppingToken)
 {
  await using var channel=await rabbit.OpenChannelAsync(stoppingToken); await channel.BasicQosAsync(0,1,false,stoppingToken);
  var consumer=new AsyncEventingBasicConsumer(channel); consumer.ReceivedAsync+=async (_,ea)=> { var msg=MessageCodec.Decode(ea.Body); if(msg is null){await channel.BasicNackAsync(ea.DeliveryTag,false,false,stoppingToken);return;} try { await Process(msg.JobId,stoppingToken); await channel.BasicAckAsync(ea.DeliveryTag,false,stoppingToken); } catch(Exception ex){log.LogError(ex,"Worker failed for {JobId}",msg.JobId); await channel.BasicNackAsync(ea.DeliveryTag,false,false,stoppingToken);} };
  await channel.BasicConsumeAsync("jobs.work",false,consumer,stoppingToken); try { await Task.Delay(Timeout.Infinite,stoppingToken); } catch(OperationCanceledException) { }
 }
 private async Task Process(Guid id,CancellationToken ct)
 {
  using var scope=scopes.CreateScope(); var db=scope.ServiceProvider.GetRequiredService<JobsDbContext>(); var job=await db.Jobs.Include(j=>j.History).FirstOrDefaultAsync(j=>j.Id==id,ct); if(job is null||job.Status is JobStatus.Completed or JobStatus.DeadLettered or JobStatus.Cancelled)return; if(job.ScheduledAt> DateTimeOffset.UtcNow) { await Task.Delay(job.ScheduledAt.Value-DateTimeOffset.UtcNow,ct); }
  if(job.Status==JobStatus.Processing)return; job.Status=JobStatus.Processing; job.StartedAt=DateTimeOffset.UtcNow; job.Attempts++; var attempt=new JobAttempt {JobId=job.Id,Number=job.Attempts,StartedAt=DateTimeOffset.UtcNow}; job.History.Add(attempt); await db.SaveChangesAsync(ct);
  try { var result=await ExecuteHandler(job,ct); job.ResultJson=result; job.Status=JobStatus.Completed; job.CompletedAt=DateTimeOffset.UtcNow; attempt.Outcome="Completed"; } catch(Exception ex) { attempt.Error=ex.Message; attempt.Outcome="Failed"; job.Error=ex.Message; if(job.Attempts>=job.MaxAttempts) job.Status=JobStatus.DeadLettered; else { job.Status=JobStatus.Queued; await Task.Delay(TimeSpan.FromSeconds(Math.Min(30,Math.Pow(2,job.Attempts))),ct); db.Outbox.Add(new OutboxMessage{JobId=job.Id}); } } finally { attempt.FinishedAt=DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct); }
 }
 private static Task<string> ExecuteHandler(JobRecord job,CancellationToken ct)
 {
  if(job.Type==JobTypes.Report){var p=JsonSerializer.Deserialize<ReportPayload>(job.PayloadJson)!; var csv=string.Join("\n",new[]{string.Join(',',p.Columns)}.Concat(p.Rows.Select(r=>string.Join(',',r.Select(Escape))))); return Task.FromResult(JsonSerializer.Serialize(new {fileName=p.Name+".csv",content=csv,bytes=System.Text.Encoding.UTF8.GetByteCount(csv)}));}
  if(job.Type==JobTypes.FileProcess){var p=JsonSerializer.Deserialize<FileProcessPayload>(job.PayloadJson)!; var bytes=Convert.FromBase64String(p.ContentBase64); return Task.FromResult(JsonSerializer.Serialize(new {fileName=p.FileName,bytes=bytes.Length,sha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))}));}
  throw new InvalidOperationException("No handler registered for this job type.");
 }
 private static string Escape(string value)=>"\""+value.Replace("\"","\"\"")+"\"";
}
