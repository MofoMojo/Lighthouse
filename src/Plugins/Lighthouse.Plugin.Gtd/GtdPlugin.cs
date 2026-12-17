using Lighthouse.Core.Models;
using Lighthouse.Core.Plugins;
using Lighthouse.Plugin.Gtd.Views;

namespace Lighthouse.Plugin.Gtd;

public sealed class GtdPlugin : ILighthousePlugin
{
    public const string PluginId = "lighthouse.plugin.gtd";

    public string Id => PluginId;
    public string Name => "Getting Things Done (GTD)";
    public string Version => "0.1.0";
    public string Description => "5-stage GTD workflow: Inbox & Clarify Wizard, Next Actions (@context/energy), Waiting For, Calendar & Tickler, Someday/Maybe, Completed Work Log, and Weekly Review.";

    public void Initialize(IPluginHost host)
    {
        var today = () => DateOnly.FromDateTime(DateTime.Today);

        host.RegisterView(new PluginViewDescriptor
        {
            Id = "gtd.inbox",
            Title = "Inbox",
            Icon = "📥",
            Section = NavSection.Gtd,
            Order = 10,
            BadgeProvider = s => s.InboxItems.Count > 0 ? s.InboxItems.Count.ToString() : null,
            CreateView = param => new InboxView(host, param as string)
        });

        host.RegisterView(new PluginViewDescriptor
        {
            Id = "gtd.next",
            Title = "Next Actions",
            Icon = "⚡",
            Section = NavSection.Gtd,
            Order = 20,
            BadgeProvider = s =>
            {
                var c = s.AllTasks.Count(t => !t.IsCompleted
                    && t.ListKind is GtdListKind.NextAction or GtdListKind.ProjectTask or GtdListKind.AreaRitual
                    && string.IsNullOrEmpty(t.WaitingFor)
                    && !t.IsDeferredFuture(today()));
                return c > 0 ? c.ToString() : null;
            },
            CreateView = param => new TaskListView(host, TaskViewMode.NextActions, param as string)
        });

        host.RegisterView(new PluginViewDescriptor
        {
            Id = "gtd.waiting",
            Title = "Waiting For",
            Icon = "⏳",
            Section = NavSection.Gtd,
            Order = 30,
            BadgeProvider = s =>
            {
                var c = s.AllTasks.Count(t => !t.IsCompleted && (t.ListKind == GtdListKind.WaitingFor || !string.IsNullOrEmpty(t.WaitingFor)));
                return c > 0 ? c.ToString() : null;
            },
            CreateView = param => new TaskListView(host, TaskViewMode.WaitingFor, param as string)
        });

        host.RegisterView(new PluginViewDescriptor
        {
            Id = "gtd.calendar",
            Title = "Calendar & Tickler",
            Icon = "📅",
            Section = NavSection.Gtd,
            Order = 40,
            CreateView = param => new TaskListView(host, TaskViewMode.CalendarAndTickler, param as string)
        });

        host.RegisterView(new PluginViewDescriptor
        {
            Id = "gtd.someday",
            Title = "Someday / Maybe",
            Icon = "💭",
            Section = NavSection.Gtd,
            Order = 50,
            CreateView = param => new TaskListView(host, TaskViewMode.SomedayMaybe, param as string)
        });

        host.RegisterView(new PluginViewDescriptor
        {
            Id = "gtd.completed",
            Title = "Work Log (Done)",
            Icon = "🏆",
            Section = NavSection.Gtd,
            Order = 60,
            BadgeProvider = s =>
            {
                var c = s.AllTasks.Count(t => t.IsCompleted && t.DoneDate == today());
                return c > 0 ? $"+{c}" : null;
            },
            CreateView = param => new WorkLogView(host, param as string)
        });

        host.RegisterView(new PluginViewDescriptor
        {
            Id = "gtd.review",
            Title = "Weekly Review",
            Icon = "🧭",
            Section = NavSection.Gtd,
            Order = 70,
            CreateView = _ => new WeeklyReviewView(host)
        });

        host.RegisterCommand(new PluginCommand
        {
            Id = "gtd.go-inbox",
            Title = "GTD: Open Inbox & Clarify",
            Category = "GTD",
            Execute = () => host.NavigateTo("gtd.inbox")
        });
        host.RegisterCommand(new PluginCommand
        {
            Id = "gtd.go-review",
            Title = "GTD: Start Weekly Review",
            Category = "GTD",
            Execute = () => host.NavigateTo("gtd.review")
        });
        host.RegisterCommand(new PluginCommand
        {
            Id = "gtd.go-worklog",
            Title = "GTD: Open Completed Work Log",
            Category = "GTD",
            Execute = () => host.NavigateTo("gtd.completed")
        });

        host.RegisterSearchProvider(new PluginSearchProvider
        {
            Id = "gtd.search",
            DisplayName = "GTD (Inbox & Tasks)",
            Search = (query, snap) =>
            {
                var results = new List<PluginSearchResult>();

                foreach (var item in snap.InboxItems)
                {
                    var titleMatch = item.Text.Contains(query, StringComparison.OrdinalIgnoreCase);
                    var snippet = PluginSearchResult.BuildSnippet(item.Details, query)
                                  ?? PluginSearchResult.BuildSnippet(string.Join(" ", item.Links.Select(l => $"{l.Label} {l.Target}")), query);
                    var ctxMatch = item.Context?.Contains(query, StringComparison.OrdinalIgnoreCase) == true;
                    if (!titleMatch && snippet == null && !ctxMatch) continue;

                    var inboxKey = $"{item.FilePath}:{item.LineIndex}";
                    results.Add(new PluginSearchResult
                    {
                        Title = item.Text,
                        Category = "Inbox",
                        Icon = "📥",
                        Subtitle = item.CapturedDate.HasValue ? $"Inbox · Captured {item.CapturedDate:yyyy-MM-dd}" : "Inbox",
                        Snippet = snippet,
                        Score = titleMatch ? 90 : 60,
                        Navigate = () => host.NavigateTo("gtd.inbox", inboxKey)
                    });
                }

                foreach (var t in snap.AllTasks)
                {
                    var titleMatch = t.Title.Contains(query, StringComparison.OrdinalIgnoreCase);
                    var snippet = PluginSearchResult.BuildSnippet(t.Details, query)
                                  ?? PluginSearchResult.BuildSnippet(string.Join(" ", t.Links.Select(l => $"{l.Label} {l.Target}")), query);
                    var metaMatch = (t.Context?.Contains(query, StringComparison.OrdinalIgnoreCase) == true) ||
                                    (t.WaitingFor?.Contains(query, StringComparison.OrdinalIgnoreCase) == true) ||
                                    (t.ProjectTitle?.Contains(query, StringComparison.OrdinalIgnoreCase) == true) ||
                                    t.Tags.Any(tg => tg.Contains(query, StringComparison.OrdinalIgnoreCase));
                    if (!titleMatch && snippet == null && !metaMatch) continue;

                    var targetView = t.IsCompleted ? "gtd.completed"
                        : (!string.IsNullOrEmpty(t.WaitingFor) || t.ListKind == GtdListKind.WaitingFor) ? "gtd.waiting"
                        : t.ListKind == GtdListKind.SomedayMaybe ? "gtd.someday"
                        : t.ListKind == GtdListKind.Calendar ? "gtd.calendar"
                        : "gtd.next";

                    var subParts = new List<string>();
                    subParts.Add(t.IsCompleted ? "Completed" : targetView switch
                    {
                        "gtd.waiting" => $"Waiting ({t.WaitingFor})",
                        "gtd.someday" => "Someday / Maybe",
                        "gtd.calendar" => "Calendar",
                        _ => "Next Action"
                    });
                    if (!string.IsNullOrWhiteSpace(t.ProjectTitle)) subParts.Add(t.ProjectTitle);
                    if (!string.IsNullOrWhiteSpace(t.Context)) subParts.Add(t.Context);

                    var taskId = t.Id;
                    results.Add(new PluginSearchResult
                    {
                        Title = t.Title,
                        Category = "Task",
                        Icon = t.IsCompleted ? "✓" : "⚡",
                        Subtitle = string.Join(" · ", subParts),
                        Snippet = snippet,
                        Score = titleMatch ? (t.IsCompleted ? 70 : 95) : (t.IsCompleted ? 40 : 65),
                        Navigate = () => host.NavigateTo(targetView, taskId)
                    });
                }

                return results;
            }
        });
    }
}
