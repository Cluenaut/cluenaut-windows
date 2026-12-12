using System.Net;

namespace Cluenaut.Tray.SignIn;

internal enum ResultTone
{
    Good,
    Neutral,
    Bad,
}

/// <summary>
/// The page the browser shows after the web app sends it back to the tray app. Self-contained: it loads
/// nothing, follows the browser's light or dark theme, and replaces its own address, which carries the
/// single-use code, so that the code does not stay in the address bar or the history.
/// </summary>
internal static class ResultPage
{
    /// <summary>The policy to send with the page: only its own style and script, and nothing from outside.</summary>
    public const string ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'";

    public static string Html(ResultTone tone, string title, string message)
    {
        var (color, symbol) = tone switch
        {
            ResultTone.Good => ("#1a8f4c", "M5 13l4 4L19 7"),
            ResultTone.Bad => ("#c42b1c", "M6 6l12 12M18 6L6 18"),
            _ => ("#6b6b6b", "M12 7v6m0 4h.01"),
        };

        return $$"""
            <!DOCTYPE html>
            <html lang="en">
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Cluenaut</title>
            <style>
              :root { color-scheme: light dark; }
              body { margin: 0; min-height: 100vh; display: grid; place-items: center;
                     font: 16px/1.5 system-ui, "Segoe UI", sans-serif; background: Canvas; color: CanvasText; }
              main { max-width: 26rem; padding: 2rem; text-align: center; }
              .badge { width: 4rem; height: 4rem; border-radius: 50%; background: {{color}}; margin: 0 auto 1.25rem;
                       display: grid; place-items: center; }
              svg { width: 2rem; height: 2rem; fill: none; stroke: #fff; stroke-width: 2.5;
                    stroke-linecap: round; stroke-linejoin: round; }
              h1 { font-size: 1.5rem; margin: 0 0 .5rem; }
              p { margin: 0; opacity: .75; }
            </style>
            <main>
              <div class="badge"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="{{symbol}}"/></svg></div>
              <h1>{{WebUtility.HtmlEncode(title)}}</h1>
              <p>{{WebUtility.HtmlEncode(message)}}</p>
            </main>
            <script>history.replaceState(null, "", "/");</script>
            """;
    }
}
