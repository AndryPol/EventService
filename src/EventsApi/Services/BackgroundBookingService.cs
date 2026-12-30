using EventsApi.DataAccess;
using EventsApi.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EventsApi.Services;

public class BackgroundBookingService : BackgroundService
{
    private static readonly TimeSpan DefaultProcessingDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BackgroundBookingService> _logger;
    private readonly TimeSpan _processingDelay;

    public BackgroundBookingService(
        IServiceScopeFactory scopeFactory,
        ILogger<BackgroundBookingService> logger)
        : this(scopeFactory, logger, DefaultProcessingDelay)
    {
    }

    public BackgroundBookingService(
        IServiceScopeFactory scopeFactory,
        ILogger<BackgroundBookingService> logger,
        TimeSpan processingDelay)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _processingDelay = processingDelay;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("BookingHostedService started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var pendingBookingIds = await GetPendingBookingIdsAsync(stoppingToken);

                if (pendingBookingIds.Count > 0)
                {
                    _logger.LogInformation(
                        "Processing {Count} pending bookings in parallel.", pendingBookingIds.Count);

                    var tasks = pendingBookingIds.Select(id => ProcessBookingAsync(id, stoppingToken));
                    await Task.WhenAll(tasks);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in BookingHostedService loop.");
            }

            try
            {
                await Task.Delay(PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("BookingHostedService stopped.");
    }

    private async Task<List<Guid>> GetPendingBookingIdsAsync(CancellationToken stoppingToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.Bookings
            .AsNoTracking()
            .Where(b => b.Status == BookingStatus.Pending)
            .Select(b => b.Id)
            .ToListAsync(stoppingToken);
    }

    private async Task ProcessBookingAsync(Guid bookingId, CancellationToken stoppingToken)
    {
        _logger.LogInformation("Processing booking {BookingId}...", bookingId);

        await Task.Delay(_processingDelay, stoppingToken);

        using var scope = _scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var booking = await context.Bookings.FirstOrDefaultAsync(b => b.Id == bookingId, stoppingToken);

        if (booking is null || booking.Status != BookingStatus.Pending)
            return;

        try
        {
            var ev = await context.Events.FirstOrDefaultAsync(e => e.Id == booking.EventId, stoppingToken);

            if (ev is null)
            {
                booking.Reject();
                await context.SaveChangesAsync(stoppingToken);

                _logger.LogWarning(
                    "Booking {BookingId} rejected: event {EventId} was not found.",
                    booking.Id, booking.EventId);
                return;
            }

            booking.Confirm();
            await context.SaveChangesAsync(stoppingToken);

            _logger.LogInformation(
                "Booking {BookingId} processed: {Status} at {ProcessedAt}",
                booking.Id, booking.Status, booking.ProcessedAt);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while processing booking {BookingId}.", booking.Id);

            if (booking.Status == BookingStatus.Pending)
            {
                booking.Reject();
                var ev = await context.Events.FirstOrDefaultAsync(e => e.Id == booking.EventId);
                ev?.ReleaseSeats();
                await context.SaveChangesAsync();
            }
        }
    }
}
