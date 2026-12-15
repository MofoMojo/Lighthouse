# Getting Things Done (GTD) & The PARA Method

A practical reference summarizing **David Allen's Getting Things Done (GTD)** and **Tiago Forte's PARA Method**, plus how the two complement each other in a Markdown-first organizational toolbox.

---

## Part 1: Getting Things Done (GTD)

### Core Premise: "Mind Like Water"
Your brain is built for **thinking, deciding, and creating** — not for storing reminders. Unfinished tasks and unresolved commitments sitting in your head create **open loops** that constantly interrupt focus and generate low-grade stress.

GTD solves this by moving every commitment out of your head into a **trusted external system** that you review regularly, allowing you to respond proportionally to incoming work without over- or under-reacting.

---

### The 5-Stage GTD Workflow

1. **Capture** — Collect *everything* that has your attention (tasks, ideas, requests, errands, half-baked thoughts) into as few trusted **Inbox** tools as possible. Don't judge or sort while capturing.
2. **Clarify** — Process inbox items regularly (at least weekly, ideally daily) one by one and decide what each item actually means and whether it is actionable.
3. **Organize** — Put the clarified results into their proper lists/containers so they surface at the right time.
4. **Reflect** — Review your lists regularly (especially during the **Weekly Review**) so your system stays current and your brain continues to trust it.
5. **Engage** — Choose what to do right now with confidence, based on your current reality and priorities.

#### Clarify & Organize Decision Flow

```mermaid
flowchart TD
    IN[Inbox Item] --> Q1{Is it actionable?}
    Q1 -- No --> TRASH[Trash / Delete]
    Q1 -- No --> SOMEDAY[Someday / Maybe<br/>or Tickler File]
    Q1 -- No --> REF[Reference Material]

    Q1 -- Yes --> Q2{More than 1 step?}
    Q2 -- Yes --> PROJ[Add to Projects List<br/>+ define Next Action]
    Q2 -- No --> NA[Define Next Physical Action]
    PROJ --> NA

    NA --> Q3{Takes < 2 minutes?}
    Q3 -- Yes --> DO[Do It Now]
    Q3 -- No --> Q4{Are you the right person?}
    Q4 -- No --> WAIT[Delegate & Track on<br/>Waiting For List]
    Q4 -- Yes --> Q5{Specific date or time?}
    Q5 -- Yes --> CAL[Calendar]
    Q5 -- No --> NALIST[Next Actions List<br/>grouped by @context]
```

---

### The Core GTD Lists & Containers

| Container | Purpose | Rules / Notes |
| --- | --- | --- |
| **Inbox** | Raw capture of unclarified inputs | Keep the number of inboxes minimal; empty regularly to zero. |
| **Projects** | Any desired outcome requiring **more than one action step** | Reviewed weekly. Every active project *must* have at least one defined **Next Action**. |
| **Next Actions** | Concrete, physical, visible next steps taking > 2 minutes | Avoid vague entries ("Fix car" -> "Call mechanic to schedule brake check"). Split by **@context** (e.g., `@computer`, `@phone`, `@errands`, `@work`, `@home`). |
| **Calendar** | The "hard landscape" of fixed commitments | **Sacred territory** — only time-specific actions, day-specific actions, and day-specific info. Never dump wish-list to-dos here. |
| **Waiting For** | Delegated tasks and external dependencies | Record who, what, and when requested/due; review weekly to trigger follow-ups. |
| **Someday / Maybe** | Non-committed ideas, wishes, and future projects | Keeps aspirations out of your active lists without losing them (can split into sub-lists like books, trips, side projects). |
| **Tickler File** | "Mail to your future self" (traditionally 43 folders: 31 days + 12 months) | Digitally represented by snoozed/scheduled items that reappear in your Inbox on a specific future date. |
| **Reference** | Non-actionable information you may need later | Fast to file (< 1 minute), easy to retrieve/search, and purged periodically (e.g., annually). |

---

