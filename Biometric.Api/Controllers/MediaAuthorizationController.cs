
using BiometricSystem.Biometric.Api.Services;
using BiometricSystem.Biometric.Application.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Net;
using static BiometricSystem.Biometric.Application.DTOs.LiveScreenDto;

namespace BiometricSystem.Biometric.Api.Controllers;

[ApiController]
[Route("api/live-screen/media-auth")]
public sealed class MediaAuthorizationController : ControllerBase
{
    private readonly MediaAuthorizationService _authorization;

    public MediaAuthorizationController(
        MediaAuthorizationService authorization)
    {
        _authorization = authorization;
    }

    [AllowAnonymous]
    [HttpPost]
    public IActionResult AuthorizeMedia(
        [FromBody] MediaAuthorizationRequestDto request)
    {
        var remoteAddress = HttpContext.Connection.RemoteIpAddress;

        if (remoteAddress?.IsIPv4MappedToIPv6 == true)
        {
            remoteAddress = remoteAddress.MapToIPv4();
        }

        if (remoteAddress == null || !IPAddress.IsLoopback(remoteAddress))
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        var expiresAtUtc =
            _authorization.Authorize(request);

        if (expiresAtUtc == null)
        {
            return Unauthorized();
        }

        return Ok(new
        {
            expireAt = expiresAtUtc.Value
        });
    }
}
