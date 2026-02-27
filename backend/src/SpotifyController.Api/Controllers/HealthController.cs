using Microsoft.AspNetCore.Mvc;

namespace SpotifyController.Api.Controllers;

/// <summary>
/// Health check endpoint for verifying the API is running.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class HealthController : ControllerBase
{
    /// <summary>
    /// Returns a simple health status indicating the API is operational.
    /// </summary>
    /// <returns>A JSON object with status "ok".</returns>
    [HttpGet]
    public IActionResult GetHealth()
    {
        return Ok(new { Status = "ok" });
    }
}
