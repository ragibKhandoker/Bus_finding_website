using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SmartCommute.Server.Extensions;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Controllers;

// Bus owner registration, for the owner. Registering is public (and rate limited); everything else needs a bus
// owner's sign-in and only ever reads the signed-in owner's own application. Nothing here changes a status.
[Route("api/bus-owner-registration")]
public class BusOwnerRegistrationController(BusOwnerService owners) : ApiControllerBase
{
    // What the form needs: organisation types, document types and the size limit.
    [HttpGet("options")]
    public IActionResult Options([FromServices] Microsoft.Extensions.Options.IOptions<DriverVerificationOptions> options) => Ok(new
    {
        success = true,
        organizationTypes = TransportOrganizationTypes.All,
        documentTypes = TransportOwnerDocumentTypes.All,
        alwaysRequiredDocuments = TransportOwnerDocumentTypes.AlwaysRequired,
        maxImageBytes = options.Value.MaxImageBytes,
    });

    // The whole application in one request. Creates a bus owner account with a PENDING organisation and signs it in.
    [AllowAnonymous]
    [EnableRateLimiting("owner-register")]
    [HttpPost("register")]
    [RequestSizeLimit(40 * 1024 * 1024)]
    public async Task<IActionResult> Register(BusOwnerRegistrationRequest request)
    {
        if (IsSignedIn)
        {
            return BadRequestError("Sign out before registering a new bus owner account.");
        }
        var result = await owners.RegisterAsync(request, new ClientInfo(HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString()));
        if (!result.Succeeded)
        {
            return Error(result.StatusCode, result.Message);
        }
        var (signedIn, owner) = result.Value!;
        return Created201(new
        {
            success = true,
            message = result.Message,
            token = signedIn.Token,
            expiresAt = signedIn.ExpiresAt,
            user = UserViewModel.From(signedIn.User),
            data = BusOwnerStatusViewModel.From(owner),
        });
    }

    // The application from a bus owner whose account was made with the basic sign-up form. Allowed once, while the
    // account has no application; it then waits for an administrator like any other.
    [Authorize(Roles = UserRoles.BusOwner)]
    [EnableRateLimiting("owner-register")]
    [HttpPost("complete")]
    [RequestSizeLimit(40 * 1024 * 1024)]
    public async Task<IActionResult> Complete(BusOwnerCompletionRequest request)
    {
        var result = await owners.CompleteAsync(CurrentUserId, request);
        return result.Succeeded
            ? Created201(new { success = true, message = result.Message, data = BusOwnerApplicationViewModel.From(result.Value!, forAdmin: false) })
            : Error(result.StatusCode, result.Message);
    }

    [Authorize(Roles = UserRoles.BusOwner)]
    [HttpGet("status")]
    public async Task<IActionResult> Status()
    {
        var owner = await owners.OwnerOfAsync(CurrentUserId);
        return Ok(new { success = true, data = owner is null ? BusOwnerStatusViewModel.NotRegistered : BusOwnerStatusViewModel.From(owner) });
    }

    // The owner's own application (NID masked).
    [Authorize(Roles = UserRoles.BusOwner)]
    [HttpGet("my-application")]
    public async Task<IActionResult> MyApplication()
    {
        var owner = await owners.OwnerOfAsync(CurrentUserId);
        return owner is null
            ? NotFoundError("No bus owner registration was found for this account.")
            : Ok(new { success = true, data = BusOwnerApplicationViewModel.From(owner, forAdmin: false) });
    }

    // One of the owner's own documents. There is no way to ask for another owner's.
    [Authorize(Roles = UserRoles.BusOwner)]
    [HttpGet("documents/{documentType}")]
    public async Task<IActionResult> MyDocument(string documentType)
    {
        var stored = await owners.DocumentAsync(CurrentUserId, documentType);
        if (stored is null)
        {
            return NotFoundError("Document not found.");
        }
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(stored.Content, stored.ContentType);
    }
}

// The bus owner area. Only owners whose organisation an admin approved get in; pending and rejected owners get 403
// (their status page tells them why). Future bus owner features belong behind the same policy.
[Authorize(Policy = BusOwnerPolicies.Approved)]
[Route("api/bus-owner")]
public class BusOwnerAreaController(BusOwnerService owners) : ApiControllerBase
{
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard()
    {
        var owner = await owners.OwnerOfAsync(CurrentUserId);
        return owner is null
            ? NotFoundError("No bus owner registration was found for this account.")
            : Ok(new { success = true, data = BusOwnerApplicationViewModel.From(owner, forAdmin: false) });
    }
}

// The admin's bus owner verification. Admins only. {userId} is the owner's user id. The NID is always masked;
// documents are streamed only from here and never cached by shared caches.
[Authorize(Roles = UserRoles.Admin)]
[Route("api/admin/bus-owners")]
public class AdminBusOwnerController(BusOwnerService owners) : ApiControllerBase
{
    // ?search=organisation, representative or email · status · page · pageSize
    [HttpGet("")]
    public async Task<IActionResult> List([FromQuery] string? search, [FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        status = string.IsNullOrWhiteSpace(status) || status.Equals("all", StringComparison.OrdinalIgnoreCase) ? null : status.Trim().ToUpperInvariant();
        if (status is not null && !TransportOwnerStatus.All.Contains(status))
        {
            return BadRequestError("Unknown status.");
        }
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var (items, total) = await owners.ListAsync(new BusOwnerFilter(search?.Length > 100 ? search[..100] : search, status, page, pageSize));
        return Ok(new
        {
            success = true, page, pageSize, total, totalPages = (int)Math.Ceiling(total / (double)pageSize),
            data = items.Select(BusOwnerRowViewModel.From),
        });
    }

    [HttpGet("statistics")]
    public async Task<IActionResult> Statistics() => Ok(new { success = true, data = await owners.StatsAsync() });

    [HttpGet("{userId:guid}")]
    public async Task<IActionResult> Details(Guid userId)
    {
        var owner = await owners.OwnerOfAsync(userId);
        return owner is null
            ? NotFoundError("Bus owner application not found.")
            : Ok(new { success = true, data = BusOwnerApplicationViewModel.From(owner, forAdmin: true) });
    }

    [HttpGet("{userId:guid}/documents/{documentType}")]
    public async Task<IActionResult> Document(Guid userId, string documentType)
    {
        var stored = await owners.DocumentAsync(userId, documentType);
        if (stored is null)
        {
            return NotFoundError("Document not found.");
        }
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.ContentDisposition = "inline";
        return File(stored.Content, stored.ContentType);
    }

    [HttpPut("{userId:guid}/approve")]
    public async Task<IActionResult> Approve(Guid userId) => Decision(await owners.ApproveAsync(CurrentUserId, userId));

    [HttpPut("{userId:guid}/reject")]
    public async Task<IActionResult> Reject(Guid userId, BusOwnerRejectRequest request) =>
        Decision(await owners.RejectAsync(CurrentUserId, userId, request.Reason));

    private IActionResult Decision(ServiceResult<TransportOwner> result) => result.Succeeded
        ? Ok(new { success = true, message = result.Message, data = BusOwnerApplicationViewModel.From(result.Value!, forAdmin: true) })
        : Error(result.StatusCode, result.Message);
}
