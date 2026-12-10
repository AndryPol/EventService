using EventsApi.Models;

namespace EventsApi.DataAccess;

public interface IBookingStore
{
    Booking? GetBookingById(Guid id);
    IReadOnlyList<Booking> GetPendingBookings();
    void AddBooking(Booking booking);
    void UpdateBooking(Booking booking);
}
