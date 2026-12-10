using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Controllers;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.ApiControllers;

public sealed record StatusInput([EnumDataType(typeof(TaskState))] TaskState Status);
public sealed record CheckInput(bool Done);
public sealed record CheckText([Required, StringLength(500)] string Text);
public sealed record CopyInput(int? Id, DateOnly Source, DateOnly Target, bool AcceptConflict);

[ApiController, Authorize(Policy = "Api"), Route("api/schedules")]
public sealed class ScheduleApiController(PlannerSchedules planner, CurrentUser me, AiSchedules ai) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(DateOnly? date, int page, int? category, TaskState? status, Priority? priority, string? q, CancellationToken ct)
    {
        var zone = await me.ZoneAsync();
        var day = PlannerTime.Day(date ?? PlannerTime.Today(zone), zone);
        var rows = await planner.RangeAsync(me.Id, day.Start, day.End, ct);
        return Ok(rows.Where(x => (category is null || x.CategoryId == category)
            && (priority is null || x.Priority == priority) && (status is null || x.StatusAt(DateTime.UtcNow) == status)
            && (string.IsNullOrWhiteSpace(q) || x.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase)))
            .Skip((Math.Clamp(page, 1, 1000) - 1) * 50).Take(50).Select(Card));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Read(int id, CancellationToken ct)
    {
        var row = await planner.FindAsync(me.Id, id, ct);
        return row is null ? NotFound() : Ok(new { id, data = ScheduleController.ToInput(row, await me.ZoneAsync()), row.Progress });
    }

    [HttpPost]
    public async Task<IActionResult> Create(ScheduleInput input, CancellationToken ct)
    {
        var id = await planner.SaveAsync(me.Id, await me.ZoneAsync(), 0, input, ct);
        return CreatedAtAction(nameof(Read), new { id }, new { id });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, ScheduleInput input, CancellationToken ct)
    {
        await planner.SaveAsync(me.Id, await me.ZoneAsync(), id, input, ct);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await planner.DeleteAsync(me.Id, id, ct);
        return NoContent();
    }

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> Status(int id, StatusInput data, CancellationToken ct)
    {
        await planner.StatusAsync(me.Id, await me.ZoneAsync(), id, data.Status, ct);
        return NoContent();
    }

    [HttpPost("copy")]
    public Task<int> Copy(CopyInput data, CancellationToken ct) => CopyAsync(data, ct);
    private async Task<int> CopyAsync(CopyInput data, CancellationToken ct) =>
        await planner.CopyAsync(me.Id, await me.ZoneAsync(), data.Id, data.Source, data.Target, data.AcceptConflict, ct);

    [HttpPost("import")]
    public Task<DraftPreview> Import(System.Text.Json.JsonElement doc, CancellationToken ct) => ai.ImportAsync(me.Id, doc.GetRawText(), ct);

    [HttpGet("export")]
    public async Task<AiDocument> Export(DateOnly date, CancellationToken ct) => await ai.ExportAsync(me.Id, date, await me.ZoneAsync(), ct);

    [HttpGet("{id:int}/checklists")]
    public async Task<IActionResult> Checks(int id, CancellationToken ct)
    {
        var row = await planner.FindAsync(me.Id, id, ct);
        return row is null ? NotFound() : Ok(row.Checklist.Select(x => new { x.Id, x.Text, x.IsDone, x.ParentId, x.Kind, x.PlannedMinutes }));
    }

    [HttpPost("{id:int}/checklists")]
    public async Task<IActionResult> AddCheck(int id, CheckText data, CancellationToken ct)
    {
        var check = await planner.AddCheckAsync(me.Id, id, data.Text, ct);
        return CreatedAtAction(nameof(Checks), new { id }, new { id = check });
    }

    [HttpPatch("/api/checklists/{id:int}")]
    public Task<CheckResult> Check(int id, CheckInput data, CancellationToken ct) => planner.CheckAsync(me.Id, id, data.Done, ct);

    [HttpDelete("/api/checklists/{id:int}")]
    public async Task<IActionResult> DeleteCheck(int id, CancellationToken ct)
    {
        await planner.DeleteCheckAsync(me.Id, id, ct);
        return NoContent();
    }

    private static object Card(ScheduleItem x) => new { x.Id, x.Title, x.CategoryId, Category = x.Category.Name,
        StartAt = PlannerTime.IsoUtc(x.StartsAt), EndAt = PlannerTime.IsoUtc(x.EndsAt), x.PlannedMinutes,
        x.ActualMinutes, Status = x.StatusAt(DateTime.UtcNow).ToString(), Priority = x.Priority.ToString(), Color = x.DisplayColor };
}
