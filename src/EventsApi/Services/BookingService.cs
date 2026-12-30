using EventsApi.DataAccess;
using EventsApi.Dto;
using EventsApi.Exceptions;
using EventsApi.Models;
using Microsoft.EntityFrameworkCore;

namespace EventsApi.Services;

public class BookingService : IBookingService
{
    private static readonly SemaphoreSlim BookingSemaphore = new(1, 1);

    private readonly AppDbContext _context;

    public BookingService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<BookingDto> CreateBookingAsync(Guid eventId, CancellationToken ct = default)
    {
        await BookingSemaphore.WaitAsync(ct);
        try
        {
            var ev = await _context.Events.FirstOrDefaultAsync(e => e.Id == eventId, ct)
                ?? throw new NotFoundException($"Event with id {eventId} was not found.");

            if (!ev.TryReserveSeats())
                throw new NoAvailableSeatsException("No available seats for this event");

            var booking = Booking.CreatePending(eventId);
            _context.Bookings.Add(booking);
            await _context.SaveChangesAsync(ct);
            return new BookingDto(booking);
        }
        finally
        {
            BookingSemaphore.Release();
        }
    }

    public async Task<BookingDto> GetBookingByIdAsync(Guid bookingId, CancellationToken ct = default)
    {
        var booking = await _context.Bookings
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == bookingId, ct)
            ?? throw new NotFoundException($"Booking with id {bookingId} was not found.");

        return new BookingDto(booking);
    }
}
