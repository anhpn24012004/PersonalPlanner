using System.ComponentModel.DataAnnotations;

namespace PersonalPlanner.Application.Models;

public sealed class StudyInput
{
    [Required, StringLength(500)] public string Title { get; set; } = "";
    [Range(1, 1440)] public int Minutes { get; set; } = 15;
    [StringLength(12000)] public string? Theory { get; set; }
    [StringLength(6000)] public string? Example { get; set; }
    [StringLength(24)] public string? CodeLanguage { get; set; }
    [StringLength(12000)] public string? Code { get; set; }
    [StringLength(4000)] public string? Exercises { get; set; }
    [StringLength(4000)] public string? Checklist { get; set; }
}
