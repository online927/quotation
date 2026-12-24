namespace Quotation.Desktop.Services;

/// <summary>One topic of Help (GD-1 A, Round 54): a lead line, numbered steps and one tip.</summary>
/// <remarks>Texts use a small markup: **bold** and [Ctrl+N] for key caps (see Controls/HelpText).</remarks>
public sealed record HelpTopic(string Id, string Title, int Minutes, string Lead, IReadOnlyList<string> Steps, string Tip, bool AdminOnly = false)
{
    public string MinutesText => Id == HelpContent.KeysTopic ? "F1" : $"{Minutes} min";

    /// <summary>Everything a search looks through, without the markup.</summary>
    public string SearchText => HelpContent.Plain($"{Title} {Lead} {string.Join(' ', Steps)} {Tip}");
}

/// <summary>A quick tip on the "?" card of a page (GD-1 C, Round 54).</summary>
public sealed record PageTip(string Icon, string Title, string Text);

/// <summary>The tips of one page and the Help topic its "Open Help →" button opens.</summary>
public sealed record PageTips(string PageName, string TopicId, IReadOnlyList<PageTip> Tips);

/// <summary>
/// GD-1 (Round 54): the texts of Help (inside My Settings) and of the "?" page tips. Written for the app as it is in
/// Round 54; keep them up to date when a feature changes.
/// </summary>
public static class HelpContent
{
    public const string KeysTopic = "keys";

