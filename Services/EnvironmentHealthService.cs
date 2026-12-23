using System.Net.Http.Headers;
using System.Text.Json;
using DxpContentTransfer.Models;
using EPiServer;
using EPiServer.Core;
using EPiServer.Web;
using Microsoft.Extensions.Logging;

namespace DxpContentTransfer.Services;

public sealed class EnvironmentHealthService : IEnvironmentHealthService
{
    private static readonly string[] RequiredScopes = ["epi_content_management", "epi_content_delivery"];

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IContentLoader _contentLoader;
    private readonly ILogger<EnvironmentHealthService> _logger;

    public EnvironmentHealthService(IHttpClientFactory httpClientFactory, IContentLoader contentLoader, ILogger<EnvironmentHealthService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _contentLoader = contentLoader;
        _logger = logger;
    }

    public async Task<EnvironmentHealthResult> CheckAsync(DxpEnvironmentConfig config)
    {
        if (config == null || !config.IsConfigured)
            return EnvironmentHealthResult.Fail("Enter Base URL, Client Key and Client Secret first.");
        if (!Uri.TryCreate(config.BaseUrl, UriKind.Absolute, out _))
            return EnvironmentHealthResult.Fail("Base URL must be an absolute URL, e.g. https://example.com.");

        // Resolved before the first await: content loading is DB-backed and has thread affinity.
        var probeGuid = GetStartPageGuid() ?? Guid.NewGuid();

        var client = _httpClientFactory.CreateClient();

        // 1. OAuth2 client_credentials token — the definitive credentials + scope check. A failure
        //    here is the CORS-500 / bad-secret / token-endpoint-missing class of problem.
        string token, grantedScope;
        try
        {
            var tokenUrl = $"{config.BaseUrl.TrimEnd('/')}/api/episerver/connect/token";
            var form = new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = config.ClientKey,
                ["client_secret"] = config.ClientSecret,
                ["scope"] = "epi_content_management epi_content_delivery"
            };
            using var resp = await client.PostAsync(tokenUrl, new FormUrlEncodedContent(form));
            var body = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
                return EnvironmentHealthResult.Fail($"Token request failed ({(int)resp.StatusCode}). {SummariseError(body)}");

            using var doc = JsonDocument.Parse(body);
            token = doc.RootElement.TryGetProperty("access_token", out var at) ? at.GetString() : null;
            grantedScope = doc.RootElement.TryGetProperty("scope", out var sc) ? sc.GetString() : null;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Health check token step failed for {Env}", config.Name);
            return EnvironmentHealthResult.Fail($"Could not reach the token endpoint at {config.BaseUrl.TrimEnd('/')}/api/episerver/connect/token — {ex.Message}");
        }

        if (string.IsNullOrEmpty(token))
            return EnvironmentHealthResult.Fail("The token endpoint responded but returned no access_token.");

        // Some servers echo the granted scope; if present and missing our scope, that's the 403 root cause.
        if (!string.IsNullOrEmpty(grantedScope))
        {
            var granted = grantedScope.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var missing = RequiredScopes
                .FirstOrDefault(required => !granted.Contains(required));
            if (missing != null)
                return EnvironmentHealthResult.Fail(
                    $"Authenticated, but the '{missing}' scope was not granted (got '{grantedScope}'). Add it to the OpenID Connect application's allowed scopes.");
        }

