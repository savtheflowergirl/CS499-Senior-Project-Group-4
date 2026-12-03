using System.ComponentModel.DataAnnotations;

namespace HorizonLunaris.Web.Models;

public class FirstTimeSetupViewModel
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = "";

    [Required]
    [MinLength(6)]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [DataType(DataType.Password)]
    public string? ConfirmPassword { get; set; }
}