namespace Tms.Shared.Abstractions.Messaging;

/// <summary>Integration event. Routed by class name, so subscribers keep a local copy with the same name.</summary>
public interface IEvent;

public interface IEventHandler<in TEvent> where TEvent : class, IEvent
{
    Task HandleAsync(TEvent @event, CancellationToken cancellationToken);
}
