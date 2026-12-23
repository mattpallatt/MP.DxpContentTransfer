namespace DxpContentTransfer.Models;

// Secrets are write-only: they are never rendered back to the browser (so they can't be revealed by
// flipping the input type). The view only learns whether one is saved; a blank posted secret means "keep".
public class SettingsViewModel
{
    // Source = the environment this site runs on. Name and BaseUrl are detected from the request, not posted.
    public string SourceName { get; set; }
    public string SourceBaseUrl { get; set; }
    public string SourceClientKey { get; set; }
    public string SourceClientSecret { get; set; }
    public bool SourceHasSecret { get; set; }

    public List<TargetEditModel> Targets { get; set; } = new();

    public bool Saved { get; set; }
    public string ErrorMessage { get; set; }
}

public class TargetEditModel
{
    public string Name { get; set; }
    public string BaseUrl { get; set; }
    public string ClientKey { get; set; }
    public string ClientSecret { get; set; }
    public bool HasSecret { get; set; }
}
