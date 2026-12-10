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
    private const int MaxAttachmentRequestBytes = StudyContent.MaxAttachmentBytes * StudyContent.MaxAttachments + 256 * 1024;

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
            catch (PlannerException ex) when (ex.Status != 404) { ModelState.AddError(ex); }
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
    public async Task<IActionResult> Download(int id, bool view, CancellationToken ct)
    {
        var row = await study.AttachmentAsync(me.Id, id, ct);
        Response.Headers.CacheControl = "private, no-store";
        if (view && row.ContentType is "image/jpeg" or "image/png" or "image/webp")
            return File(row.Content, row.ContentType);
        return File(row.Content, row.ContentType, row.FileName);
    }

    [HttpPost("attachments/{item:int}"), RequestSizeLimit(MaxAttachmentRequestBytes),
        RequestFormLimits(MultipartBodyLengthLimit = MaxAttachmentRequestBytes)]
    public async Task<IActionResult> Upload(int item, [FromForm(Name = "file")] List<IFormFile>? files, CancellationToken ct)
    {
        var json = Request.GetTypedHeaders().Accept?.Any(x => x.Quality is not <= 0 &&
            string.Equals(x.MediaType.Value, "application/json", StringComparison.OrdinalIgnoreCase)) == true;
        try
        {
            if (!ModelState.IsValid)
                throw new PlannerException("Không đọc được các tệp đã chọn. Hãy kiểm tra định dạng và dung lượng.");
            if (files is not { Count: > 0 }) throw new PlannerException("Chọn ảnh hoặc tệp để đính kèm.");
            if (files.Count > StudyContent.MaxAttachments)
                throw new PlannerException($"Mỗi công việc chứa tối đa {StudyContent.MaxAttachments} tệp.");
            if (files.Any(file => file.Length is <= 0 or > StudyContent.MaxAttachmentBytes))
                throw new PlannerException("Mỗi tệp cần có nội dung và dung lượng tối đa 2 MB.");

            var uploads = new List<AttachmentUpload>(files.Count);
            foreach (var file in files)
            {
                var content = new byte[(int)file.Length];
                await using var stream = file.OpenReadStream();
                await stream.ReadExactlyAsync(content, ct);
                uploads.Add(new(file.FileName, content));
            }
            await study.SaveAttachmentsAsync(me.Id, item, uploads, ct);
            if (json) return NoContent();
            TempData["Notice"] = $"Đã lưu {uploads.Count} tệp đính kèm.";
        }
        catch (PlannerException ex) when (ex.Status != 404)
        {
            if (json) return Problem(detail: ex.Message, statusCode: ex.Status);
            ModelState.AddModelError("file", ex.Message);
            this.KeepFormErrors("attachment");
        }
        return RedirectToAction("Details", "Schedule", new { id = item }, "attachments");
    }

    [HttpPost("attachments/{id:int}/delete")]
    public async Task<IActionResult> DeleteAttachment(int id, CancellationToken ct) =>
        RedirectToAction("Details", "Schedule", new { id = await study.DeleteAttachmentAsync(me.Id, id, ct) });
}
