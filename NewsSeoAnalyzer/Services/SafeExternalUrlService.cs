using System.Net;
using System.Net.Sockets;

namespace NewsSeoAnalyzer.Services
{
    public interface IExternalUrlValidator
    {
        Task<Uri> ValidateAsync(string? url, CancellationToken cancellationToken = default);
    }

    // Harici URL'leri doğrulayan ve özel ağ erişimini engelleyen SSRF korumasıdır.
    public sealed class SafeExternalUrlService : IExternalUrlValidator
    {
        // Şema, kullanıcı bilgisi, port ve DNS sonucunu denetler.
        public async Task<Uri> ValidateAsync(
            string? url,
            CancellationToken cancellationToken = default)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                uri.Scheme is not ("http" or "https") ||
                !string.IsNullOrWhiteSpace(uri.UserInfo))
            {
                throw new InvalidOperationException("Yalnızca geçerli HTTP/HTTPS adreslerine izin verilir.");
            }

            if (!uri.IsDefaultPort && uri.Port is not (80 or 443))
                throw new InvalidOperationException("Standart dışı URL portlarına izin verilmez.");

            if (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                uri.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Yerel ağ adreslerine erişime izin verilmez.");

            IPAddress[] addresses;
            try
            {
                addresses = await Dns.GetHostAddressesAsync(uri.DnsSafeHost, cancellationToken);
            }
            catch (SocketException exception)
            {
                throw new InvalidOperationException("URL alan adı çözümlenemedi.", exception);
            }

            if (addresses.Length == 0 || addresses.Any(IsPrivateOrSpecialAddress))
                throw new InvalidOperationException("Yerel, özel veya ayrılmış ağ adreslerine erişime izin verilmez.");

            return uri;
        }

        // Localhost, private, link-local, multicast ve ayrılmış IP aralıklarını tanır.
        private static bool IsPrivateOrSpecialAddress(IPAddress address)
        {
            if (IPAddress.IsLoopback(address) ||
                address.Equals(IPAddress.Any) ||
                address.Equals(IPAddress.IPv6Any) ||
                address.Equals(IPAddress.None) ||
                address.Equals(IPAddress.IPv6None) ||
                address.IsIPv6LinkLocal ||
                address.IsIPv6Multicast ||
                address.IsIPv6SiteLocal)
                return true;

            if (address.IsIPv4MappedToIPv6)
                address = address.MapToIPv4();

            if (address.AddressFamily == AddressFamily.InterNetworkV6)
            {
                var bytes = address.GetAddressBytes();
                return (bytes[0] & 0xFE) == 0xFC || // fc00::/7
                       bytes.All(value => value == 0) ||
                       (bytes.Take(15).All(value => value == 0) && bytes[15] == 1);
            }

            var octets = address.GetAddressBytes();
            return octets[0] == 0 ||
                   octets[0] == 10 ||
                   octets[0] == 127 ||
                   (octets[0] == 169 && octets[1] == 254) ||
                   (octets[0] == 172 && octets[1] is >= 16 and <= 31) ||
                   (octets[0] == 192 && octets[1] == 168) ||
                   (octets[0] == 100 && octets[1] is >= 64 and <= 127) ||
                   octets[0] >= 224;
        }
    }
}
