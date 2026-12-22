using Fhi.Munin.Explorer.Contracts;

namespace Fhi.Munin.Explorer.Blazor;

// One opening of the code picker in a list's row, cascaded to it. The row stays when the picker goes, so it hears here
// that a save was asked for and how it ended, also when the picker is no longer on the page (Fhi.Metadata-l9l2n.246).
internal sealed class CodePickerSession(Guid list, VariableListItem item)
{
    public Guid List { get; } = list;

    public VariableListItem Item { get; } = item;

    public VariableDatasamlingKey Row { get; } = VariableDatasamlingKey.Of(item);

    // The row's free text, which goes with the codes. Held here because the list's own drafts are another list's after a switch.
    public string FreeText { get; set; } = "";

    /// <summary>«Lagre» was pressed; it may still wait for an untick before it is sent.</summary>
    public required Action<CodePickerSession> SaveAsked { get; init; }

    /// <summary>The save is over, with what the reader is to be told when it failed.</summary>
    public required Action<CodePickerSession, string?> SaveOver { get; init; }

    public required Action<CodePickerSession> PickerGone { get; init; }
}
