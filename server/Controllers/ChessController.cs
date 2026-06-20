using Microsoft.AspNetCore.Mvc;

namespace Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ChessController : ControllerBase
{
    private readonly ILogger<ChessController> _logger;

    public ChessController(ILogger<ChessController> logger)
    {
        _logger = logger;
    }

    [HttpGet("stats")]
    public IActionResult GetStats()
    {
        return Ok(new
        {
            Status = "Online",
            Version = "1.0.0-beta",
            ActivePlayers = 1420,
            ActiveGames = 710,
            LobbyChallenges = new[]
            {
                new { Id = 1, Creator = "GrandmasterHikaru", Rating = 2850, TimeControl = "3+2", Type = "Blitz" },
                new { Id = 2, Creator = "MagnusC", Rating = 2880, TimeControl = "1+0", Type = "Bullet" },
                new { Id = 3, Creator = "LevyRozman", Rating = 2400, TimeControl = "10+0", Type = "Rapid" }
            },
            ServerTime = DateTime.UtcNow
        });
    }
}
