# DXP Content Transfer

**Empower your editors to move content across environments with confidence.**

DXP Content Transfer is a specialized tool for Optimizely CMS 12 that removes the "developer bottleneck" when syncing content between environments such as Integration, Preproduction, Production and UAT. Editors can now "push" pages, blocks, and media directly from the CMS sidebar without requiring database backups or manual recreation.

---

## Key Benefits

*   **Editor-Driven Control:** Transfer content trees directly from the Assets panel. No deployment pipelines or technical requests required.
*   **Safe & Predictable:** A mandatory "Pre-Check" phase generates a detailed plan, showing exactly what will be created, updated, or skipped before a single byte is written to the target.
*   **Zero-Orphan Logic:** The tool intelligently resolves dependencies. When you move a page, it automatically finds and moves the specific blocks and images used on that page.
*   **Smart Link Correction:** Links within rich text and images are automatically updated to work correctly on the target environment, handling the different internal IDs seamlessly.
*   **Hierarchy Awareness:** Maintain your site structure. If a parent page doesn't exist on the target, the tool helps you find the right place for it or places it safely under the site root.
*   **Choose Where It Lands:** The **Place Under** picker shows where the content will go on the target, and lets you browse the target's page tree to put it somewhere else.
*   **Automated Placeholders:** If a page references something that hasn't been transferred yet, the tool handles it gracefully by applying the link later or using a placeholder so the transfer doesn't fail.

---

## Simple Workflow

1.  **Select Target:** Choose your destination environment (e.g., Preproduction) and decide if you want the content to arrive as a **Published** version or a **Draft**.
2.  **Choose Location (optional):** **Place Under** shows the automatic location on the target. To override it, pick a different page from the target's tree; **Reset to Automatic Location** undoes this. Only the page you are transferring moves; its subpages keep their structure beneath it.
3.  **Plan:** Click **Check Transfer Plan**. The tool crawls your content tree and displays an expandable list of everything it needs to move.
4.  **Transfer:** Review the badges (`block`, `image`, `inline`, etc.). Once satisfied, click **Confirm & Transfer**.
5.  **Verify:** Watch the real-time progress. Once complete, use the hierarchical result view to click directly through to the new content on the target environment.

---

## Technical Requirements & Installation

### Requirements
*   **Optimizely CMS 12** on **.NET 10**. Version 1.1 and later target .NET 10 only; sites on .NET 8 should stay on version 1.0.
*   **Content Management API** and **Content Delivery API** must be enabled on both source and target environments.
*   An **OpenID Connect client** (`client_credentials`) on each source and target environment, allowed both the `epi_content_management` and `epi_content_delivery` scopes.

### Installation
1.  Install the NuGet package: `dotnet add package MP.DxpContentTransfer`
2.  Register the service in `Startup.cs`: `services.AddDxpContentTransfer();`
3.  Ensure your `module.config` in the host project points to the `DxpContentTransfer` assembly.

---

## Setup & Permissions

Once installed, navigate to **Admin › Config › Tool Settings › DXP Content Transfer** to open the settings page.

The settings page has two parts:

*   **Source:** the environment you are on. Its base URL is detected automatically, so you only enter its client key and secret.
*   **Targets:** the environments you can transfer to. Click **+ Add target environment** for each one and give it a unique name.

Each target has these fields:

| Field | Description |
|---|---|
| Name | The name editors see when choosing a destination, e.g. `Preproduction` |
| Base URL | The root URL of the environment, e.g. `https://mysite-integration.dxcloud.episerver.net` |
| Client Key | The OAuth2 `client_id` for that environment |
| Client Secret | The OAuth2 `client_secret` for that environment |

Use **Test connection** to check each environment before saving. Saved secrets are never shown again; leave the field blank to keep the saved one. If you change a client key, enter its secret again.

### Upgrading to 1.1
1.  Move the host site to .NET 10 first. Version 1.1 will not install on a .NET 8 site.
2.  No settings changes are needed. The **Place Under** picker reads the target's page tree over the Content Delivery API, using the `epi_content_delivery` scope that 1.0 already requires.

### Upgrading to 1.0
1.  Allow the `epi_content_delivery` scope, as well as `epi_content_management`, on the OpenID Connect client of every source and target environment. Without it, the environment may refuse to issue a token and transfers will fail.
2.  Open the settings page on each site and check the source credentials and targets. Existing Integration, Preproduction and Production settings are carried over, and are converted to the new format when you save.
3.  Click **Test connection** for each environment, then **Save Settings**.

### Permissions

| Action | Required role |
|---|---|
| Use the transfer gadget | Any authenticated CMS user |
| Open the settings page | `CmsAdmins`, `Administrators` or `WebAdmins` |

---

## How it Handles Content

While the tool is easy to use, it performs complex operations under the hood to ensure integrity:

*   **Recursive Discovery:** It doesn't just move the page; it finds every block in every Content Area, and every block inside those blocks, transferring them in the correct order.
*   **Asset Management:** Images stored "For This Page" are moved into the equivalent folder on the target environment. Global assets are placed in their matching folder paths, which are created automatically if they don't exist.
*   **Link Integrity:** The tool scans for "Permanent Links" (the ones that look like `/link/guid.aspx`) and ensures they point to the new IDs on the target site.
*   **Safety First:** Transfers are performed via standard Optimizely APIs, ensuring that all CMS validation rules and content type requirements are respected.

---

## Known Limitations

*   **Unpublished content:** Only published pages can be the root of a transfer, and unpublished children are skipped. Choose **Draft** if you want the transferred content to arrive as a draft on the target.
*   **Content types:** Every page and block type used by the transferred content must be deployed (via code) on the target environment. If one is missing, the Content Management API rejects the write with a 400 error.
*   **Sort order:** The Content Management API has no way to set a sort index. The tool keeps the order of child pages by creating them in sequence, but cannot set it explicitly.
*   **Placeholders:** When a required property points at content that hasn't been transferred yet, the tool fills it with a placeholder so the transfer can finish. Editors should review placeholder content afterwards.

---

## Logging

Detailed logs are available for troubleshooting, recording every decision made during a transfer.

| Logger | What it logs |
|---|---|
| `DxpContentTransfer.Services.CmaClient` | Every CMA/CDV request and response (method, URL, body) |
| `DxpContentTransfer.Services.ContentTransferService` | Transfer decisions, dependency resolution, deferred patches, placeholders |
| `DxpContentTransfer.Services.EnvironmentTokenService` | Token acquisition (the client secret is redacted) |

Warnings, such as a destination tree that couldn't be loaded, are always logged. Full request and response bodies are logged when `Debug` is enabled for these loggers; there is no separate setting. For example, in `appsettings.json`:

```json
{
  "Logging": {
    "LogLevel": {
      "DxpContentTransfer.Services": "Debug"
    }
  }
}
```

The package doesn't set up its own log file; entries go wherever the host site's logging configuration writes them.

---

*Developed for the Optimizely DXP Community.*
