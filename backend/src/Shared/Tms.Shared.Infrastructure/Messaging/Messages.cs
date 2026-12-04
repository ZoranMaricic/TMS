using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tms.Shared.Infrastructure.Messaging;

public sealed class OutboxMessage
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Payload { get; set; } = "{}";
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}

public sealed class InboxMessage
{
    public Guid MessageId { get; set; }
    public string Handler { get; set; } = "";
    public DateTimeOffset ProcessedAt { get; set; }
}

/// <summary>JSON used across module boundaries (events and module client contracts).</summary>
public static class ModuleJson
{
    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return o;
    }
}

public sealed record EventHandlerRegistration(string EventName, Type EventType, Type HandlerType, string Schema)
{
    public string HandlerName => HandlerType.FullName ?? HandlerType.Name;
}
