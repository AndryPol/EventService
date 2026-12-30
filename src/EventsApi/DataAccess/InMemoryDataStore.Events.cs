using EventsApi.Models;

namespace EventsApi.DataAccess;

public partial class InMemoryDataStore : IEventStore
{
    private readonly Dictionary<Guid, Event> _events = [];
    private readonly Lock _eventsLock = new();

    public Event? GetEventById(Guid id)
    {
        lock (_eventsLock)
            return _events.TryGetValue(id, out var ev) ? ev.Clone() : null;
    }

    public IReadOnlyList<Event> GetAllEvents()
    {
        lock (_eventsLock)
            return _events.Values.Select(e => e.Clone()).ToList();
    }

    public void AddEvent(Event ev)
    {
        lock (_eventsLock)
            _events[ev.Id] = ev;
    }

    public Event? UpdateEvent(Guid id, Action<Event> update)
    {
        lock (_eventsLock)
        {
            if (!_events.TryGetValue(id, out var ev))
                return null;

            update(ev);
            return ev.Clone();
        }
    }

    public void RemoveEvent(Guid id)
    {
        lock (_eventsLock)
            _events.Remove(id);
    }
}