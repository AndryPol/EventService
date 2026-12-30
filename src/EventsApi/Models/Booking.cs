namespace EventsApi.Models;

public class Booking
{
    public Guid Id { get; private set; }
    public Guid EventId { get; private set; }
    public BookingStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? ProcessedAt { get; private set; }
    public Event Event { get; set; } = null!;

    private Booking() { }

    public static Booking CreatePending(Guid eventId)
    {
        return new Booking
        {
            Id = Guid.NewGuid(),
            EventId = eventId,
            Status = BookingStatus.Pending,
            CreatedAt = DateTime.UtcNow,
            ProcessedAt = null
        };
    }

    public void Confirm()
    {
        if (Status != BookingStatus.Pending)
            throw new InvalidOperationException("Only pending bookings can be confirmed.");
        Status = BookingStatus.Confirmed;
        ProcessedAt = DateTime.UtcNow;
    }

    public void Reject()
    {
        if (Status != BookingStatus.Pending)
            throw new InvalidOperationException("Only pending bookings can be rejected.");
        Status = BookingStatus.Rejected;
        ProcessedAt = DateTime.UtcNow;
    }

    public Booking Clone() => new()
    {
        Id = Id,
        EventId = EventId,
        Status = Status,
        CreatedAt = CreatedAt,
        ProcessedAt = ProcessedAt
    };
}
