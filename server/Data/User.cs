using System.ComponentModel.DataAnnotations;

namespace Server.Data;

public class User
{
    [Key]
    public string Username { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public int Rating { get; set; } = 1500;

    public int Wins { get; set; } = 0;

    public int Losses { get; set; } = 0;

    public int Draws { get; set; } = 0;
}
