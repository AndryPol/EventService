using EventsApi.Models;

namespace EventsApi.DataAccess;

public partial class InMemoryDataStore : IBookingStore
{
    private readonly Dictionary<Guid, Booking> _bookings = [];
    private readonly Lock _bookingsLock = new();

    public Booking? GetBookingById(Guid id)
    {
        lock (_bookingsLock)
            return _bookings.TryGetValue(id, out var b) ? b.Clone() : null;
    }

    public IReadOnlyList<Booking> GetPendingBookings()
    {
        lock (_bookingsLock)
            return _bookings.Values
                .Where(b => b.Status == BookingStatus.Pending)
                .Select(b => b.Clone())
                .ToList();
    }

    public void AddBooking(Booking booking)
    {
        lock (_bookingsLock)
            _bookings[booking.Id] = booking;
    }

    public void UpdateBooking(Booking booking)
    {
        lock (_bookingsLock)
            _bookings[booking.Id] = booking;
    }
}
