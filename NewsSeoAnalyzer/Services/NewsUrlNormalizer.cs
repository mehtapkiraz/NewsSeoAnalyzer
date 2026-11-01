namespace NewsSeoAnalyzer.Services
{
    // URL biçim farklarını ve takip parametrelerini temizleyerek tekrar kayıtları önler.
    public static class NewsUrlNormalizer
    {
        private static readonly HashSet<string> TrackingParameters =
            new(StringComparer.OrdinalIgnoreCase)
            {
                "fbclid",
                "gclid",
                "dclid",
                "msclkid"
            };

        // Haber adresini karşılaştırılabilir standart bir biçime dönüştürür.
        public static string Normalize(string url)
        {
            var trimmedUrl = url.Trim();

            if (!Uri.TryCreate(trimmedUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return trimmedUrl;
            }

            var builder = new UriBuilder(uri)
            {
                Fragment = string.Empty,
                Host = uri.Host.ToLowerInvariant(),
                Scheme = uri.Scheme.ToLowerInvariant()
            };

            if (builder.Uri.IsDefaultPort)
            {
                builder.Port = -1;
            }

            builder.Path = builder.Path.Length > 1
                ? builder.Path.TrimEnd('/')
                : builder.Path;

            var retainedParameters = builder.Query
                .TrimStart('?')
                .Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Where(parameter => !IsTrackingParameter(parameter))
                .OrderBy(parameter => parameter, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            builder.Query = string.Join('&', retainedParameters);

            return builder.Uri.AbsoluteUri.TrimEnd('/');
        }

        private static bool IsTrackingParameter(string parameter)
        {
            var separatorIndex = parameter.IndexOf('=');
            var name = separatorIndex >= 0
                ? parameter[..separatorIndex]
                : parameter;

            return name.StartsWith("utm_", StringComparison.OrdinalIgnoreCase) ||
                   TrackingParameters.Contains(name);
        }
    }
}