    public static IReadOnlyList<HelpTopic> Topics { get; } =
    [
        new("start", "Getting started", 3, "Sign in, find your way and keep Tally light.",
        [
            "**Sign in** with your user name and password. The app finds the Quotations Server on the office network by itself.",
            "**Side menu** — Create (new quotation, Formater, AI Inbox), Documents (drafts, today's, history, follow-ups), Tally masters (customers, products) and System.",
            "**Top bar** — search quotations [Ctrl+F], the signal button (green = connected, a red ring = the server cannot be reached), the theme button, your initial (password, My Settings, log out).",
            "**Back / forward** with [Alt+←] / [Alt+→] or the round arrows; [Esc] goes back.",
            "**Find anything** with [Ctrl+K]: customers, quotations, pages.",
            "**Shortcuts** — [F1] shows every key on one card. The **?** button in the top bar gives quick tips for the page you are on.",
        ], "Tally is only read, never changed. Changes come in by themselves; [F9] brings them in at once."),

        new("quote", "Make a quotation", 5, "From a blank page to a saved PDF in six steps.",
        [
            "**New Quotation** in the side menu, or [Ctrl+N]. The number is given when you save.",
            "**Customer** — type a few letters of the name, GSTIN or phone; [Enter] picks it. [Alt+C] or [Insert] jumps there.",
            "**Product** — type the name or part no.; [Enter] picks it, then [Enter] walks Qty → Rate → Disc. % → Description. Sums work: 2*5, 1500+10%.",
            "**Add line** — [Enter] in the last box or [Ctrl+End]. Repeat for every item.",
            "**P&F, Remarks, Terms** — [Enter] on an empty Product box walks you there. The mouse wheel in P&F changes it by ₹10.",
            "**Save** (green) or [Ctrl+Enter] — approves and saves the PDF; it is copied, ready to paste in WhatsApp.",
        ], "Many items at once? Paste a list from Excel or WhatsApp — see “Paste from Excel / WhatsApp”."),

        new("lines", "Lines: add, change, move", 4, "Pick, change, copy, move and remove item lines with the keyboard.",
        [
            "**Pick a line** with [↓] / [↑] when the cursor is not in a box; [Enter] opens it for change.",
            "**Change** in the boxes below or in the list itself (My Settings → Editing a line). [Ctrl+End] updates, [Esc] cancels.",
            "**Copy** the line below with [Ctrl+D]; **move** it with [Ctrl+↑] / [Ctrl+↓] or drag the ⠿ grip.",
            "**Remove** the picked line with [Alt+D] — the corner message has Undo.",
            "**Right-click** a line for Change, Copy, Move, Discount…, Delivery… and Remove.",
            "**Home** jumps to the Product box ([Alt+I] too).",
        ], "Delivery: pick from the ▾ list or turn the mouse wheel while the cursor is in the Delivery box."),

        new("paste", "Paste from Excel / WhatsApp", 3, "Bring many items or a whole column in at once.",
        [
            "**A list** copied from WhatsApp, e-mail or Excel: paste it into the Product box ([Ctrl+V]) — a window shows each row with the item found.",
            "**Excel columns** — rows with quantity, rate or discount fill those columns; pick the column names on the chips if needed.",
            "**One column** into Rate, Qty, Disc. %, Description or Delivery fills the lines down from that line.",
            "**Undo** — every paste shows a corner message with Undo.",
        ], "One cell or plain text pastes into the box as usual."),

        new("gear", "Gear options", 3, "Two gears: the Items gear next to the date, the page gear in the top bar.",
        [
            "**Items gear** (next to the date) — after a line, go on to the next line, or only to the boxes you choose (Qty, Rate, Discount …). [Enter] walks them; after the last line the Product box.",
            "**Same discount / same delivery on all lines** — type it and press Apply (with Undo).",
            "**Raise all rates by** — 50 = ₹50 more on every rate, 5% = 5 % more; a minus lowers.",
            "**Page gear** (top bar, quotation page only) — hide GST, HSN or per on the screen, product links on the PDF, attach catalogues, discount on the subtotal (5% or 500).",
        ], "The Items gear switches turn off by themselves on every new quotation."),

        new("save", "Save, seal, PDF, WhatsApp", 4, "Approve, save, seal and send the PDF.",
        [
            "**Save** (green) or [Ctrl+Enter] or the middle mouse button — approves and saves the PDF in your PDF folder.",
            "**Seal** — the stamp button or [Alt+S] puts your seal on the PDF (only on your own quotations).",
            "**Copy PDF** [Ctrl+Shift+C] — paste the file in WhatsApp, e-mail or a folder with [Ctrl+V].",
            "**Duplicate** [Ctrl+Shift+D] (last icon, on a quotation you opened) — a new quotation with the same customer and items.",
            "**WhatsApp** [Ctrl+W] opens the customer's chat; the PDF is ready to paste.",
            "**Print** with [Ctrl+P]; a draft prints with a DRAFT mark.",
            "**Approved quotation** — Download, Copy and WhatsApp stay; change anything and Save comes back.",
        ], "[Ctrl+S] saves a draft without approving it."),

        new("proforma", "Proforma invoices", 2, "Make a proforma invoice from scratch or from a quotation.",
        [
            "**New Proforma Invoice** in the side menu (when switched on by the administrator).",
            "**From a quotation** — right-click an approved quotation in a list → Make proforma.",
            "**Proforma Invoices** list — find, open, print and send them like quotations.",
        ], "A proforma has its own number series."),

        new("formater", "Formater and AI Inbox", 3, "Turn a message or an e-mail into a quotation.",
        [
            "**Formater** — paste the customer's message; it finds the customer, items and P&F. [Ctrl+G] goes to the next red problem line.",
            "**Approve** in the Formater with [Ctrl+E] or [Ctrl+Enter]; [F11] previews.",
            "**AI Inbox** (when Claude AI is set up) — quotation requests from Gmail become drafts for you to check.",
        ], "Nothing from the Formater or the AI Inbox is sent without your approval."),

        new("lists", "Lists, search, history", 3, "Find any quotation fast.",
        [
            "**Today's, Drafts, History, Proformas** — [↓] then [Enter] opens a quotation; [Ctrl+P] prints the chosen one.",
            "**Search** by number, customer, item, part no., amount (75,291), GSTIN, phone or address.",
            "**History** — pick a day with [F2] or a month with the Month button; scrolling to the end loads more.",
            "**Page Up / Page Down** on an opened quotation goes to the previous / next one of the list.",
            "**Right-click a row** for Open, Print, Copy PDF, WhatsApp, Duplicate, Make proforma, Won / Lost.",
            "**Export to Excel** saves exactly the rows shown.",
        ], "The seal button on the lists seals Print, Copy PDF and WhatsApp of your own approved quotations."),

        new("followups", "Follow-ups, Won / Lost", 3, "Remind customers and mark the result.",
        [
            "**Follow-ups** lists approved quotations due on Day 1, 3 and 5 after approval.",
            "**WhatsApp, Call, E-mail** on a card logs that step as done.",
            "**Snooze** — tomorrow, +3 days, +1 week or a date.",
            "**Won / Lost** takes the quotation off the list (Lost asks for a reason).",
        ], "Tabs: Due & overdue, Upcoming, Snoozed, Done."),

        new("catalogue", "Customers and products", 2, "Everything comes from Tally; extras are kept by the app.",
        [
            "**Customers** — details from Tally; the ⓘ / person icon on a quotation shows the customer's history.",
            "**Products** — rates, GST, HSN from Tally; pictures and datasheets (PDF) are added here.",
            "**Stars** ☆ put your favourite items and customers first in the search lists.",
        ], "A datasheet can be attached to the quotation PDF when the item is quoted."),

        new("tally", "Tally sync (F9)", 2, "How the app reads Tally — without making it slow.",
        [
            "**Automatic** — changes every 3 hours and a full sync at night.",
            "**[F9]** anywhere brings in what changed in Tally now.",
            "**Tally Connection** page — last syncs and a checklist if Tally does not answer.",
        ], "The app only reads Tally; nothing is ever written to Tally."),

        new("mysettings", "My Settings", 2, "Choices that follow you or stay on this PC.",
        [
            "**Without GST / USD quotation** — for the next quotation only.",
            "**PDF layout and file name**, opening the PDF after Save.",
            "**Appearance** — theme and text size, saved with your login.",
            "**Editing a line** — in the list or in the boxes below (this PC).",
            "**Copy PDF when approved** (this PC).",
        ], "The theme button in the top bar goes on to the next theme."),

        new(KeysTopic, "Keyboard shortcuts", 1, "Every key of the app on one card.",
        [
            "Press [F1] anywhere to see all shortcuts; [Esc] or [F1] closes the card.",
        ], "The key bar at the bottom shows the keys of the page you are on."),

        new("admin", "Administrator: settings and users", 3, "For the administrator only.",
        [
            "**Settings** — company, quotation numbering, PDF, features (proforma, notes, invoices …), backup, Tally, Claude AI, Gmail, users.",
            "**Users** — add, change, View-only role, reset passwords, delete.",
            "**Health** — backups, Tally, disk, server and apps on every PC at a glance.",
            "**Diagnostics** — who did what, PDFs of a month as one ZIP.",
        ], "A server update is needed only when the release notes say so.", AdminOnly: true),
    ];

