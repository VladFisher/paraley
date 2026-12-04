using System.Net;

namespace Parley.Translate;

/// HttpClient для перевода: свой прокси (http/socks5) или системный прокси Windows.
public static class TranslationHttp
{
    public static HttpClient Create(string proxy)
    {
        var handler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };
        if (!string.IsNullOrWhiteSpace(proxy))
        {
            if (!Uri.TryCreate(proxy.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https" or "socks5" or "socks4"))
                throw new TranslationException("Прокси указан неверно: нужен адрес вида socks5://127.0.0.1:10808 или http://host:3128");
            handler.Proxy = new WebProxy(uri);
            handler.UseProxy = true;
        }
        var http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Parley/0.1");
        return http;
    }
}
