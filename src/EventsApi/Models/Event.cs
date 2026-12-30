using EventsApi.Dto;
using EventsApi.Exceptions;

namespace EventsApi.Models;

public class Event
{
    public Guid Id { get; set; }
    public string Title { get; set; }
    public string? Description { get; set; }
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }
    public int TotalSeats { get; private set; }
    public int AvailableSeats { get; private set; }
    public List<Booking> Bookings { get; set; } = [];

    private Event()
    {
        Title = null!;
    }

    public Event(EventDto dto)
    {
        if (dto.TotalSeats is null || dto.TotalSeats <= 0)
            throw new AppValidationException("TotalSeats must be greater than zero.");

        Title = dto.Title!;
        Description = dto.Description;
        StartAt = NormalizeToUtc(dto.StartAt!.Value);
        EndAt = NormalizeToUtc(dto.EndAt!.Value);
        if (EndAt <= StartAt)
            throw new AppValidationException("EndAt must be later than StartAt.");

        TotalSeats = dto.TotalSeats.Value;
        AvailableSeats = TotalSeats;
    }

    public bool TryReserveSeats(int count = 1)
    {
        if (count <= 0)
            throw new ArgumentOutOfRangeException(nameof(count));

        if (AvailableSeats < count)
            return false;

        AvailableSeats -= count;
        return true;
    }

    public void ReleaseSeats(int count = 1)
    {
        if (count <= 0)
            throw new ArgumentOutOfRangeException(nameof(count));

        AvailableSeats = Math.Min(TotalSeats, AvailableSeats + count);
    }

    public void Update(Event updated)
    {
        if (updated.EndAt <= updated.StartAt)
            throw new AppValidationException("EndAt must be later than StartAt.");

        var bookedSeats = TotalSeats - AvailableSeats;
        if (updated.TotalSeats < bookedSeats)
            throw new AppValidationException("TotalSeats cannot be less than booked seats.");

        Title = updated.Title;
        Description = updated.Description;
        StartAt = updated.StartAt;
        EndAt = updated.EndAt;
        TotalSeats = updated.TotalSeats;
        AvailableSeats = TotalSeats - bookedSeats;
    }

    public Event Clone()
    {
        return new Event(this);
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

    private Event(Event other)
    {
        Id = other.Id;
        Title = other.Title;
        Description = other.Description;
        StartAt = other.StartAt;
        EndAt = other.EndAt;
        TotalSeats = other.TotalSeats;
        AvailableSeats = other.AvailableSeats;
    }
}
