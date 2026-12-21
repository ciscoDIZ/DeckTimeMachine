using System.Globalization;

namespace MagicDiff.Parsing;

internal static class ArenaDate
{
    public static DateTimeOffset? Parse(string? value)
    {
        var format = new[] { "yyyy-MM-ddTHH:mm:ss.FFFFFFF'Z'", "yyyy-MM-ddTHH:mm:ss.FFFFFFFzzz" };
        var parseResult = DateTimeOffset.TryParseExact(
            value?.Trim('"'), 
            format, 
            CultureInfo.InvariantCulture, 
            DateTimeStyles.AssumeUniversal, 
            out DateTimeOffset lastUpdated
        );
        return parseResult ? lastUpdated : null;
    }
}
