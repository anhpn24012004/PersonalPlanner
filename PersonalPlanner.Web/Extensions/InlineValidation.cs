using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using PersonalPlanner.Application.Models;

namespace PersonalPlanner.Web.Extensions;

public sealed record FormErrors(string Scope, Dictionary<string, string[]> Fields)
{
    internal const string TempKey = "InlineFormErrors";
}

public static class InlineValidation
{
    public static void AddError(this ModelStateDictionary state, PlannerException exception, string prefix = "")
    {
        var key = exception.Field is { Length: > 0 } field ? prefix + field : "";
        state.AddModelError(key, exception.Message);
    }

    public static void KeepFormErrors(this Controller controller, string scope)
    {
        var fields = controller.ModelState.Where(x => x.Value?.Errors.Count > 0).Take(20)
            .ToDictionary(x => x.Key, x => x.Value!.Errors.Select(Message).Distinct().Take(2).ToArray(), StringComparer.OrdinalIgnoreCase);
        if (fields.Count > 0)
            controller.TempData[FormErrors.TempKey] = JsonSerializer.Serialize(new FormErrors(scope, fields));
    }

    internal static string Message(ModelError error) => string.IsNullOrWhiteSpace(error.ErrorMessage)
        ? "Giá trị không hợp lệ." : error.ErrorMessage.Length > 350 ? error.ErrorMessage[..350] : error.ErrorMessage;
}

[HtmlTargetElement("form")]
public sealed class InlineValidationFormTagHelper : TagHelper
{
    internal static readonly object FormKey = new();

    [HtmlAttributeName("validation-scope")]
    public string? Scope { get; set; }

    [ViewContext, HtmlAttributeNotBound]
    public ViewContext View { get; set; } = null!;

    public override void Init(TagHelperContext context)
    {
        context.Items[FormKey] = new FieldErrors(View.ViewData.ModelState, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        if (Scope == null || View.TempData[FormErrors.TempKey] is not string json) return;
        var errors = JsonSerializer.Deserialize<FormErrors>(json);
        if (errors?.Scope == Scope)
        {
            var state = new ModelStateDictionary();
            foreach (var (field, messages) in errors.Fields)
                foreach (var message in messages) state.AddModelError(field, message);
            context.Items[FormKey] = new FieldErrors(state, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        }
    }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var state = ((FieldErrors)context.Items[FormKey]).State;
        var modelErrors = Scope == null ? null : state.GetValueOrDefault("")?.Errors;
        if (modelErrors is not { Count: > 0 } || ReferenceEquals(state, View.ViewData.ModelState)) return;
        var notice = new TagBuilder("p");
        notice.AddCssClass("validation-summary");
        notice.Attributes["role"] = "alert";
        notice.InnerHtml.Append(string.Join(" ", modelErrors.Select(InlineValidation.Message)));
        output.PreContent.AppendHtml(notice);
    }

    internal sealed record FieldErrors(ModelStateDictionary State, HashSet<string> Rendered);
}

[HtmlTargetElement("input"), HtmlTargetElement("textarea"), HtmlTargetElement("select")]
public sealed class InlineValidationFieldTagHelper : TagHelper
{
    public override int Order => 1000;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var type = output.Attributes["type"]?.Value?.ToString()?.ToLowerInvariant();
        var name = output.Attributes["name"]?.Value?.ToString();
        if (type is "hidden" or "submit" or "reset" or "button" || output.Attributes.ContainsName("data-validation-group") || string.IsNullOrEmpty(name) ||
            !context.Items.TryGetValue(InlineValidationFormTagHelper.FormKey, out var item) ||
            item is not InlineValidationFormTagHelper.FieldErrors fieldErrors ||
            !fieldErrors.State.TryGetValue(name, out var entry) || entry.Errors.Count == 0 ||
            !fieldErrors.Rendered.Add(name)) return;

        var id = "validation-" + Guid.NewGuid().ToString("N");
        var message = new TagBuilder("span");
        message.AddCssClass("field-validation-error");
        message.Attributes["id"] = id;
        message.Attributes["data-inline-validation"] = "";
        message.Attributes["role"] = "alert";
        message.InnerHtml.Append(string.Join(" ", entry.Errors.Select(InlineValidation.Message).Distinct()));
        var description = output.Attributes["aria-describedby"]?.Value?.ToString();
        output.Attributes.SetAttribute("aria-describedby", string.IsNullOrEmpty(description) ? id : description + " " + id);
        output.Attributes.SetAttribute("aria-invalid", "true");
        output.PostElement.AppendHtml(message);
    }
}
