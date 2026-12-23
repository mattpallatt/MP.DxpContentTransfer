using DxpContentTransfer.Services;
using Xunit;

namespace DxpContentTransfer.Tests;

public class DestinationTreeTests
{
    // Shape of a real CDV v3 "content/{root}/children/" response (names and guids replaced).
    private const string RootChildrenJson = """
        [
          { "contentLink": { "id": 2, "guidValue": "11111111-1111-1111-1111-111111111111" }, "name": "Recycle Bin",
            "contentType": ["Page", "SysRecycleBin"] },
          { "contentLink": { "id": 3, "guidValue": "22222222-2222-2222-2222-222222222222" }, "name": "For All Sites",
            "contentType": ["Folder", "SysContentFolder"] },
          { "contentLink": { "id": 4, "guidValue": "33333333-3333-3333-3333-333333333333" }, "name": "Content Assets",
            "contentType": ["Folder", "SysContentFolder"] },
          { "contentLink": { "id": 5, "guidValue": "44444444-4444-4444-4444-444444444444" }, "name": "Example Start",
            "contentType": ["Page", "StartPage"] }
        ]
        """;

    [Fact]
    public void ExtractChildNodes_keeps_pages_and_drops_recycle_bin_and_folders()
    {
        var nodes = ContentTransferService.ExtractChildNodes(RootChildrenJson);

        var only = Assert.Single(nodes);
        Assert.Equal(Guid.Parse("44444444-4444-4444-4444-444444444444"), only.key);
        Assert.Equal("Example Start", only.name);
    }

    [Fact]
    public void ExtractChildNodes_skips_items_without_contentType()
    {
        const string json = """[{ "contentLink": { "guidValue": "55555555-5555-5555-5555-555555555555" }, "name": "No type" }]""";
        Assert.Empty(ContentTransferService.ExtractChildNodes(json));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"error\":\"unauthorized\"}")]
    public void ExtractChildNodes_returns_empty_for_unusable_bodies(string body)
    {
        Assert.Empty(ContentTransferService.ExtractChildNodes(body));
    }
}
