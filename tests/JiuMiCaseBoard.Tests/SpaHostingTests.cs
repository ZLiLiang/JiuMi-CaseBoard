using System.Net;
using JiuMiCaseBoard.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;

namespace JiuMiCaseBoard.Tests;

public class SpaHostingTests
{
    [Fact]
    public async Task ServesStaticSpaIndex_AndFallsBackForClientRoutes_WhileReturning404ForUnknownApiRoutes()
    {
        var tempWebRoot = Path.Combine(Path.GetTempPath(), $"jiumi-webroot-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempWebRoot);
        const string sentinelHtml = "<!doctype html><html><body><div id=\"root\">JiuMi-SPA</div></body></html>";
        await File.WriteAllTextAsync(Path.Combine(tempWebRoot, "index.html"), sentinelHtml);

        try
        {
            using var factory = new CaseBoardTestFactory()
                .WithWebHostBuilder(b => b.UseWebRoot(tempWebRoot));
            using var client = factory.CreateClient();

            var rootResp = await client.GetAsync("/");
            Assert.Equal(HttpStatusCode.OK, rootResp.StatusCode);
            var rootBody = await rootResp.Content.ReadAsStringAsync();
            Assert.Contains("JiuMi-SPA", rootBody);

            var clientRouteResp = await client.GetAsync("/cases/42/ocr");
            Assert.Equal(HttpStatusCode.OK, clientRouteResp.StatusCode);
            var clientRouteBody = await clientRouteResp.Content.ReadAsStringAsync();
            Assert.Contains("JiuMi-SPA", clientRouteBody);

            var unknownApiResp = await client.GetAsync("/api/does-not-exist");
            Assert.Equal(HttpStatusCode.NotFound, unknownApiResp.StatusCode);
        }
        finally
        {
            Directory.Delete(tempWebRoot, recursive: true);
        }
    }
}
