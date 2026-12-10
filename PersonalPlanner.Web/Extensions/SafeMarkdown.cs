using System.Globalization;
using Markdig;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.AspNetCore.Html;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;

namespace PersonalPlanner.Web.Extensions;

public static class SafeMarkdown
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().DisableHtml().UsePipeTables().Build();

    public static IHtmlContent Render(string markdown)
    {
        var document = Markdown.Parse(markdown, Pipeline);
        foreach (var link in document.Descendants<LinkInline>())
        {
            link.IsImage = false;
            if (!AiDocuments.IsWebUrl(link.Url ?? "")) link.Url = "#";
        }
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var renderer = new HtmlRenderer(writer);
        Pipeline.Setup(renderer);
        renderer.Render(document);
        writer.Flush();
        return new HtmlString(writer.ToString());
    }
}

public static class DisplayNames
{
    public const string Due = "Đến giờ thực hiện";

    public static IReadOnlyDictionary<TaskState, string> Status { get; } = new Dictionary<TaskState, string>
    {
        [TaskState.Pending] = "Chưa bắt đầu", [TaskState.Active] = "Đang làm", [TaskState.Paused] = "Tạm dừng",
        [TaskState.Completed] = "Hoàn thành", [TaskState.Overdue] = "Quá hạn", [TaskState.Skipped] = "Bỏ qua", [TaskState.Deferred] = "Đã hoãn"
    };
    public static IReadOnlyDictionary<Priority, string> Priorities { get; } = new Dictionary<Priority, string>
    {
        [Priority.Low] = "Thấp", [Priority.Normal] = "Bình thường", [Priority.High] = "Cao", [Priority.Critical] = "Khẩn cấp"
    };
}