        // 2. Confirm the Content Management API responds to an authenticated call. We GET the local site's
        //    start page GUID (a random GUID if that can't be resolved). GUIDs are stable across
        //    environments, so a healthy CMA answers 200, or 404 (content-not-found) if the target
        //    doesn't have it, exactly as during a real transfer. So a 404 here is SUCCESS, not failure. The only thing it can't tell us by
        //    status alone is "registered API said not-found" vs "no such route" — both 404. We separate
        //    those by the response shape: a real API emits a JSON/problem body, a bare framework 404 doesn't.
        //    (We never hard-fail on a 404: a working environment produces one.)
        int status;
        string contentType, probeBody, authChallenge;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, CmaClient.ManagementUrl(config.BaseUrl, probeGuid));
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            req.Headers.Accept.ParseAdd("application/json");
            using var resp = await client.SendAsync(req);
            status = (int)resp.StatusCode;
            contentType = resp.Content.Headers.ContentType?.MediaType ?? "";
            authChallenge = string.Join("; ", resp.Headers.WwwAuthenticate.Select(h => h.ToString()));
            probeBody = await resp.Content.ReadAsStringAsync();
        }
        catch (Exception ex)
        {
            return EnvironmentHealthResult.Fail($"Token acquired, but the Content Management API call failed — {ex.Message}");
        }

        _logger.LogDebug("Health check CMA probe for {Env}: {Status} content-type='{ContentType}' www-authenticate='{Challenge}'", config.Name, status, contentType, authChallenge);

        if (status == 401)
            return EnvironmentHealthResult.Fail(
                $"{Explain401(authChallenge, probeBody, grantedScope)} Client Key used: '{config.ClientKey}'.");
        if (status == 403)
            return EnvironmentHealthResult.Fail($"Token acquired, but it is not authorized for the Content Management API (403). Check the 'epi_content_management' scope on the application. {DescribeChallenge(authChallenge, probeBody)}");
        if (status is >= 200 and < 300)
            return EnvironmentHealthResult.Pass("Connection OK — token granted, and the Content Management API is reachable.");
        if (status == 404)
        {
            // Registered API not-found (JSON body) ⇒ confident OK. Bare framework 404 ⇒ still OK
            // (token + scope are proven), but flag the small chance the API isn't registered.
            var apiAnswered = contentType.Contains("json", StringComparison.OrdinalIgnoreCase) || LooksLikeJson(probeBody);
            return apiAnswered
                ? EnvironmentHealthResult.Pass("Connection OK — token granted with the content-management scope, and the Content Management API is reachable.")
                : EnvironmentHealthResult.Pass("Token and scope OK. The probe returned a bare 404 — almost certainly fine, but if transfers fail with 404, confirm services.AddContentManagementApi(...) is registered on this environment.");
        }
        return EnvironmentHealthResult.Fail($"Token OK, but the Content Management API returned {status}.");
    }

    // The current site's start page GUID: GUIDs are stable across environments, so the probe hits
    // content that normally exists on the target. Null (fall back to a random GUID) if unavailable.
    private Guid? GetStartPageGuid()
    {
        try
        {
            var startRef = SiteDefinition.Current?.StartPage ?? ContentReference.StartPage;
            if (ContentReference.IsNullOrEmpty(startRef)) return null;
            return _contentLoader.Get<IContent>(startRef).ContentGuid;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not resolve start page GUID for the health probe");
            return null;
        }
    }

    // A 401 from the CMA means one of three different things; say which so it needn't be decoded.
    private static string Explain401(string challenge, string body, string grantedScope)
    {
        var detail = DescribeChallenge(challenge, body);
        if (challenge != null && challenge.Contains("insufficient_scope", StringComparison.OrdinalIgnoreCase))
            return $"Token acquired, but it lacks the scope the Content Management API requires (401 insufficient_scope). " +
                   $"Allow 'epi_content_management' on this client in CMS Admin > API Authorization. Token response scope: '{grantedScope ?? "(none returned)"}'. {detail}";
        if (challenge != null && challenge.Contains("invalid_token", StringComparison.OrdinalIgnoreCase))
            return $"Token acquired, but the Content Management API could not validate it (401 invalid_token). " +
                   $"Usually a signing/encryption certificate mismatch on that environment. {detail}";
        if (string.IsNullOrWhiteSpace(challenge) && LooksLikeJson(body))
            return $"Token and scope accepted, but this client has no access rights on the content probed (401 Forbidden). " +
                   $"Grant the client's identity read/create/change/publish rights in CMS Admin > Set Access Rights. {detail}";
        return $"Token acquired, but the Content Management API rejected it (401). {detail}";
    }

    // The server's own reason for refusing the token (OpenIddict puts it in WWW-Authenticate).
    private static string DescribeChallenge(string challenge, string body)
    {
        if (!string.IsNullOrWhiteSpace(challenge)) return $"Server said: {challenge}";
        return string.IsNullOrWhiteSpace(body) ? "The server gave no reason." : $"Server said: {SummariseError(body)}";
    }

    private static bool LooksLikeJson(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return false;
        var c = body.TrimStart()[0];
        return c is '{' or '[';
    }

    private static string SummariseError(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "No response body.";
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var error = root.TryGetProperty("error", out var e) ? e.GetString() : null;
            var desc = root.TryGetProperty("error_description", out var d) ? d.GetString() : null;
            if (!string.IsNullOrEmpty(error) || !string.IsNullOrEmpty(desc))
                return string.Join(": ", new[] { error, desc }.Where(s => !string.IsNullOrEmpty(s)));
        }
        catch { /* not JSON — fall through to the trimmed raw body */ }
        return body.Length > 200 ? body[..200] + "…" : body;
    }
}
