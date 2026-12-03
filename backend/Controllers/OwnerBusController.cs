using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartCommute.Server.Extensions;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Controllers;

// The signed-in bus owner's buses. Approved bus owners only (401 signed out, 403 any other account). The owner is
// always the signed-in user; another owner's bus answers 404, so its existence is not revealed either.
[Authorize(Policy = BusOwnerPolicies.Approved)]
[Route("api/bus-owner/buses")]
public class OwnerBusController(OwnerBusService buses) : ApiControllerBase
{
    // ?search=registration number · status · page · pageSize
    [HttpGet("")]
    public async Task<IActionResult> List([FromQuery] string? search, [FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 12)
    {
        status = string.IsNullOrWhiteSpace(status) || status.Equals("all", StringComparison.OrdinalIgnoreCase) ? null : status.Trim().ToUpperInvariant();
        if (status is not null && !OwnerBusStatus.All.Contains(status))
        {
            return BadRequestError("Unknown status.");
        }
        page = Math.Clamp(page, 1, 10_000);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var (items, total) = await buses.ListAsync(CurrentUserId, new OwnerBusFilter(search?.Length > 100 ? search[..100] : search, status, page, pageSize));
        return Ok(new
        {
            success = true, page, pageSize, total, totalPages = (int)Math.Ceiling(total / (double)pageSize),
            stats = await buses.StatsAsync(CurrentUserId),
            data = items.Select(OwnerBusViewModel.From),
        });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id)
    {
        var bus = await buses.GetAsync(CurrentUserId, id);
        return bus is null ? NotFoundError(OwnerBusService.NotFoundMessage) : Ok(new { success = true, data = OwnerBusViewModel.From(bus) });
    }

    [HttpPost("")]
    [RequestSizeLimit(40 * 1024 * 1024)]
    public async Task<IActionResult> Add(OwnerBusRequest request)
    {
        var result = await buses.AddAsync(CurrentUserId, request);
        return result.Succeeded
            ? Created201(new { success = true, message = result.Message, data = OwnerBusViewModel.From(result.Value!) })
            : Error(result.StatusCode, result.Message);
    }

    [HttpPut("{id:guid}")]
    [RequestSizeLimit(40 * 1024 * 1024)]
    public async Task<IActionResult> Update(Guid id, OwnerBusRequest request)
    {
        var result = await buses.UpdateAsync(CurrentUserId, id, request);
        return result.Succeeded
            ? Ok(new { success = true, message = result.Message, data = OwnerBusViewModel.From(result.Value!) })
            : Error(result.StatusCode, result.Message);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var result = await buses.DeleteAsync(CurrentUserId, id);
        return result.Succeeded ? Ok(new { success = true, message = result.Message }) : Error(result.StatusCode, result.Message);
    }

    [HttpGet("{id:guid}/image")]
    public async Task<IActionResult> Image(Guid id) => Private(await buses.ImageAsync(CurrentUserId, id), "Photo not found.");

    [HttpGet("{id:guid}/documents/{documentType}")]
    public async Task<IActionResult> Document(Guid id, string documentType) =>
        Private(await buses.DocumentAsync(CurrentUserId, id, documentType), "Document not found.");

    private IActionResult Private(StoredImage? stored, string missing)
    {
        if (stored is null)
        {
            return NotFoundError(missing);
        }
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(stored.Content, stored.ContentType);
    }
}
