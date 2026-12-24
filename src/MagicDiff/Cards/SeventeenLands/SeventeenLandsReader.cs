using Microsoft.VisualBasic.FileIO;

namespace MagicDiff.Cards.SeventeenLands;

/// <summary>
/// Reads the printings out of 17Lands' card list, a CSV with a header line. It carries no collector
/// numbers. A line it cannot read is skipped.
/// </summary>
public static class SeventeenLandsReader
{
    public static IReadOnlyList<CardPrinting> Read(IEnumerable<string> lines)
    {
        List<CardPrinting> printings = [];
        foreach (var line in lines)
        {
            using var parser = new TextFieldParser(new StringReader(line));
            parser.SetDelimiters(",");
            string[]? fields;
            try
            {
                fields = parser.ReadFields();
            }
            catch (MalformedLineException )
            {
                continue;
            }
            if (fields?.Length >= 3)
            {
                var areIdParsed = int.TryParse(fields[0], out int arenaId);
                if (areIdParsed)
                {
                    printings.Add(
                        new CardPrinting(
                            ArenaId: arenaId,
                            Name: fields[2],
                            Set: fields[1].ToLowerInvariant(),
                            CollectorNumber: null
                        )
                    );
                }
            }
        }

        return printings;
    }
}
