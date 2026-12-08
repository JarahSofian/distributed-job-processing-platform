using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
namespace JobPlatform.Core;
public sealed class RabbitMqOptions { public string Host { get; set; } = "localhost"; public string User { get; set; } = "guest"; public string Password { get; set; } = "guest"; }
public sealed class JobPublisher(IConfigurationShim config) { }
public interface IConfigurationShim { string Get(string key, string fallback); }
public sealed class RabbitConnection(RabbitMqOptions options) : IAsyncDisposable
{
    private IConnection? _connection;
    public async Task<IChannel> OpenChannelAsync(CancellationToken ct = default)
    {
        _connection ??= await new ConnectionFactory { HostName=options.Host, UserName=options.User, Password=options.Password, DispatchConsumersAsync=true }.CreateConnectionAsync(ct);
        var channel = await _connection.CreateChannelAsync(cancellationToken:ct);
        await channel.QueueDeclareAsync("jobs.work", durable:true, exclusive:false, autoDelete:false, cancellationToken:ct);
        await channel.QueueDeclareAsync("jobs.dead", durable:true, exclusive:false, autoDelete:false, cancellationToken:ct);
        return channel;
    }
    public async ValueTask DisposeAsync() { if (_connection is not null) await _connection.DisposeAsync(); }
}
public static class MessageCodec { public static byte[] Encode(JobMessage message) => JsonSerializer.SerializeToUtf8Bytes(message); public static JobMessage? Decode(ReadOnlyMemory<byte> body) => JsonSerializer.Deserialize<JobMessage>(body.Span); }
