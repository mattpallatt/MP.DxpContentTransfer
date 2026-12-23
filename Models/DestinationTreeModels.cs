namespace DxpContentTransfer.Models;

// One browsable node in the target tree (a page that exists on the target environment) — used by
// the gadget's "Place Under" picker. Populated only in the fully preloaded tree
// (DestinationTreeRootResult.Tree).
public class DestinationTreeNode
{
    public Guid Key { get; set; }
    public string Name { get; set; }
    public List<DestinationTreeNode> Children { get; set; }
}

public class DestinationTreeRootResult
{
    public bool Success { get; set; }
    public string ErrorMessage { get; set; }

    public Guid RootKey { get; set; }
    public string RootName { get; set; }

    // The language names in this tree resolve in — the CMS user's own current editing locale
    // (ContentLanguage.PreferredCulture), NOT any particular content's own locale. Content's own
    // locale lists aren't a reliable "site default" signal (a container/system node's own locale
    // list isn't master-first the way an actual page's is).
    public string DefaultLocale { get; set; }

    // The automatic placement PreCheckAsync would resolve to if the editor never touches the
    // picker — same ancestor-matching logic as ResolveTargetParentAsync, computed once here so the
    // tree can show it up front and pre-expand to reveal it. Name is re-resolved from the TARGET's
    // own data (not the source ancestor's name) so it always matches whatever the tree displays for
    // that same key — the two can differ when the target's copy predates a source-side rename.
    public Guid? DefaultParentKey { get; set; }
    public string DefaultParentName { get; set; }

    // Root-first chain of keys (root, ..., DefaultParentKey) the client expands automatically so
    // the predicted location is visible without the editor having to click through it manually.
    public List<Guid> ExpandPath { get; set; } = new();

    // The whole browsable tree, preloaded in one request so expand/collapse in the client is
    // instant (no further network round-trips) — see BuildDestinationSubtreeAsync. Capped at
    // MaxDestinationTreeNodes; Truncated is set when the cap was hit.
    public DestinationTreeNode Tree { get; set; }
    public bool Truncated { get; set; }

    // Set when the root's children couldn't be listed (HTTP failure or an unparseable/empty body),
    // so the gadget can say why instead of a bare "(no pages)".
    public string TreeWarning { get; set; }
}
