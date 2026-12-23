using DxpContentTransfer.Models;
using DxpContentTransfer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DxpContentTransfer.Controllers;

[Authorize(Roles = "CmsAdmins,Administrators,WebAdmins")]
[Route("~/EPiServer/DxpContentTransfer/Admin")]
public class DxpSettingsController : Controller
{
    private static readonly bool _isCms13 =
        typeof(EPiServer.Core.ContentReference).Assembly.GetName().Version?.Major >= 13;

    private readonly IDxpSettingsService _settingsService;
    private readonly IEnvironmentHealthService _healthService;

    public DxpSettingsController(IDxpSettingsService settingsService, IEnvironmentHealthService healthService)
    {
        _settingsService = settingsService;
        _healthService = healthService;
    }

    [HttpGet]
    [Route("Settings")]
    public IActionResult Index()
    {
        Response.Headers.XFrameOptions = "SAMEORIGIN";
        return SettingsView(MapToViewModel(_settingsService.Get()));
    }

    [HttpPost]
    [Route("Settings")]
    [ValidateAntiForgeryToken]
    public IActionResult Save(SettingsViewModel model)
    {
        var existing = _settingsService.Get();
        var baseUrl = RequestBaseUrl();
        try
        {
            // Rows the user added but left empty are dropped; names must be present and unique.
            var targets = (model.Targets ?? new())
                .Where(t => !string.IsNullOrWhiteSpace(t.Name) || !string.IsNullOrWhiteSpace(t.BaseUrl) ||
                            !string.IsNullOrWhiteSpace(t.ClientKey) || !string.IsNullOrWhiteSpace(t.ClientSecret))
                .Select(t => new DxpEnvironmentConfig
                {
                    Name = t.Name?.Trim(),
                    BaseUrl = t.BaseUrl?.Trim(),
                    ClientKey = t.ClientKey?.Trim(),
                    ClientSecret = KeepIfBlank(t.ClientSecret, t.ClientKey, existing.FindTarget(t.Name?.Trim()))
                })
                .ToList();

            if (targets.Any(t => string.IsNullOrWhiteSpace(t.Name)))
                throw new InvalidOperationException("Every target environment needs a name.");
            var dupe = targets.GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (dupe != null)
                throw new InvalidOperationException($"Target name '{dupe.Key}' is used more than once.");

            var settings = new DxpTransferSettings
            {
                SourceClientKey = model.SourceClientKey?.Trim(),
                SourceClientSecret = KeepIfBlank(model.SourceClientSecret, model.SourceClientKey, existing.GetSource(baseUrl))
            };
            settings.SetTargets(targets);

            _settingsService.Save(settings);

            var saved = MapToViewModel(settings);
            saved.Saved = true;
            return SettingsView(saved);
        }
        catch (Exception ex)
        {
            model.ErrorMessage = $"Failed to save settings: {ex.Message}";
        }

        // Failed save: re-show what was posted (secrets are never echoed back), keeping the "saved" hints.
        model.SourceName = Request.Host.Host;
        model.SourceBaseUrl = baseUrl;
        model.SourceClientSecret = null;
        model.SourceHasSecret = !string.IsNullOrEmpty(existing.GetSource(baseUrl)?.ClientSecret);
        foreach (var t in model.Targets ?? new())
        {
            t.HasSecret = !string.IsNullOrEmpty(existing.FindTarget(t.Name?.Trim())?.ClientSecret);
            t.ClientSecret = null;
        }
        return SettingsView(model);
    }

    // Diagnostic probe for the "Test connection" button. Tests the credentials currently in the form
    // (not the saved ones), so editors can verify before saving. A blank secret means "use the saved one",
    // but only when the base URL and client key match the saved entry, so a saved secret can never be
    // sent to a URL the admin just typed in.
    [HttpPost]
    [Route("TestConnection")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TestConnection(string environment, string baseUrl, string clientKey, string clientSecret)
    {
        var secret = clientSecret?.Trim();
        if (string.IsNullOrEmpty(secret))
        {
            var settings = _settingsService.Get();
            var saved = string.Equals(environment, "Source", StringComparison.OrdinalIgnoreCase)
                ? settings.GetSource(RequestBaseUrl())
                : settings.FindTarget(environment);
            if (saved != null &&
                string.Equals(saved.ClientKey, clientKey?.Trim(), StringComparison.Ordinal) &&
                string.Equals(saved.BaseUrl?.TrimEnd('/'), baseUrl?.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
                secret = saved.ClientSecret;
        }

        var config = new DxpEnvironmentConfig
        {
            Name = environment,
            BaseUrl = baseUrl?.Trim(),
            ClientKey = clientKey?.Trim(),
            ClientSecret = secret
        };
        var result = await _healthService.CheckAsync(config);
        return Json(new { ok = result.Ok, message = result.Message });
    }

    // Blank posted secret = keep the stored one, but only if the client key is unchanged (a new key needs its own secret).
    private static string KeepIfBlank(string posted, string postedKey, DxpEnvironmentConfig saved)
    {
        if (!string.IsNullOrWhiteSpace(posted)) return posted.Trim();
        return saved != null && string.Equals(saved.ClientKey, postedKey?.Trim(), StringComparison.Ordinal)
            ? saved.ClientSecret
            : null;
    }

    private IActionResult SettingsView(SettingsViewModel model)
    {
        // CMS 13: shell-aware view that includes the navigation bundle so the sidebar remains visible.
        // CMS 12: standalone HTML displayed inside the AdminInit.js iframe overlay — no platform nav
        //         markup so the admin chrome doesn't render twice inside the iframe.
        var view = _isCms13
            ? "~/Views/DxpSettings/Index13.cshtml"
            : "~/Views/DxpSettings/Index.cshtml";
        return View(view, model);
    }

    private SettingsViewModel MapToViewModel(DxpTransferSettings settings)
    {
        var baseUrl = RequestBaseUrl();
        var source = settings.GetSource(baseUrl);
        return new()
        {
            SourceName = Request.Host.Host,
            SourceBaseUrl = baseUrl,
            SourceClientKey = source?.ClientKey,
            SourceHasSecret = !string.IsNullOrEmpty(source?.ClientSecret),
            // A target pointing at this very site is meaningless (and is where a legacy source entry lands).
            Targets = settings.Targets
                .Where(t => !DxpTransferSettings.SameHost(t.BaseUrl, baseUrl))
                .Select(t => new TargetEditModel
                {
                    Name = t.Name,
                    BaseUrl = t.BaseUrl,
                    ClientKey = t.ClientKey,
                    HasSecret = !string.IsNullOrEmpty(t.ClientSecret)
                })
                .ToList()
        };
    }

    private string RequestBaseUrl() => $"{Request.Scheme}://{Request.Host}";
}
