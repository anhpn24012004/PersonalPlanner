using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("study")]
public sealed class StudyController(CurrentUser me, StudyContent study, PlannerSchedules planner) : Controller
{
    [HttpGet("topic/{item:int}/{id:int?}")]
    public async Task<IActionResult> Topic(int item, int id, CancellationToken ct)
    {
        var schedule = await planner.FindAsync(me.Id, item, ct);
        if (schedule is null || schedule.Category.Kind != CategoryKind.Study) return NotFound();
        var row = schedule.Checklist.SingleOrDefault(x => x.Id == id && x.Kind == ChecklistKind.Topic);
        if (id != 0 && row is null) return NotFound();
        ViewBag.Item = item;
        ViewBag.Id = id;
        return View(row is null ? new StudyInput() : new StudyInput
        {
            Title = row.Text, Minutes = row.PlannedMinutes ?? 1, Theory = row.Theory, Example = row.Example,
            CodeLanguage = row.CodeLanguage, Code = row.Code,
            Exercises = string.Join("\n", schedule.Checklist.Where(x => x.ParentId == row.Id && x.Kind == ChecklistKind.Exercise).Select(x => x.Text)),
            Checklist = string.Join("\n", schedule.Checklist.Where(x => x.ParentId == row.Id && x.Kind == ChecklistKind.Knowledge).Select(x => x.Text))
        });
    }

    [HttpPost("topic/{item:int}/{id:int?}")]
    public async Task<IActionResult> Topic(int item, int id, StudyInput input, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await study.SaveTopicAsync(me.Id, item, id, input, ct);
                TempData["Notice"] = "Đã lưu nội dung ca học.";
                return RedirectToAction("Details", "Schedule", new { id = item });
            }
            catch (PlannerException ex) when (ex.Status != 404) { ModelState.AddModelError("", ex.Message); }
        }
        ViewBag.Item = item;
        ViewBag.Id = id;
        return View(input);
    }

    [HttpPost("topic/{item:int}/{id:int}/delete")]
    public async Task<IActionResult> DeleteTopic(int item, int id, CancellationToken ct)
    {
        var row = await planner.FindAsync(me.Id, item, ct);
        if (row is null || row.Checklist.All(x => x.Id != id || x.Kind != ChecklistKind.Topic)) return NotFound();
        await planner.DeleteCheckAsync(me.Id, id, ct);
        TempData["Notice"] = "Đã xóa chủ đề.";
        return RedirectToAction("Details", "Schedule", new { id = item });
    }

    [HttpGet("attachments/{id:int}")]
    public async Task<IActionResult> Download(int id, CancellationToken ct)
    {
        var row = await study.AttachmentAsync(me.Id, id, ct);
        Response.Headers.CacheControl = "private, no-store";
        return File(row.Content, row.ContentType, row.FileName);
    }

    [HttpPost("attachments/{item:int}"), RequestSizeLimit(2_120_000), RequestFormLimits(MultipartBodyLengthLimit = 2_120_000)]
    public async Task<IActionResult> Upload(int item, IFormFile? file, CancellationToken ct)
    {
        try
        {
            if (file is null || file.Length is <= 0 or > 2_097_152) throw new PlannerException("Chọn tệp tối đa 2 MB.");
            using var stream = new MemoryStream();
            await file.CopyToAsync(stream, ct);
            await study.SaveAttachmentAsync(me.Id, item, file.FileName, stream.ToArray(), ct);
            TempData["Notice"] = "Đã lưu tệp đính kèm.";
        }
        catch (PlannerException ex) when (ex.Status != 404) { TempData["Error"] = ex.Message; }
        return RedirectToAction("Details", "Schedule", new { id = item });
    }

    [HttpPost("attachments/{id:int}/delete")]
    public async Task<IActionResult> DeleteAttachment(int id, CancellationToken ct) =>
        RedirectToAction("Details", "Schedule", new { id = await study.DeleteAttachmentAsync(me.Id, id, ct) });
}