    /// <summary>The topics a user sees (the administrator topic only for administrators).</summary>
    public static IReadOnlyList<HelpTopic> TopicsFor(bool isAdmin) => Topics.Where(t => isAdmin || !t.AdminOnly).ToList();

    public static string Plain(string markup) => markup.Replace("**", "").Replace("[", "").Replace("]", "");

    private static readonly PageTips Quotation = new("Quotation", "quote",
    [
        new("🔎", "Find an item fast", "name, part no., alias or even a typo; starred items come first."),
        new("➗", "Sums in boxes", "type 2*5 or 1500+10% in Qty / Rate."),
        new("📋", "Paste a column from Excel", "into Rate, Qty, Disc. %, Description or Delivery — it fills the lines down (Undo)."),
        new("⚙️", "Gears", "next to the date: line by line, same discount, raise rates; in the top bar: columns and PDF choices."),
        new("⌨️", "Lines", "[↓] [↑] pick, [Enter] change, [Ctrl+D] copy, [Alt+D] remove."),
        new("✅", "Save", "[Ctrl+Enter] or the middle click approves and copies the PDF."),
    ]);

    private static readonly PageTips Lists = new("Quotation lists", "lists",
    [
        new("🔎", "Search everything", "number, customer, item, amount, GSTIN, phone or address."),
        new("⌨️", "Open with keys", "[↓] then [Enter]; [Ctrl+P] prints the chosen one."),
        new("📅", "Pick a day or month", "[F2] for a day; the Month button for a whole month."),
        new("🖱️", "Right-click a row", "Print, Copy PDF, WhatsApp, Duplicate, Make proforma, Won / Lost."),
        new("📊", "Export to Excel", "saves exactly the rows shown."),
    ]);

