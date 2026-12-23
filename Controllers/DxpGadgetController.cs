using DxpContentTransfer.Models;
using DxpContentTransfer.Services;
using EPiServer;
using EPiServer.Core;
using EPiServer.Shell.ViewComposition;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DxpContentTransfer.Controllers;

[Authorize]
[Route("dxp-content-transfer")]
[IFrameComponent(
    Url = "/dxp-content-transfer/gadget",
    Title = "DXP Content Transfer",
    Description = "Transfer content to another DXP environment",
    Categories = "content",
    PlugInAreas = "/episerver/cms/assets",
    ReloadOnContextChange = true)]
public class DxpGadgetController : Controller
{
    private readonly IDxpSettingsService _settingsService;
    private readonly IContentLoader _contentLoader;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public DxpGadgetController(
        IDxpSettingsService settingsService,
        IContentLoader contentLoader,
        IHttpContextAccessor httpContextAccessor)
    {
        _settingsService = settingsService;
        _contentLoader = contentLoader;
        _httpContextAccessor = httpContextAccessor;
    }

    [HttpGet]
    [Route("gadget")]
    public IActionResult Index([FromQuery(Name = "id")] string contentId)
    {
        var settings = _settingsService.Get();
        var currentHost = _httpContextAccessor.HttpContext?.Request.Host.Host ?? string.Empty;
        var currentEnv = string.IsNullOrEmpty(currentHost) ? null : currentHost;

        var (contentName, isPage, isPublished, languages) = ResolveContentInfo(contentId);

        var availableTargets = settings.Targets
            .Where(e => e.IsConfigured && !DxpTransferSettings.SameHost(e.BaseUrl, currentHost))
            .ToList();

        var model = new GadgetViewModel
        {
            ContentId = contentId,
            ContentName = contentName,
            CurrentEnvironmentName = currentEnv ?? "Unknown",
            AvailableTargets = availableTargets,
            IsSettingsConfigured = settings.GetSource(RequestBaseUrl())?.IsConfigured == true && settings.Targets.Any(e => e.IsConfigured),
            IsPageContent = isPage,
            IsPublished = isPublished,
            AvailableLanguages = languages
        };

        return View("~/Views/DxpGadget/Index.cshtml", model);
    }

    private string RequestBaseUrl()
    {
        var req = _httpContextAccessor.HttpContext?.Request;
        return req == null ? string.Empty : $"{req.Scheme}://{req.Host}";
    }

    private (string name, bool isPage, bool isPublished, List<LanguageOption> languages) ResolveContentInfo(string contentId)
    {
        if (string.IsNullOrWhiteSpace(contentId))
            return ("(no page selected)", false, false, new());

        var reference = ContentReferenceParser.Parse(contentId);
        if (ContentReference.IsNullOrEmpty(reference))
            return (contentId, false, false, new());

        try
        {
            var content = _contentLoader.Get<IContent>(reference);
            var isPage = content is PageData;
            var isPublished = !(content is IVersionable v) || v.Status == VersionStatus.Published;
            var languages = new List<LanguageOption>();
            if (content is ILocalizable loc && loc.ExistingLanguages != null)
            {
                var masterCode = loc.MasterLanguage?.Name;
                foreach (var culture in loc.ExistingLanguages)
                    languages.Add(new LanguageOption
                    {
                        Code = culture.Name,
                        DisplayName = culture.EnglishName,
                        IsMaster = string.Equals(culture.Name, masterCode, StringComparison.OrdinalIgnoreCase)
                    });
                // Pin the master language first so the picker lists it at the top.
                languages = languages.OrderByDescending(l => l.IsMaster).ToList();
            }
            return (content?.Name ?? contentId, isPage, isPublished, languages);
        }
        catch
        {
            return (contentId, false, false, new());
        }
    }
}
