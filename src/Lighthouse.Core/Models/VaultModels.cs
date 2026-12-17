namespace Lighthouse.Core.Models;

public enum ParaCategory
{
    Inbox,
    Projects,
    Areas,
    Resources,
    Archives,
    Lists
}

public enum GtdListKind
{
    Inbox,
    NextAction,
    WaitingFor,
    SomedayMaybe,
    Calendar,
    ProjectTask,
    AreaRitual
}

public enum LinkKind
{
    Web,
    Email,
    File,
    Note
}

public sealed class AppSettings
{
    public List<VaultEntry> Vaults { get; set; } = new();
    public string? ActiveVaultId { get; set; }
    public double? NoteDialogWidth { get; set; }
    public double? NoteDialogHeight { get; set; }
    public string Theme { get; set; } = "Light";
    public List<string> DisabledPluginIds { get; set; } = new();
}

public sealed class VaultEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Work";
    public string RootPath { get; set; } = string.Empty;
    public string AccentHex { get; set; } = "#4F46E5";
}

public sealed class VaultConfig
{
    public string Name { get; set; } = "Default";
    public List<string> Contexts { get; set; } = new()
    {
        "@computer",
        "@work",
        "@phone",
        "@meeting",
        "@home",
        "@errands"
    };
    public DateOnly? LastWeeklyReview { get; set; }
}

public sealed class LinkRef
{
    public string Label { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
    public LinkKind Kind { get; set; } = LinkKind.Web;
}

public sealed class GtdTask
{
    public string Id => $"{FilePath}:{LineIndex}";
    public string FilePath { get; set; } = string.Empty;
    public int LineIndex { get; set; }
    public string RawLine { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Details { get; set; }
    public int DetailsLineCount { get; set; }
    public bool IsCompleted { get; set; }
    public string SectionHeading { get; set; } = string.Empty;
    public GtdListKind ListKind { get; set; } = GtdListKind.NextAction;
    public string? Context { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateOnly? DeferDate { get; set; }
    public DateOnly? CreatedDate { get; set; }
    public DateOnly? DoneDate { get; set; }
    public string? WaitingFor { get; set; }
    public DateOnly? RequestedDate { get; set; }
    public string? TimeEstimate { get; set; }
    public string? Energy { get; set; }
    public string? Recurrence { get; set; }
    public int? PercentComplete { get; set; }
    public List<string> Tags { get; set; } = new();
    public List<LinkRef> Links { get; set; } = new();
    public string? ProjectSlug { get; set; }
    public string? ProjectTitle { get; set; }
    public string? AreaSlug { get; set; }

    public bool IsDeferredFuture(DateOnly today) => DeferDate.HasValue && DeferDate.Value > today;
    public bool IsOverdue(DateOnly today) => !IsCompleted && DueDate.HasValue && DueDate.Value < today;
    public bool IsDueToday(DateOnly today) => !IsCompleted && DueDate.HasValue && DueDate.Value == today;
}

public sealed class InboxItem
{
    public string FilePath { get; set; } = string.Empty;
    public int LineIndex { get; set; }
    public int DetailsLineCount { get; set; }
    public string RawLine { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public string? Details { get; set; }
    public string? Context { get; set; }
    public DateOnly? DueDate { get; set; }
    public string? TimeEstimate { get; set; }
    public string? Energy { get; set; }
    public string? WaitingFor { get; set; }
    public List<LinkRef> Links { get; set; } = new();
    public DateOnly? CapturedDate { get; set; }
}

public sealed class ParaItem
{
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public ParaCategory Category { get; set; }
    public ParaCategory? ArchivedFrom { get; set; }
    public string Status { get; set; } = "active";
    public string? AreaSlug { get; set; }
    public string? TopicPath { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateOnly? CreatedDate { get; set; }
    public List<string> Tags { get; set; } = new();
    public string Overview { get; set; } = string.Empty;
    public string Outcome { get; set; } = string.Empty;
    public string StatusNotes { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string FolderPath { get; set; } = string.Empty;
    public DateTime LastModified { get; set; }
    public List<GtdTask> Tasks { get; set; } = new();
    public List<string> AttachmentPaths { get; set; } = new();
    public List<string> MindMapPaths { get; set; } = new();

    public int OpenTaskCount => Tasks.Count(t => !t.IsCompleted);
    public int CompletedTaskCount => Tasks.Count(t => t.IsCompleted);
    public bool NeedsNextAction =>
        Category == ParaCategory.Projects &&
        string.Equals(Status, "active", StringComparison.OrdinalIgnoreCase) &&
        !Tasks.Any(t => !t.IsCompleted && string.IsNullOrEmpty(t.WaitingFor));
}

public sealed class VaultSnapshot
{
    public VaultEntry Vault { get; set; } = new();
    public VaultConfig Config { get; set; } = new();
    public DateTime IndexedAt { get; set; } = DateTime.Now;
    public List<InboxItem> InboxItems { get; set; } = new();
    public List<ParaItem> Projects { get; set; } = new();
    public List<ParaItem> Areas { get; set; } = new();
    public List<ParaItem> Resources { get; set; } = new();
    public List<ParaItem> Archives { get; set; } = new();
    public List<GtdTask> AllTasks { get; set; } = new();
    public List<string> MindMapFiles { get; set; } = new();

    public List<string> GetAllKnownContexts()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in Config.Contexts.Where(c => !string.IsNullOrWhiteSpace(c)))
            set.Add(c.StartsWith('@') ? c.Trim() : "@" + c.Trim());
        foreach (var t in AllTasks)
            if (!string.IsNullOrWhiteSpace(t.Context))
                set.Add(t.Context.StartsWith('@') ? t.Context.Trim() : "@" + t.Context.Trim());
        foreach (var i in InboxItems)
            if (!string.IsNullOrWhiteSpace(i.Context))
                set.Add(i.Context.StartsWith('@') ? i.Context.Trim() : "@" + i.Context.Trim());
        return set.OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
