using System.Collections.Concurrent;
using System.Globalization;

/// <summary>
/// Pages that need JavaScript (the browser-fetcher demo and tests). Their links are <b>not in the raw HTML</b>: an inline
/// script adds them to <c>#links</c> 300 ms after load, so a plain HTTP fetch finds none and a headless browser finds
/// them all. Public so the browser tests can serve the same pages from an in-process Kestrel host.
/// </summary>
public sealed class JsPages
{
    /// <summary>A 1×1 transparent PNG: the image a browser fetcher must not download (images are blocked).</summary>
    private static readonly byte[] Pixel = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");

    private readonly ConcurrentDictionary<string, int> _hits = new();

    /// <summary>How many times <paramref name="path"/> (e.g. <c>/js/pixel.png</c>) was requested.</summary>
    public int Hits(string path) => _hits.TryGetValue(path, out var count) ? count : 0;

    public void Map(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // /js/{n}: links to /js/{n+1} and /js/{n+2}, inserted by script; plus an image that must stay blocked.
        app.MapGet("/js/{n:int:min(1)}", (int n, HttpRequest request) =>
        {
            Count(request);
            var next = n + 1;
            var after = n + 2;
            return Html($"JS page {n}", $$"""
                <p>JavaScript test page number {{n}}. Its links appear only after the script runs.</p>
                <ul id="links"></ul>
                <script>
                  setTimeout(() => {
                    const list = document.getElementById('links');
                    for (const target of ['/js/{{next}}', '/js/{{after}}']) {
                      const item = document.createElement('li');
                      item.innerHTML = '<a href="' + target + '">' + target + '</a>';
                      list.appendChild(item);
                    }
                    const image = document.createElement('img');
                    image.src = '/js/pixel.png';
                    document.body.appendChild(image);
                  }, 300);
                </script>
                """);
        });

        app.MapGet("/js/pixel.png", (HttpRequest request) =>
        {
            Count(request);
            return Results.Bytes(Pixel, "image/png");
        });

        // Never renders its links: the browser's wait for "#links a" times out.
        app.MapGet("/js/static", (HttpRequest request) =>
        {
            Count(request);
            return Html("Static page", """<p>No script, so #links stays empty.</p><ul id="links"></ul>""");
        });

        // Looks like a Cloudflare challenge: the crawler must stop, never try to pass it.
        app.MapGet("/js/challenge", (HttpRequest request) =>
        {
            Count(request);
            return Html("Just a moment...", """<form id="challenge-form" action="/js/challenge" method="post"><p>Checking your browser.</p></form>""");
        });

        // A server redirect and a client-side one (the page replaces its own URL): both must be reported, not followed.
        app.MapGet("/js/redirect/{n:int:min(1)}", (int n, HttpRequest request) =>
        {
            Count(request);
            return Results.Redirect($"/js/{n.ToString(CultureInfo.InvariantCulture)}", permanent: true);
        });
        app.MapGet("/js/client-redirect", (HttpRequest request) =>
        {
            Count(request);
            return Html("Client redirect", """<ul id="links"></ul><script>location.replace('/js/2');</script>""");
        });
    }

    private void Count(HttpRequest request) => _hits.AddOrUpdate(request.Path.Value ?? "/", 1, (_, count) => count + 1);

    private static IResult Html(string title, string body) => Results.Content($"""
        <!doctype html>
        <html lang="en">
        <head><meta charset="utf-8"><title>{title}</title></head>
        <body>
          <h1>{title}</h1>
          {body}
        </body>
        </html>
        """, "text/html");
}
