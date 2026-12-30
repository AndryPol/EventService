using EventsApi.Models;

namespace EventsApi.DataAccess;

public interface IEventStore
{
    Event? GetEventById(Guid id);
    IReadOnlyList<Event> GetAllEvents();
    void AddEvent(Event ev);
    Event? UpdateEvent(Guid id, Action<Event> update);
    void RemoveEvent(Guid id);
}