### The 2-Minute Rule
When clarifying an actionable item, if the next action takes **under two minutes**, do it immediately instead of tracking it. Organizing a tiny task costs more energy than finishing it.

---

### The Natural Planning Model (for Complex Projects)
For projects that need more structure than a single next action, GTD uses five natural stages:

1. **Purpose & Principles** — Why are we doing this, and what standards/boundaries must we respect?
2. **Outcome Visioning** — What does "done" and successful look like?
3. **Brainstorming** — Capture ideas freely without judging (quantity over quality — *ideal fit for mind mapping*).
4. **Organizing** — Group, sequence, and prioritize the brainstormed pieces into components and milestones.
5. **Identifying Next Actions** — Define the immediate physical step(s) to get moving.

---

### The Weekly Review (Reflect)
The keystone habit that keeps GTD alive. Typically scheduled once a week (e.g., Friday afternoon):
- Empty all inboxes and do a quick mind sweep of any lingering open loops.
- Mark off completed Next Actions.
- Review **past** calendar entries (for follow-ups) and **upcoming** calendar entries (for prep).
- Check **Waiting For** items and send nudges where needed.
- Review every entry on the **Projects** list to ensure each has a clear Next Action.
- Scan **Someday/Maybe** to promote timely ideas or prune stale ones.

---

### Engaging in the Moment (4 Criteria)
When deciding what to work on right now, filter your Next Actions by:
1. **Context** — What tools/location/people do you have available right now?
2. **Time available** — How long until your next hard calendar commitment?
3. **Energy available** — High mental energy for deep work; low energy for routine/admin tasks.
4. **Priority** — Given the first three constraints, what delivers the highest payoff?

---

### Horizons of Focus (6 Levels of Perspective)
GTD evaluates priorities **bottom-up** (clear the runway before steering the big picture):

- **Ground — Current Actions**: Day-to-day tasks, emails, calls, reminders. *(Reviewed daily)*
- **Horizon 1 — Current Projects**: Active multi-step outcomes. *(Reviewed weekly)*
- **Horizon 2 — Areas of Focus & Accountabilities**: Ongoing roles and responsibilities (e.g., Health, Finances, Engineering, Family) with no finish line. *(Reviewed monthly)*
- **Horizon 3 — 1–2 Year Goals**: Medium-term objectives shaping your projects and areas. *(Reviewed quarterly)*
- **Horizon 4 — 3–5 Year Vision**: Long-term trajectory and external shifts. *(Reviewed semi-annually/annually)*
- **Horizon 5 — Purpose & Principles**: Why you exist and what matters most. *(Reviewed annually)*

---

## Part 2: The PARA Method (Tiago Forte)

### Core Premise: Organize by Actionability, Not by Topic
Developed by Tiago Forte as part of *Building a Second Brain*, PARA is a universal digital organization system built around one rule: **put information where it will be used next, not where it academically belongs.**

Instead of deep topic hierarchies that vary across apps, PARA uses the **exact same 4 top-level folders** across your notes, files, and task manager so you spend less time filing and never hunt for information.

---

### The 4 Categories

| Category | Definition | Examples |
| --- | --- | --- |
| **P — Projects** | Short-term efforts with a **clear goal and deadline/completion date**. | Launch v1 of OTB, Prepare Q3 roadmap deck, Train the dog, Redesign About page |
| **A — Areas** | Long-term spheres of responsibility with a **standard to maintain and no end date**. | Health, Personal Finances, Work / Engineering, Family, Home Maintenance |
| **R — Resources** | Topics, references, and interests saved for **potential future usefulness**. | Productivity systems, TypeScript patterns, Design inspiration, Recipes, Book notes |
| **A — Archives** | **Inactive** items from Projects, Areas, or Resources kept out of sight but searchable. | Completed or cancelled projects, former employers, hobbies you stopped pursuing |

