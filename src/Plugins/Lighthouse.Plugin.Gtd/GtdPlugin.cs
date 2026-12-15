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
            CreateView = _ => new InboxView(host)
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
            CreateView = _ => new TaskListView(host, TaskViewMode.NextActions)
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
            CreateView = _ => new TaskListView(host, TaskViewMode.WaitingFor)
        });

        host.RegisterView(new PluginViewDescriptor
        {
            Id = "gtd.calendar",
            Title = "Calendar & Tickler",
            Icon = "📅",
            Section = NavSection.Gtd,
            Order = 40,
            CreateView = _ => new TaskListView(host, TaskViewMode.CalendarAndTickler)
        });

        host.RegisterView(new PluginViewDescriptor
        {
            Id = "gtd.someday",
            Title = "Someday / Maybe",
            Icon = "💭",
            Section = NavSection.Gtd,
            Order = 50,
            CreateView = _ => new TaskListView(host, TaskViewMode.SomedayMaybe)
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
            CreateView = _ => new WorkLogView(host)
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
    }
}
