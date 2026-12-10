using EventsApi.DataAccess;
using EventsApi.Dto;
using EventsApi.Exceptions;
using EventsApi.Models;

namespace EventsApi.Services;

public class EventService : IEventService
{
    public const int MaxPageSize = 100;

    private readonly IEventStore _store;

    public EventService(IEventStore store)
    {
        _store = store;
    }

    public Event AddEvent(Event newEvent)
    {
        newEvent.Id = Guid.NewGuid();
        _store.AddEvent(newEvent);
        return newEvent.Clone();
    }

    public PaginatedResult<Event> GetEvents(
        string? title, DateTime? from, DateTime? to, int page, int pageSize)
    {
        if (page < 1 || pageSize < 1)
            throw new AppValidationException("page and pageSize must be >= 1.");
        if (pageSize > MaxPageSize)
            throw new AppValidationException($"pageSize must be <= {MaxPageSize}.");

        IEnumerable<Event> query = _store.GetAllEvents();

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
            : ordered.Skip((int)offset).Take(pageSize).ToList();

        return new PaginatedResult<Event>
        {
            TotalCount = totalCount,
            Items = items,
            Page = page,
            PageSize = pageSize
        };
    }

    public Event GetById(Guid id)
    {
        return _store.GetEventById(id)
            ?? throw new NotFoundException($"Event with id {id} was not found.");
    }

    public Event UpdateEvent(Guid id, Event updated)
    {
        var existing = _store.GetEventById(id)
            ?? throw new NotFoundException($"Event with id {id} was not found.");
        existing.Update(updated);
        _store.UpdateEvent(existing);
        return existing.Clone();
    }

    public void RemoveEvent(Guid id)
    {
        if (_store.GetEventById(id) is null)
            throw new NotFoundException($"Event with id {id} was not found.");
        _store.RemoveEvent(id);
    }
}