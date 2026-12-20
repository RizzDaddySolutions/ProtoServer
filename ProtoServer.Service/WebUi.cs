using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Net.Http.Headers;
using ProtoServer.Core;

namespace ProtoServer.Service;

/// <summary>
/// The web interface: the desktop UI compiled for the browser (ProtoServer.Web), served from the <c>wwwroot</c> folder
/// next to the service. Opening the service's address in a browser shows the same window as the desktop app, signed in
/// with an API key and talking to this service's REST API. The files are public (they are the app, not data); every
/// API call they make is authenticated like any other client's.
/// </summary>
public static class WebUi
{
    /// <summary>The published web app: PROTOSERVER_WEB_ROOT, or <c>wwwroot</c> beside the service executable.</summary>
    public static string Root => ProductEnvironment.Get("WEB_ROOT") is { Length: > 0 } root
        ? Path.GetFullPath(root)
        : Path.Combine(AppContext.BaseDirectory, "wwwroot");

    /// <summary>True when the web interface is turned on and its files are present.</summary>
    public static bool IsAvailable(ServiceSettings settings) => settings.WebUi && File.Exists(Path.Combine(Root, "index.html"));

    /// <summary>Paths that belong to the API and the service itself, never to the web app.</summary>
    public static bool IsServicePath(PathString path) =>
        path.StartsWithSegments("/api") || path.StartsWithSegments("/health") || path.StartsWithSegments("/openapi");

    private static readonly FileExtensionContentTypeProvider Types = CreateTypes();

    private static FileExtensionContentTypeProvider CreateTypes()
    {
        var types = new FileExtensionContentTypeProvider();
        types.Mappings[".wasm"] = "application/wasm";
        types.Mappings[".dat"] = "application/octet-stream";   // ICU data
        types.Mappings[".blat"] = "application/octet-stream";
        types.Mappings[".webcil"] = "application/octet-stream";
        types.Mappings[".pdb"] = "application/octet-stream";
        types.Mappings[".map"] = "application/json";
        types.Mappings[".js"] = "text/javascript";
        types.Mappings[".mjs"] = "text/javascript";
        return types;
    }

    /// <summary>Serves the web app's files (GET/HEAD outside the API), with the build's pre-compressed copies when the browser takes them.</summary>
    public static IApplicationBuilder UseWebUi(this IApplicationBuilder app, string root)
    {
        root = Path.GetFullPath(root);
        return app.Use(async (context, next) =>
        {
            var request = context.Request;
            if (!(HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)) || IsServicePath(request.Path))
            {
                await next(context);
                return;
            }

            var relative = request.Path.Value is null or "/" ? "index.html" : Uri.UnescapeDataString(request.Path.Value.TrimStart('/'));
            var full = Path.GetFullPath(Path.Combine(root, relative));
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(full)
                || !Types.TryGetContentType(full, out var contentType))
            {
                await next(context);
                return;
            }

            // Pre-compressed copies (.br, .gz) are written by the web app's publish.
            var send = full;
            var accept = request.Headers.AcceptEncoding.ToString();
            string? encoding = null;
            if (accept.Contains("br", StringComparison.OrdinalIgnoreCase) && File.Exists(full + ".br")) { send = full + ".br"; encoding = "br"; }
            else if (accept.Contains("gzip", StringComparison.OrdinalIgnoreCase) && File.Exists(full + ".gz")) { send = full + ".gz"; encoding = "gzip"; }

            var info = new FileInfo(send);
            var etag = new EntityTagHeaderValue($"\"{info.Length:x}-{info.LastWriteTimeUtc.Ticks:x}{(encoding is null ? "" : "-" + encoding)}\"");
            var headers = context.Response.Headers;
            headers.ETag = etag.ToString();
            headers.Vary = "Accept-Encoding";
            // Revalidate every time (cheap: 304 Not Modified), so a service update is picked up on the next page load.
            headers.CacheControl = "no-cache";
            headers.XContentTypeOptions = "nosniff";
            headers.ContentSecurityPolicy = "frame-ancestors 'none'";
            headers["Referrer-Policy"] = "no-referrer";

            if (request.Headers.IfNoneMatch.ToString().Contains(etag.Tag.ToString(), StringComparison.Ordinal))
            {
                context.Response.StatusCode = StatusCodes.Status304NotModified;
                return;
            }

            context.Response.ContentType = contentType;
            if (encoding is not null) headers.ContentEncoding = encoding;
            context.Response.ContentLength = info.Length;
            if (HttpMethods.IsHead(request.Method)) return;
            await context.Response.SendFileAsync(send, context.RequestAborted);
        });
    }
}
