using EventsApi.DataAccess;
using EventsApi.Dto;
using EventsApi.Exceptions;
using EventsApi.Models;
using EventsApi.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EventServiceTests;

public class EventServiceTests : IDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private readonly IServiceScope _scope;
    private readonly IEventService _eventService;

    public EventServiceTests()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(dbName));
        services.AddScoped<IEventService, EventService>();
        _serviceProvider = services.BuildServiceProvider();
        _scope = _serviceProvider.CreateScope();
        _eventService = _scope.ServiceProvider.GetRequiredService<IEventService>();
    }

    public void Dispose()
    {
        _scope.Dispose();
        _serviceProvider.Dispose();
    }

    private static Event MakeEvent(string title, DateTime start, DateTime end, int totalSeats = 10)
    {
        var dto = new EventDto
        {
            Title = title,
            Description = "desc",
            StartAt = start,
            EndAt = end,
            TotalSeats = totalSeats
        };
        return new Event(dto);
    }

    [Fact]
    public async Task AddEvent_AssignsIdAndReturnsEvent()
    {
        var ev = MakeEvent("Test", new DateTime(2025, 6, 1, 10, 0, 0), new DateTime(2025, 6, 1, 12, 0, 0));

        var created = await _eventService.AddEventAsync(ev);

        Assert.NotNull(created);
        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.Equal("Test", created.Title);
    }

    [Fact]
    public async Task AddEvent_GeneratesUniqueIds()
    {
        var first = await _eventService.AddEventAsync(
            MakeEvent("A", new DateTime(2025, 6, 1, 10, 0, 0), new DateTime(2025, 6, 1, 12, 0, 0)));
        var second = await _eventService.AddEventAsync(
            MakeEvent("B", new DateTime(2025, 6, 2, 10, 0, 0), new DateTime(2025, 6, 2, 12, 0, 0)));

        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public async Task AddEvent_PersistsEventInDatabase()
    {
        var ev = MakeEvent("Test", new DateTime(2025, 6, 1, 10, 0, 0), new DateTime(2025, 6, 1, 12, 0, 0));

        var created = await _eventService.AddEventAsync(ev);
        var found = await _eventService.GetByIdAsync(created.Id);

        Assert.Equal(created.Id, found.Id);
        Assert.Equal("Test", found.Title);
    }

    [Fact]
    public async Task GetById_ReturnsEvent_WhenExists()
    {
        var created = await _eventService.AddEventAsync(
            MakeEvent("Test", new DateTime(2025, 6, 1, 10, 0, 0), new DateTime(2025, 6, 1, 12, 0, 0)));

        var found = await _eventService.GetByIdAsync(created.Id);

        Assert.NotNull(found);
        Assert.Equal(created.Id, found.Id);
        Assert.Equal("Test", found.Title);
    }

    [Fact]
    public async Task GetById_ThrowsNotFound_WhenMissing()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _eventService.GetByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task UpdateEvent_UpdatesFields_KeepsId()
    {
        var created = await _eventService.AddEventAsync(
            MakeEvent("Old", new DateTime(2025, 6, 1, 10, 0, 0), new DateTime(2025, 6, 1, 12, 0, 0)));

        var updated = MakeEvent("New", new DateTime(2025, 7, 1, 10, 0, 0), new DateTime(2025, 7, 1, 12, 0, 0));
        var result = await _eventService.UpdateEventAsync(created.Id, updated);

        Assert.NotNull(result);
        Assert.Equal(created.Id, result.Id);
        Assert.Equal("New", result.Title);
        Assert.Equal(new DateTime(2025, 7, 1, 10, 0, 0), result.StartAt);
    }

    [Fact]
    public async Task UpdateEvent_ThrowsNotFound_WhenMissing()
    {
        var updated = MakeEvent("New", new DateTime(2025, 6, 1, 10, 0, 0), new DateTime(2025, 6, 1, 12, 0, 0));

        await Assert.ThrowsAsync<NotFoundException>(
            () => _eventService.UpdateEventAsync(Guid.NewGuid(), updated));
    }

    [Fact]
    public async Task RemoveEvent_RemovesExisting()
    {
        var created = await _eventService.AddEventAsync(
            MakeEvent("Test", new DateTime(2025, 6, 1, 10, 0, 0), new DateTime(2025, 6, 1, 12, 0, 0)));

        await _eventService.RemoveEventAsync(created.Id);

        await Assert.ThrowsAsync<NotFoundException>(() => _eventService.GetByIdAsync(created.Id));
    }

    [Fact]
    public async Task RemoveEvent_ThrowsNotFound_WhenMissing()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _eventService.RemoveEventAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetEvents_NoFilters_ReturnsAllSortedByStartAt()
    {
        await _eventService.AddEventAsync(
            MakeEvent("B", new DateTime(2025, 6, 2, 10, 0, 0), new DateTime(2025, 6, 2, 12, 0, 0)));
        await _eventService.AddEventAsync(
            MakeEvent("A", new DateTime(2025, 6, 1, 10, 0, 0), new DateTime(2025, 6, 1, 12, 0, 0)));

        var result = await _eventService.GetEventsAsync(null, null, null, 1, 10);

        Assert.Equal(2, result.TotalCount);
        Assert.Equal("A", result.Items[0].Title);
        Assert.Equal("B", result.Items[1].Title);
    }

    [Fact]
    public async Task GetEvents_FiltersByTitle_CaseInsensitive()
    {
        await _eventService.AddEventAsync(
            MakeEvent("Conference", new DateTime(2025, 6, 1, 10, 0, 0), new DateTime(2025, 6, 1, 12, 0, 0)));
        await _eventService.AddEventAsync(
            MakeEvent("Meetup", new DateTime(2025, 6, 2, 10, 0, 0), new DateTime(2025, 6, 2, 12, 0, 0)));

        var result = await _eventService.GetEventsAsync("conf", null, null, 1, 10);

        Assert.Single(result.Items);
        Assert.Equal("Conference", result.Items[0].Title);
    }

    [Fact]
    public async Task GetEvents_FiltersByFrom()
    {
        await _eventService.AddEventAsync(
            MakeEvent("Early", new DateTime(2025, 5, 1, 10, 0, 0), new DateTime(2025, 5, 1, 12, 0, 0)));
        await _eventService.AddEventAsync(
            MakeEvent("Late", new DateTime(2025, 7, 1, 10, 0, 0), new DateTime(2025, 7, 1, 12, 0, 0)));

        var result = await _eventService.GetEventsAsync(null, new DateTime(2025, 6, 1), null, 1, 10);

        Assert.Single(result.Items);
        Assert.Equal("Late", result.Items[0].Title);
    }

    [Fact]
    public async Task GetEvents_FiltersByTo()
    {
        await _eventService.AddEventAsync(
            MakeEvent("Early", new DateTime(2025, 5, 1, 10, 0, 0), new DateTime(2025, 5, 1, 12, 0, 0)));
        await _eventService.AddEventAsync(
            MakeEvent("Late", new DateTime(2025, 7, 1, 10, 0, 0), new DateTime(2025, 7, 1, 12, 0, 0)));

        var result = await _eventService.GetEventsAsync(null, null, new DateTime(2025, 6, 1), 1, 10);

        Assert.Single(result.Items);
        Assert.Equal("Early", result.Items[0].Title);
    }

    [Fact]
    public async Task GetEvents_CombinedFilters_LogicalAnd()
    {
        await _eventService.AddEventAsync(
            MakeEvent("Conference", new DateTime(2025, 6, 1, 10, 0, 0), new DateTime(2025, 6, 1, 12, 0, 0)));
        await _eventService.AddEventAsync(
            MakeEvent("Conference Late", new DateTime(2025, 8, 1, 10, 0, 0), new DateTime(2025, 8, 1, 12, 0, 0)));
        await _eventService.AddEventAsync(
            MakeEvent("Meetup", new DateTime(2025, 6, 1, 10, 0, 0), new DateTime(2025, 6, 1, 12, 0, 0)));

        var result = await _eventService.GetEventsAsync(
            "conf", new DateTime(2025, 6, 1), new DateTime(2025, 7, 1), 1, 10);

        Assert.Single(result.Items);
        Assert.Equal("Conference", result.Items[0].Title);
    }

    [Fact]
    public async Task GetEvents_Paginates()
    {
        for (int i = 0; i < 5; i++)
            await _eventService.AddEventAsync(
                MakeEvent($"Event {i}", new DateTime(2025, 6, 1 + i, 10, 0, 0), new DateTime(2025, 6, 1 + i, 12, 0, 0)));

        var page1 = await _eventService.GetEventsAsync(null, null, null, 1, 2);
        var page2 = await _eventService.GetEventsAsync(null, null, null, 2, 2);

        Assert.Equal(5, page1.TotalCount);
        Assert.Equal(2, page1.Items.Count);
        Assert.Equal(2, page2.Items.Count);
    }

    [Fact]
    public async Task GetEvents_Pagination_LastPageHasRemainder()
    {
        for (int i = 0; i < 5; i++)
            await _eventService.AddEventAsync(
                MakeEvent($"Event {i}", new DateTime(2025, 6, 1 + i, 10, 0, 0), new DateTime(2025, 6, 1 + i, 12, 0, 0)));

        var page3 = await _eventService.GetEventsAsync(null, null, null, 3, 2);

        Assert.Equal(5, page3.TotalCount);
        Assert.Single(page3.Items);
    }

    [Fact]
    public async Task GetEvents_Throws_WhenPageInvalid()
    {
        await Assert.ThrowsAsync<AppValidationException>(
            () => _eventService.GetEventsAsync(null, null, null, 0, 10));
        await Assert.ThrowsAsync<AppValidationException>(
            () => _eventService.GetEventsAsync(null, null, null, 1, 0));
    }

    [Fact]
    public async Task GetEvents_Throws_WhenPageSizeExceedsMax()
    {
        await Assert.ThrowsAsync<AppValidationException>(
            () => _eventService.GetEventsAsync(null, null, null, 1, EventService.MaxPageSize + 1));
    }

    [Fact]
    public async Task GetEvents_HugePage_ReturnsEmptyPage_NoOverflow()
    {
        await _eventService.AddEventAsync(
            MakeEvent("A", new DateTime(2025, 6, 1, 10, 0, 0), new DateTime(2025, 6, 1, 12, 0, 0)));

        var result = await _eventService.GetEventsAsync(null, null, null, int.MaxValue, 10);

        Assert.Equal(1, result.TotalCount);
        Assert.Empty(result.Items);
        Assert.Equal(int.MaxValue, result.Page);
    }
}
