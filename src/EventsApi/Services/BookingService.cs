using EventsApi.DataAccess;
using EventsApi.Dto;
using EventsApi.Exceptions;
using EventsApi.Models;

namespace EventsApi.Services;

public class BookingService : IBookingService
{
    private readonly IEventStore _events;
    private readonly IBookingStore _bookings;
    private readonly object _bookingLock = new();

    public BookingService(IEventStore events, IBookingStore bookings)
    {
        _events = events;
        _bookings = bookings;
    }

    public Task<BookingDto> CreateBookingAsync(Guid eventId, CancellationToken ct = default)
    {
        lock (_bookingLock)
        {
            var updated = _events.UpdateEvent(eventId, existing =>
            {
                if (!existing.TryReserveSeats())
                    throw new NoAvailableSeatsException("No available seats for this event");
            });

            if (updated is null)
                throw new NotFoundException($"Event with id {eventId} was not found.");

            var booking = Booking.CreatePending(eventId);
            _bookings.AddBooking(booking);
            return Task.FromResult(new BookingDto(booking));
        }
    }

    public Task<BookingDto> GetBookingByIdAsync(Guid bookingId, CancellationToken ct = default)
    {
        var booking = _bookings.GetBookingById(bookingId)
            ?? throw new NotFoundException($"Booking with id {bookingId} was not found.");
        return Task.FromResult(new BookingDto(booking));
    }
}
