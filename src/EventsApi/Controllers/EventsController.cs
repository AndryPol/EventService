using EventsApi.Dto;
using EventsApi.Models;
using EventsApi.Services;
using Microsoft.AspNetCore.Mvc;


namespace EventsApi.Controllers;

[Route("events")]
[ApiController]
public class EventsController : ControllerBase
{
    private readonly IEventService _eventService;

    public EventsController(IEventService eventService)
    {
        _eventService = eventService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PaginatedResult<EventDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<PaginatedResult<EventDto>> GetEvents(
    [FromQuery] string? title,
    [FromQuery] DateTime? from,
    [FromQuery] DateTime? to,
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 10)
    {

        var result = _eventService.GetEvents(title, from, to, page, pageSize);

        var response = new PaginatedResult<EventDto>
        {
            TotalCount = result.TotalCount,
            Items = result.Items.Select(e => new EventDto(e)).ToList(),
            Page = result.Page,
            PageSize = result.PageSize
        };

        return Ok(response);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(EventDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<EventDto> GetEventById(Guid id)
    {
        var ev = _eventService.GetById(id);
        return Ok(new EventDto(ev));
    }

    [HttpPost]
    [ProducesResponseType(typeof(EventDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<EventDto> CreateEvent([FromBody] EventDto dto)
    {
        var created = _eventService.AddEvent(new Event(dto));
        var response = new EventDto(created);
        return CreatedAtAction(nameof(GetEventById), new { id = response.Id }, response);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(EventDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<EventDto> UpdateEvent(Guid id, [FromBody] EventDto dto)
    {
        var updated = _eventService.UpdateEvent(id, new Event(dto));

        return Ok(new EventDto(updated));
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult DeleteEvent(Guid id)
    {
        _eventService.RemoveEvent(id);
        return NoContent();
    }
}