    private static readonly Dictionary<string, PageTips> ByKey = new()
    {
        ["dashboard"] = new("Dashboard", "start",
        [
            new("📈", "Period", "Today, Week, Month or FY at the top changes every figure."),
            new("👑", "Top customers and items", "switch between value and times quoted."),
            new("⚡", "Quick links", "Today, Drafts, Waiting for approval open those lists."),
            new("🔄", "Tally", "[F9] brings in what changed in Tally now."),
        ]),
        ["quotation"] = Quotation,
        ["formater"] = new("Formater", "formater",
        [
            new("📋", "Paste the message", "the customer's WhatsApp or e-mail text; customer, items and P&F are found."),
            new("🔴", "Problem lines", "[Ctrl+G] goes to the next red line."),
            new("✅", "Approve", "[Ctrl+E] or [Ctrl+Enter]; [F11] previews."),
        ]),
        ["inbox"] = new("AI Inbox", "formater",
        [
            new("✉️", "From Gmail", "quotation requests become drafts to check."),
            new("👀", "Check first", "nothing is sent without your approval."),
        ]),
        ["drafts"] = Lists, ["today"] = Lists, ["history"] = Lists, ["proforma"] = Lists, ["followup"] = Lists,
        ["followups"] = new("Follow-ups", "followups",
        [
            new("📅", "Day 1 · 3 · 5", "approved quotations come up on those days after approval."),
            new("💬", "WhatsApp, Call, E-mail", "on a card logs that step as done."),
            new("😴", "Snooze", "tomorrow, +3 days, +1 week or a date."),
            new("🏆", "Won / Lost", "takes the quotation off the list."),
        ]),
        ["customers"] = new("Customers", "catalogue",
        [
            new("🔎", "Search", "name, GSTIN or phone."),
            new("☆", "Stars", "your starred customers come first in the search lists."),
            new("📜", "History", "the customer's quotations, won and lost."),
        ]),
        ["products"] = new("Products", "catalogue",
        [
            new("🔎", "Search", "name, part no., alias or HSN; typos are forgiven."),
            new("🖼️", "Pictures and datasheets", "add them here; Tally is not changed."),
            new("☆", "Stars", "starred items come first in the Product box."),
        ]),
        ["invoices"] = new("Invoices", "tally",
        [
            new("🔎", "Search Tally invoices", "by PO / buyer's order no., invoice no., party or item."),
            new("📅", "Period", "1, 3, 6 or 12 months."),
            new("📄", "Items", "open the lines or copy them into a new quotation."),
        ]),
        ["tally"] = new("Tally Connection", "tally",
        [
            new("🔄", "Sync changes", "[F9] anywhere; Tally is only read."),
            new("✅", "Checklist", "shows why Tally does not answer, if it does not."),
            new("🧪", "Test connection", "[Ctrl+T]."),
        ]),
        ["gmail"] = new("Gmail Connection", "formater",
        [
            new("🔗", "Connect", "sign in with Google once; used by the AI Inbox and e-mail follow-ups."),
        ]),
        ["mysettings"] = new("My Settings", "mysettings",
        [
            new("🎨", "Theme and text size", "saved with your login; they follow you to every PC."),
            new("📄", "PDF layout", "Tally or Zoho look, and the file name order."),
            new("✏️", "Editing a line", "in the list or in the boxes below (this PC)."),
            new("📖", "Help", "the Help card on this page explains every part of the app."),
        ]),
        ["settings"] = new("Settings", "admin",
        [
            new("🏢", "Company and PDF", "name, bank, seal, PDF headings."),
            new("🔢", "Numbering", "the next number, proforma series."),
            new("👥", "Users", "add users, the View-only role, passwords."),
        ]),
        ["health"] = new("Health", "admin",
        [
            new("✅", "At a glance", "backups, Tally, disk, server and apps on every PC."),
            new("🛠️", "Fix buttons", "back up now, sync, see the list."),
        ]),
        ["diagnostics"] = new("Diagnostics", "admin",
        [
            new("👣", "Who did what", "pick a day and a user."),
            new("🗜️", "PDFs of a month", "one ZIP of quotations and / or proformas."),
        ]),
        ["deleted"] = new("Deleted", "admin",
        [
            new("🗑️", "30 days", "deleted quotations stay here for 30 days."),
        ]),
    };

    /// <summary>The tips of a page (by the page key; the quotation page by its own key); null = none.</summary>
    public static PageTips? TipsFor(string? key) => key is not null && ByKey.TryGetValue(key, out var tips) ? tips : null;
}
