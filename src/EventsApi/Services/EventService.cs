using EventsApi.DataAccess;
using EventsApi.Dto;
using EventsApi.Exceptions;
using EventsApi.Models;
using Microsoft.EntityFrameworkCore;

namespace EventsApi.Services;

public class EventService : IEventService
{
    public const int MaxPageSize = 100;

    private readonly AppDbContext _context;

    public EventService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<Event> AddEventAsync(Event newEvent, CancellationToken ct = default)
    {
        newEvent.Id = Guid.NewGuid();
        _context.Events.Add(newEvent);
        await _context.SaveChangesAsync(ct);
        return newEvent;
    }

    public async Task<PaginatedResult<Event>> GetEventsAsync(
        string? title, DateTime? from, DateTime? to, int page, int pageSize, CancellationToken ct = default)
    {
        if (page < 1 || pageSize < 1)
            throw new AppValidationException("page and pageSize must be >= 1.");
        if (pageSize > MaxPageSize)
            throw new AppValidationException($"pageSize must be <= {MaxPageSize}.");

        IQueryable<Event> query = _context.Events.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(title))
        {
            var normalizedTitle = title.ToLower();
            query = query.Where(e => e.Title.ToLower().Contains(normalizedTitle));
        }
        if (from.HasValue)
            query = query.Where(e => e.StartAt >= NormalizeToUtc(from.Value));
        if (to.HasValue)
            query = query.Where(e => e.EndAt <= NormalizeToUtc(to.Value));

        var ordered = query.OrderBy(e => e.StartAt).ThenBy(e => e.Id);
        var totalCount = await ordered.CountAsync(ct);

        var offset = (long)(page - 1) * pageSize;
        var items = offset >= totalCount
            ? new List<Event>()
            : await ordered.Skip((int)offset).Take(pageSize).ToListAsync(ct);

        return new PaginatedResult<Event>
        {
            TotalCount = totalCount,
            Items = items,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<Event> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await _context.Events
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new NotFoundException($"Event with id {id} was not found.");
    }

    public async Task<Event> UpdateEventAsync(Guid id, Event updated, CancellationToken ct = default)
    {
        var existing = await _context.Events
            .FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new NotFoundException($"Event with id {id} was not found.");

        existing.Update(updated);
        await _context.SaveChangesAsync(ct);
        return existing;
    }

    public async Task RemoveEventAsync(Guid id, CancellationToken ct = default)
    {
        var existing = await _context.Events
            .FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new NotFoundException($"Event with id {id} was not found.");

        _context.Events.Remove(existing);
        await _context.SaveChangesAsync(ct);
    }

    private static DateTime NormalizeToUtc(DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
    }
}
