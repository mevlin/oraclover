using System;
using System.Globalization;

namespace Oraclover;

public static class ConnectionInputValidator
{
    public static bool IsValidServiceName(string? service)
    {
        if (string.IsNullOrEmpty(service) || service.Length > 128)
        {
            return false;
        }

        foreach (char character in service)
        {
            bool isAsciiLetterOrDigit =
                character is >= 'A' and <= 'Z' or
                    >= 'a' and <= 'z' or
                    >= '0' and <= '9';
            if (!isAsciiLetterOrDigit && "_$#.-".IndexOf(character) < 0)
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsValidHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host) || host.Length > 253)
        {
            return false;
        }

        UriHostNameType hostType = Uri.CheckHostName(host);
        return hostType is UriHostNameType.Dns or
            UriHostNameType.IPv4 or
            UriHostNameType.IPv6;
    }

    public static bool IsValidPort(string? text, out int port)
    {
        return int.TryParse(
            text?.Trim(),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out port) && port is >= 1 and <= 65535;
    }
}
