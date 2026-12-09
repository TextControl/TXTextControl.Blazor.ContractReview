using System.Security.Claims;
using System.Text.Json;
using TXTextControl;

namespace TXTextControl.Blazor.ContractReview.Services;

public record ReviewSnapshot(string Stage, int Version);

public sealed class ReviewStore(IWebHostEnvironment environment)
{
    readonly object gate = new();
    string DirectoryPath => Path.Combine(environment.ContentRootPath, "App_Data");
    string FilePath(string name) => Path.Combine(DirectoryPath, name);
    ReviewSnapshot ReadState() => File.Exists(FilePath("state.json"))
        ? JsonSerializer.Deserialize<ReviewSnapshot>(File.ReadAllText(FilePath("state.json")))!
        : new("Review", 0);

    void WriteState(ReviewSnapshot state)
    {
        Directory.CreateDirectory(DirectoryPath);
        File.WriteAllText(FilePath("state.json"), JsonSerializer.Serialize(state));
    }

    public ReviewSnapshot Snapshot() { lock (gate) return ReadState(); }

    public byte[] CurrentDocument()
    {
        lock (gate)
        {
            var stage = ReadState().Stage;
            return File.ReadAllBytes(stage == "Final" ? FilePath("final.docx") : stage == "Awaiting approval" ? FilePath("review.docx") : Path.Combine(environment.ContentRootPath, "Documents", "contract.docx"));
        }
    }

    public ReviewSnapshot Submit(ClaimsPrincipal user, byte[] document, int expectedVersion)
    {
        if (!user.IsInRole("reviewer")) throw new UnauthorizedAccessException("Reviewer permission required.");
        if (document.Length is 0 or > 10_000_000) throw new InvalidOperationException("Invalid review document size.");
        lock (gate)
        {
            var state = ReadState();
            if (state.Stage != "Review" || state.Version != expectedVersion) throw new InvalidOperationException("The review stage has changed. Reload the page.");
            var normalized = DocumentEngine.Convert(document, BinaryStreamType.WordprocessingML);
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllBytes(FilePath("review.docx"), normalized);
            var next = new ReviewSnapshot("Awaiting approval", state.Version + 1);
            WriteState(next);
            return next;
        }
    }

    public ReviewSnapshot Finalize(ClaimsPrincipal user, int expectedVersion, bool accept)
    {
        if (!user.IsInRole("approver")) throw new UnauthorizedAccessException("Approver permission required.");
        lock (gate)
        {
            var state = ReadState();
            if (state.Stage != "Awaiting approval" || state.Version != expectedVersion) throw new InvalidOperationException("The review stage has changed. Reload the page.");
            using var tx = new ServerTextControl();
            tx.Create();
            tx.Load(FilePath("review.docx"), StreamType.WordprocessingML);
            foreach (IFormattedText part in tx.TextParts)
            {
                while (part.TrackedChanges.Count > 0)
                    if (!part.TrackedChanges.Remove(part.TrackedChanges.Cast<TrackedChange>().First(), accept)) throw new InvalidOperationException("A revision could not be resolved.");
                while (part.Comments.Count > 0)
                    if (!part.Comments.Remove(part.Comments.Cast<CommentedText>().First())) throw new InvalidOperationException("A comment could not be removed.");
            }
            tx.Save(FilePath("final.docx"), StreamType.WordprocessingML);
            tx.Save(FilePath("final.pdf"), StreamType.AdobePDF);
            var next = new ReviewSnapshot("Final", state.Version + 1);
            File.AppendAllText(FilePath("audit.log"), $"{DateTimeOffset.UtcNow:O}\t{user.Identity!.Name}\t{(accept ? "Accepted" : "Rejected")} all\tversion {state.Version}\n");
            WriteState(next);
            return next;
        }
    }

    public byte[] Download(string kind)
    {
        lock (gate)
        {
            if (kind == "review" && File.Exists(FilePath("review.docx"))) return File.ReadAllBytes(FilePath("review.docx"));
            if (ReadState().Stage != "Final") throw new FileNotFoundException();
            return File.ReadAllBytes(FilePath(kind == "pdf" ? "final.pdf" : "final.docx"));
        }
    }
}
