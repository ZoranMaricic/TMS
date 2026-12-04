using Microsoft.Extensions.DependencyInjection;
using Tms.Shared.Abstractions.Messaging;

namespace Tms.Shared.Infrastructure.Messaging;

public static class MessagingExtensions
{
    /// <summary>Subscribe a handler; <paramref name="schema"/> is the subscriber module schema (its inbox).</summary>
    public static IServiceCollection AddEventHandler<TEvent, THandler>(this IServiceCollection services, string schema)
        where TEvent : class, IEvent
        where THandler : class, IEventHandler<TEvent>
    {
        services.AddScoped<THandler>();
        services.AddSingleton(new EventHandlerRegistration(typeof(TEvent).Name, typeof(TEvent), typeof(THandler), schema));
        return services;
    }
}
