namespace PersonalPlanner.Domain.Entities;

public sealed class Attachment
{
    public int Id { get; set; }
    public int ScheduleItemId { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public byte[] Content { get; set; } = [];
}

public sealed class CategoryPreset
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#A0A0A0";
    public string Icon { get; set; } = "•";
    public CategoryKind Kind { get; set; }
}