#### Quick Categorization Test
- Does it have a **clear finish line / deadline**? -> **Project**
- Is it an **ongoing responsibility** you maintain indefinitely? -> **Area**
- Is it **reference material / an interest** you might draw on later? -> **Resource**
- Is it **finished, paused, or no longer relevant** right now? -> **Archive**

---

### Key PARA Rules & Best Practices

- **Cap active projects (~10–15 total)** across work and personal life. Enough variety to switch if blocked, few enough to review weekly at a glance.
- **Watch out for "false projects":**
  - *Dreams/hobbies with no deadline* (e.g., "Learn Japanese") -> move to **Resources**, **Someday/Maybe**, or give it a concrete scoped goal + deadline.
  - *Megaprojects* (e.g., "Renovate the house", "Revamp entire website") -> split into smaller, finishable Projects.
- **Areas run on recurring rituals/standards** (e.g., weekly meal prep, monthly budget review, quarterly checkups), whereas Projects run on milestone tasks with deadlines.
- **Fluid movement is the point:** Information isn't trapped in one folder. A **Resource** can spawn a **Project**; a finished **Project** moves to **Archives** (and can be pulled back out if reactivated).
- **Interlink across categories:** Use tags/labels or Markdown links to connect a Project to its parent Area and supporting Resources (e.g., Project `Run a 5K` <-> Area `Health` <-> Resource `Running Training Notes`).
- **Review cadence:**
  - **Weekly** — Review **Projects** (and empty your Inbox into PARA).
  - **Monthly / Quarterly** — Review **Areas** to verify your standards and spin up new Projects where needed.
- **Archive aggressively:** Moving completed or paused items to Archives keeps your active workspace uncluttered while preserving searchability.

---

## Part 3: How GTD and PARA Work Together

GTD and PARA solve **different halves of the same problem** — which is why they pair so well:

- **GTD is the workflow engine** (how *attention, tasks, and decisions* move from Capture -> Clarify -> Organize -> Reflect -> Engage).
- **PARA is the filing & knowledge structure** (how *folders, notes, project support files, and reference materials* are organized on disk).

### Concept Mapping (GTD <-> PARA)

| GTD Concept | PARA Equivalent / Home | How They Combine in Markdown |
| --- | --- | --- |
| **Inbox** | Inbox (pre-PARA staging) | `00_Inbox/` — quick capture notes/tasks before clarifying |
| **Projects List + Project Support** | **Projects** (`10_Projects/`) | Each active project gets a folder or Markdown file with frontmatter (`status`, `area`, `due`) + Next Actions + notes/mindmaps |
| **Horizon 2: Areas of Focus** | **Areas** (`20_Areas/`) | Each ongoing area gets a folder/index with standards, recurring checklists, and links to active projects |
| **Reference Material** | **Resources** (`30_Resources/`) | Topic-based Markdown notes, clipped docs, guides, templates |
| **Completed / Inactive Items** | **Archives** (`40_Archives/`) | Completed projects, retired areas, and outdated resources moved out of active views |
| **Next Actions / Waiting For / Someday-Maybe / Tickler / Calendar** | *(Action views across PARA)* | Dedicated GTD views/dashboards (or Markdown lists) that aggregate tasks by `@context`, `waiting-for`, `scheduled`, and `someday` |
| **Natural Planning (Brainstorm + Organize)** | Project workspace | **MindMapper plugin** fits directly here: brainstorm visually, organize branches, and promote leaf nodes into GTD Next Actions |

### Why This Combination Fits a Markdown + AI Toolbox
1. **Human- and AI-readable:** Plain Markdown files with lightweight YAML frontmatter are immediately usable in VS Code, Git, and AI assistants without lock-in.
2. **Low friction:** Only 4 top-level PARA buckets (plus Inbox) means both you and any plugin/AI know exactly where a file belongs.
3. **Actionable by default:** GTD guarantees every Project in `10_Projects/` has a concrete Next Action, while PARA guarantees every Next Action has its notes, mind maps, and reference material right alongside it.
