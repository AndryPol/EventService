using EventsApi.Dto;

namespace EventsApi.Services;

public interface IBookingService
{
    Task<BookingDto> CreateBookingAsync(Guid eventId, CancellationToken ct = default);
    Task<BookingDto> GetBookingByIdAsync(Guid bookingId, CancellationToken ct = default);
}
