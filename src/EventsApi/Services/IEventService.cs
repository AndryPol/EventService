using EventsApi.Dto;
using EventsApi.Models;

namespace EventsApi.Services;

public interface IEventService
{
    PaginatedResult<Event> GetEvents(string? title, DateTime? from, DateTime? to, int page, int pageSize);
    Event GetById(Guid id);
    Event AddEvent(Event newEvent);
    Event UpdateEvent(Guid id, Event updated);
    void RemoveEvent(Guid id);
}
