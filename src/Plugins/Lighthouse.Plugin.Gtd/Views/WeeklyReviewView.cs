using System.Windows;
using System.Windows.Controls;
using Lighthouse.Core.Models;
using Lighthouse.Core.Plugins;
using Lighthouse.UI;

namespace Lighthouse.Plugin.Gtd.Views;

public sealed class WeeklyReviewView : UserControl
{
    private readonly IPluginHost _host;
    private readonly StackPanel _healthPanel;
    private readonly TextBox _notesBox;

    public WeeklyReviewView(IPluginHost host)
    {
        _host = host;

        var root = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(24, 20, 24, 20)
        };

        var sp = new StackPanel { MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left };
        sp.Children.Add(UiKit.PageHeader(
            "GTD + PARA Weekly Review",
            "The keystone habit that keeps your brain trusting the system. Aim for 20–30 minutes every Friday."));

        _healthPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        sp.Children.Add(_healthPanel);

        var paraEnabled = _host.IsPluginEnabled("lighthouse.plugin.para");
        var steps = new List<(string Step, string Detail, string NavView)>
        {
            ("1. Empty Your Inbox & Mind Sweep", "Capture any loose open loops and clarify Inbox down to zero.", "gtd.inbox"),
            ("2. Review Calendar & Tickler", "Check last week for follow-ups and next 2 weeks for preparation.", "gtd.calendar"),
            ("3. Follow Up on Waiting For", "Send quick nudges on anything overdue or stalled.", "gtd.waiting")
        };
        if (paraEnabled)
        {
            steps.Add(("4. Audit Every Active PARA Project", "Ensure every active project has a concrete Next Action, and archive finished ones.", "para.projects"));
        }
        steps.Add(($"{(paraEnabled ? 5 : 4)}. Review Work Log (Accomplishments)", "Celebrate what you finished this week and spot patterns.", "gtd.completed"));
        steps.Add(($"{(paraEnabled ? 6 : 5)}. Scan Someday / Maybe", "Promote timely ideas or delete stale ones.", "gtd.someday"));

        var checklist = new StackPanel();
        foreach (var (step, detail, nav) in steps)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var goBtn = UiKit.SecondaryButton("Open →", (_, _) => _host.NavigateTo(nav));
            DockPanel.SetDock(goBtn, Dock.Right);
            row.Children.Add(goBtn);

            var cb = new CheckBox
            {
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = step, FontSize = 14, FontWeight = FontWeights.SemiBold },
                        new TextBlock { Text = detail, FontSize = 12, Opacity = 0.75 }
                    }
                }
            };
            row.Children.Add(cb);
            checklist.Children.Add(row);
        }
        sp.Children.Add(UiKit.Card(checklist, new Thickness(16)));

        var reflPanel = new StackPanel();
        var reflLabel = new TextBlock { Text = "Weekly Reflection / Wins / Next Week's Focus", FontSize = 13.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        reflLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        reflPanel.Children.Add(reflLabel);

        _notesBox = UiKit.StyledTextBox("What went well? What got in the way? Top priority for next week...", 400);
        _notesBox.AcceptsReturn = true;
        _notesBox.MinHeight = 90;
        _notesBox.TextWrapping = TextWrapping.Wrap;
        _notesBox.VerticalContentAlignment = VerticalAlignment.Top;
        reflPanel.Children.Add(_notesBox);

        reflPanel.Children.Add(UiKit.PrimaryButton("✓ Complete & Log Weekly Review", (_, _) =>
        {
            _host.Vault.RecordWeeklyReviewCompleted(_notesBox.Text);
            _notesBox.Clear();
        }, new Thickness(0, 10, 0, 0)));

        sp.Children.Add(UiKit.Card(reflPanel, new Thickness(16)));

        root.Content = sp;
        Content = root;

        _host.Events.VaultChanged += OnVaultChanged;
        Unloaded += (_, _) => _host.Events.VaultChanged -= OnVaultChanged;
        Render(_host.Vault.CurrentSnapshot);
    }

    private void OnVaultChanged(VaultSnapshot snap) => Dispatcher.BeginInvoke(() => Render(snap));

    private void Render(VaultSnapshot snap)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var needsNext = snap.Projects.Count(p => p.NeedsNextAction);
        var overdue = snap.AllTasks.Count(t => t.IsOverdue(today));
        var doneThisWeek = snap.AllTasks.Count(t => t.IsCompleted && t.DoneDate.HasValue && t.DoneDate.Value >= today.AddDays(-7));
        var lastRev = snap.Config.LastWeeklyReview?.ToString("yyyy-MM-dd") ?? "Never";

        _healthPanel.Children.Clear();
        var wrap = new WrapPanel();
        wrap.Children.Add(UiKit.Pill($"📥 Inbox: {snap.InboxItems.Count}", snap.InboxItems.Count == 0 ? "#DCFCE7" : "#FEF3C7", snap.InboxItems.Count == 0 ? "#166534" : "#92400E", new Thickness(0, 0, 8, 6)));
        if (_host.IsPluginEnabled("lighthouse.plugin.para"))
            wrap.Children.Add(UiKit.Pill($"⚠ Projects Missing Next Action: {needsNext}", needsNext == 0 ? "#DCFCE7" : "#FEE2E2", needsNext == 0 ? "#166534" : "#991B1B", new Thickness(0, 0, 8, 6)));
        wrap.Children.Add(UiKit.Pill($"📅 Overdue Tasks: {overdue}", overdue == 0 ? "#DCFCE7" : "#FEE2E2", overdue == 0 ? "#166534" : "#991B1B", new Thickness(0, 0, 8, 6)));
        wrap.Children.Add(UiKit.Pill($"🏆 Completed (7d): {doneThisWeek}", "#E0E7FF", "#3730A3", new Thickness(0, 0, 8, 6)));
        wrap.Children.Add(UiKit.Pill($"🗓 Last Review: {lastRev}", "#F1F5F9", "#334155", new Thickness(0, 0, 8, 6)));
        _healthPanel.Children.Add(UiKit.Card(wrap, new Thickness(12)));
    }
}
