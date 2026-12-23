using System.Text.Json;
using EPiServer.Data;
using EPiServer.Data.Dynamic;

namespace DxpContentTransfer.Models;

[EPiServerDataStore(AutomaticallyRemapStore = true)]
public class DxpTransferSettings : IDynamicData
{
    public Identity Id { get; set; }

    // Flat string properties — DDS stores these reliably.
    // The source is the environment this site runs on; its base URL is detected per request.
    public string SourceClientKey { get; set; }
    public string SourceClientSecret { get; set; }

    // Targets are a JSON-serialised List<DxpEnvironmentConfig> (a nested list isn't reliable in DDS).
    public string TargetsJson { get; set; }

    // Legacy fixed environments. Read only to migrate old settings; cleared on the next save.
    public string IntegrationBaseUrl { get; set; }
    public string IntegrationClientKey { get; set; }
    public string IntegrationClientSecret { get; set; }
    public string PreproductionBaseUrl { get; set; }
    public string PreproductionClientKey { get; set; }
    public string PreproductionClientSecret { get; set; }
    public string ProductionBaseUrl { get; set; }
    public string ProductionClientKey { get; set; }
    public string ProductionClientSecret { get; set; }
    public string UatBaseUrl { get; set; }
    public string UatClientKey { get; set; }
    public string UatClientSecret { get; set; }

    // Computed getter only (no setter, so DDS skips it). Built once and cached; the flat strings
    // are fully populated before any consumer reads it.
    private List<DxpEnvironmentConfig> _targets;
    public IReadOnlyList<DxpEnvironmentConfig> Targets => _targets ??= LoadTargets();

    public void SetTargets(IEnumerable<DxpEnvironmentConfig> targets)
    {
        var list = targets.ToList();
        TargetsJson = JsonSerializer.Serialize(list);
        _targets = list;
        ClearLegacy();
    }

    // Source credentials plus the base URL detected from the current request.
    // shortcut: until the first save after upgrading, a legacy entry matching this host stands in for the source.
    public DxpEnvironmentConfig GetSource(string baseUrl)
    {
        if (!string.IsNullOrWhiteSpace(SourceClientKey))
            return new() { Name = "Source", BaseUrl = baseUrl, ClientKey = SourceClientKey, ClientSecret = SourceClientSecret };

        var legacy = LegacyEnvironments().FirstOrDefault(e => SameHost(e.BaseUrl, baseUrl));
        return legacy == null ? null
            : new() { Name = "Source", BaseUrl = baseUrl, ClientKey = legacy.ClientKey, ClientSecret = legacy.ClientSecret };
    }

    public DxpEnvironmentConfig FindTarget(string name) =>
        Targets.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

    public static bool SameHost(string baseUrl, string hostOrUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(hostOrUrl)) return false;
        var host = Uri.TryCreate(hostOrUrl, UriKind.Absolute, out var u) ? u.Host : hostOrUrl;
        return Uri.TryCreate(baseUrl, UriKind.Absolute, out var b) &&
               string.Equals(b.Host, host, StringComparison.OrdinalIgnoreCase);
    }

    private List<DxpEnvironmentConfig> LoadTargets()
    {
        if (!string.IsNullOrWhiteSpace(TargetsJson))
        {
            try { return JsonSerializer.Deserialize<List<DxpEnvironmentConfig>>(TargetsJson) ?? new(); }
            catch (JsonException) { return new(); }
        }
        return LegacyEnvironments().ToList();
    }

    private IEnumerable<DxpEnvironmentConfig> LegacyEnvironments()
    {
        var all = new[]
        {
            new DxpEnvironmentConfig { Name = "Integration", BaseUrl = IntegrationBaseUrl, ClientKey = IntegrationClientKey, ClientSecret = IntegrationClientSecret },
            new DxpEnvironmentConfig { Name = "Preproduction", BaseUrl = PreproductionBaseUrl, ClientKey = PreproductionClientKey, ClientSecret = PreproductionClientSecret },
            new DxpEnvironmentConfig { Name = "Production", BaseUrl = ProductionBaseUrl, ClientKey = ProductionClientKey, ClientSecret = ProductionClientSecret },
            new DxpEnvironmentConfig { Name = "Uat", BaseUrl = UatBaseUrl, ClientKey = UatClientKey, ClientSecret = UatClientSecret },
        };
        return all.Where(e => !string.IsNullOrWhiteSpace(e.BaseUrl));
    }

    private void ClearLegacy()
    {
        IntegrationBaseUrl = IntegrationClientKey = IntegrationClientSecret = null;
        PreproductionBaseUrl = PreproductionClientKey = PreproductionClientSecret = null;
        ProductionBaseUrl = ProductionClientKey = ProductionClientSecret = null;
        UatBaseUrl = UatClientKey = UatClientSecret = null;
    }
}
