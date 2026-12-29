using EventsApi.Models;

namespace EventsApi.DataAccess;

public interface IEventStore
{
    Event? GetEventById(Guid id);
    IReadOnlyList<Event> GetAllEvents();
    void AddEvent(Event ev);
    void UpdateEvent(Event ev);
    void RemoveEvent(Guid id);
}
