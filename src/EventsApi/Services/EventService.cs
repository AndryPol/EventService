using EventsApi.Dto;
using EventsApi.Exceptions;
using EventsApi.Models;

namespace EventsApi.Services;

public class EventService : IEventService
{
    public const int MaxPageSize = 100;
    private readonly Dictionary<int, Event> _events = [];
    private readonly Lock _lock = new();
    private int _eventId;
    public Event AddEvent(Event newEvent)
    {
        lock (_lock)
        {
            newEvent.Id = Interlocked.Increment(ref _eventId);
            _events.Add(newEvent.Id, newEvent);
            return newEvent.Clone();
        }
    }

    public PaginatedResult<Event> GetEvents(
    string? title, DateTime? from, DateTime? to, int page, int pageSize)
    {
        if (page < 1 || pageSize < 1)
            throw new AppValidationException("page and pageSize must be >= 1.");
        if (pageSize > MaxPageSize)
            throw new AppValidationException($"pageSize must be <= {MaxPageSize}.");
        lock (_lock)
        {
            IEnumerable<Event> query = _events.Values;

            if (!string.IsNullOrWhiteSpace(title))
                query = query.Where(e => e.Title.Contains(title, StringComparison.OrdinalIgnoreCase));
            if (from.HasValue)
                query = query.Where(e => e.StartAt >= from.Value);
            if (to.HasValue)
                query = query.Where(e => e.EndAt <= to.Value);

            var ordered = query.OrderBy(e => e.StartAt).ThenBy(e => e.Id);
            var totalCount = ordered.Count();

            var offset = (long)(page - 1) * pageSize;
            var items = offset >= totalCount
                ? new List<Event>()
                : ordered.Skip((int)offset).Take(pageSize).Select(e => e.Clone()).ToList();

            return new PaginatedResult<Event>
            {
                TotalCount = totalCount,
                Items = items,
                Page = page,
                PageSize = pageSize
            };
        }
    }

    public Event GetById(int id)
    {
        lock (_lock)
        {
            if (_events.TryGetValue(id, out var result))
                return result.Clone();
            throw new NotFoundException($"Event with id {id} was not found.");
        }
    }

    public void RemoveEvent(int id)
    {
        lock (_lock)
        {
            if (!_events.Remove(id))
                throw new NotFoundException($"Event with id {id} was not found.");
        }
    }

    public Event UpdateEvent(int id, Event updated)
    {
        lock (_lock)
        {
            if (!_events.TryGetValue(id, out var existing))
                throw new NotFoundException($"Event with id {id} was not found.");
            existing.Update(updated);
            return existing.Clone();
        }
    }
}
