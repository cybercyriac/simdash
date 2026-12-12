using Microsoft.AspNetCore.Http;
using SimDash.Web;

namespace SimDash.Tests;

public class OriginCheckTests
{
    private static HttpRequest Request(string host, string? origin, bool https = false)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Host = new HostString(host);
        ctx.Request.Scheme = https ? "https" : "http";
        if (origin is not null) ctx.Request.Headers.Origin = origin;
        return ctx.Request;
    }

    [Theory]
    [InlineData("192.168.1.20:8080", null)]                          // sin Origin: no es un navegador
    [InlineData("192.168.1.20:8080", "http://192.168.1.20:8080")]    // la web del móvil
    [InlineData("localhost:8080", "http://LOCALHOST:8080")]
    public void Own_page_is_allowed(string host, string? origin) => Assert.True(OriginCheck.IsAllowed(Request(host, origin)));

    [Fact]
    public void Https_page_on_its_port_is_allowed() =>
        Assert.True(OriginCheck.IsAllowed(Request("192.168.1.20:8443", "https://192.168.1.20:8443", https: true)));

    [Theory]
    [InlineData("localhost:8080", "https://evil.example")]           // una web cualquiera abierta en el PC
    [InlineData("localhost:8080", "http://localhost:3000")]          // otro puerto, otra web
    [InlineData("192.168.1.20:8080", "null")]                        // iframe con sandbox, file://
    [InlineData("192.168.1.20:8080", "chrome-extension://abc")]
    public void Foreign_pages_are_rejected(string host, string origin) => Assert.False(OriginCheck.IsAllowed(Request(host, origin)));
}

public class StaticFilesTests
{
    [Fact]
    public async Task Web_folder_does_not_serve_files_outside_it()
    {
        var root = Directory.CreateTempSubdirectory("simdash-web-");
        var outside = Path.Combine(Path.GetTempPath(), $"simdash-secret-{Guid.NewGuid():N}.txt");
        try
        {
            var web = Directory.CreateDirectory(Path.Combine(root.FullName, "web"));
            File.WriteAllText(Path.Combine(web.FullName, "index.html"), "<p>ok</p>");
            File.WriteAllText(outside, "secret");
            var files = new StaticFiles(web.FullName);

            Assert.True(await Serve(files, "/index.html"));
            Assert.False(await Serve(files, "/" + outside.Replace('\\', '/')));   // «/C:/…/secret.txt» o «//tmp/…»
            Assert.False(await Serve(files, "/../" + Path.GetFileName(outside)));
            Assert.False(await Serve(files, "/" + Path.GetRelativePath(web.FullName, outside).Replace('\\', '/')));
        }
        finally
        {
            root.Delete(true);
            File.Delete(outside);
        }
    }

    private static async Task<bool> Serve(StaticFiles files, string path)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Path = path;
        ctx.Response.Body = new MemoryStream();
        return await files.TryServeAsync(ctx);
    }
}
