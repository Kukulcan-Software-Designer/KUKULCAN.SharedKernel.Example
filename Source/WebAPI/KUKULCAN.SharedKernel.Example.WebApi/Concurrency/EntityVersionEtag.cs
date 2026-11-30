using System.Globalization;

namespace KUKULCAN.SharedKernel.Example.WebApi.Concurrency;

internal static class EntityVersionEtag
{
    internal static string Format(int version)
        => $"\"{version.ToString(CultureInfo.InvariantCulture)}\"";

    internal static bool TryParseStrong(string value, out int version)
    {
        version = 0;
        if (value.Length < 3 || value[0] != '"' || value[^1] != '"')
            return false;

        return int.TryParse(value.AsSpan(1, value.Length - 2),
                   NumberStyles.None, CultureInfo.InvariantCulture, out version)
               && version > 0;
    }
}
