using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Vulcanova.Lantern.Notices;

namespace Vulcanova.Lantern.Pages;

public sealed class EditModel(NoticeStore store, TimeProvider time, TimeZoneInfo zone) : PageModel
{
    [FromRoute]
    public Guid? Id { get; set; }

    [BindProperty]
    public NoticeForm Form { get; set; } = new();

    public bool IsNew => Id == null;

    public IActionResult OnGet()
    {
        if (Id is not { } id)
        {
            return Page();
        }

        if (store.Find(id) is not { } notice)
        {
            return NotFound();
        }

        Form = NoticeForm.From(notice, zone);

        return Page();
    }

    public IActionResult OnPost()
    {
        var notice = Id is { } id ? store.Find(id) : new Notice { CreatedAt = time.GetUtcNow().UtcDateTime };

        if (notice == null)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        Form.ApplyTo(notice, zone);
        store.Save(notice);
        TempData["Message"] = "Zapisano.";

        return RedirectToPage("/Index");
    }

    public IActionResult OnPostPreview() =>
        NoticeMarkdown.IsTooNested(Form.Summary) || NoticeMarkdown.IsTooNested(Form.Details)
            ? BadRequest()
            : new JsonResult(new
            {
                Summary = NoticeMarkdown.ToHtmlIfFormatted(Form.Summary ?? ""),
                Details = NoticeMarkdown.ToHtml(Form.Details)
            });

    public IActionResult OnPostDelete()
    {
        if (Id is { } id)
        {
            store.Delete(id);
            TempData["Message"] = "Usunięto komunikat.";
        }

        return RedirectToPage("/Index");
    }
}
