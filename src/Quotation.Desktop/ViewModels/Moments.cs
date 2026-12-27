namespace Quotation.Desktop.ViewModels;

/// <summary>The names of the moments a page tells its screen (see <see cref="ViewModelBase.Moment"/>).</summary>
public static class Moments
{
    /// <summary>Lines are about to come, go or move (the screen remembers their places) …</summary>
    public const string LinesChanging = "lines-changing";
    /// <summary>… it is done: lines glide, new ones drop in, removed ones fold away (AN-6, QA-8).</summary>
    public const string LinesChanged = "lines-changed";
    /// <summary>… one line was added from the boxes below (QA-1).</summary>
    public const string LineAdded = "line-added";
    /// <summary>Values of several lines are about to change …</summary>
    public const string ValuesChanging = "values-changing";
    /// <summary>… by the gear or its Undo: they run down the list (QA-3).</summary>
    public const string ValuesRunDown = "values-run-down";
    /// <summary>… by a pasted Excel column or its Undo: they drop in from the top (XA-1).</summary>
    public const string ValuesDrop = "values-drop";
    public const string SealOn = "seal-on", SealOff = "seal-off";
    /// <summary>Save / Approve was pressed; <see cref="Saved"/> comes only when it is really saved (AN-3).</summary>
    public const string SaveStarted = "save-started", Saved = "saved";
    public const string Copying = "copying", Copied = "copied", Downloading = "downloading", Downloaded = "downloaded";
    /// <summary>QA-4: a box is missing or wrong (<see cref="QuotationEditorViewModel.MissingBox"/>).</summary>
    public const string Missing = "missing";
    /// <summary>A page of a list has its first rows (AN-10), the Dashboard its figures (AN-8).</summary>
    public const string FirstRows = "first-rows";
}
