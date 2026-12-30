using EventsApi.Dto;
using EventsApi.Models;

namespace EventsApi.Services;

public interface IEventService
{
    Task<PaginatedResult<Event>> GetEventsAsync(
        string? title, DateTime? from, DateTime? to, int page, int pageSize, CancellationToken ct = default);
    Task<Event> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Event> AddEventAsync(Event newEvent, CancellationToken ct = default);
    Task<Event> UpdateEventAsync(Guid id, Event updated, CancellationToken ct = default);
    Task RemoveEventAsync(Guid id, CancellationToken ct = default);
}
