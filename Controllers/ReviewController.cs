using Microsoft.AspNetCore.Mvc;
using TXTextControl.Blazor.ContractReview.Services;

namespace TXTextControl.Blazor.ContractReview.Controllers;

[ApiController, Route("api/review")]
public sealed class ReviewController(ReviewStore store) : ControllerBase
{
    [HttpGet("download/{kind}")]
    public IActionResult Download(string kind)
    {
        if (kind is not ("review" or "final" or "pdf")) return NotFound();
        try { return File(store.Download(kind), kind == "pdf" ? "application/pdf" : "application/vnd.openxmlformats-officedocument.wordprocessingml.document", kind == "pdf" ? "contract-final.pdf" : "contract-" + kind + ".docx"); }
        catch (FileNotFoundException) { return NotFound(); }
    }
}
