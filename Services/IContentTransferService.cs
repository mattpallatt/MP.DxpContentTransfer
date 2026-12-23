using DxpContentTransfer.Models;

namespace DxpContentTransfer.Services;

public interface IContentTransferService
{
    Task<PreCheckResult> PreCheckAsync(string contentId, string targetEnvironment, bool includeChildren, bool overwriteMatchingIds, Guid? destinationParentId = null, string destinationParentName = null);
    Task<TransferResult> TransferAsync(string contentId, string targetEnvironment, bool includeChildren, string sourceEnvironmentName, string transferStatus = "Published", List<PreCheckItemResult> plan = null, Action onItemComplete = null, IReadOnlyCollection<string> selectedLanguages = null);

    // Destination-tree picker: browsable target-side pages, an automatic-placement prediction, and
    // the root-first path to auto-expand so that prediction is visible up front.
    Task<DestinationTreeRootResult> GetDestinationTreeRootAsync(string contentId, string targetEnvironment);
}
