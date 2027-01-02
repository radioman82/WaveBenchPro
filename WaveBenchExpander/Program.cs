using System;
using System.IO;
using System.Linq;
using WaveBenchPro;

namespace WaveBenchExpander;

internal static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length < 2 || args.Contains("--help") || args.Contains("-h"))
        {
            Console.WriteLine("Verwendung: WaveBenchExpander <input.abc> <output.mid> [--style schlager_uptempo|eurodance_90s]");
            return args.Length < 2 ? 1 : 0;
        }

        string inputPath = args[0];
        string outputPath = args[1];
        string style = ArrangementExpander.StyleSchlagerUptempo;

        for (int i = 2; i < args.Length; i++)
        {
            if ((args[i] == "--style" || args[i] == "-s") && i + 1 < args.Length)
            {
                style = args[++i];
            }
            else if (args[i].StartsWith("--style=", StringComparison.OrdinalIgnoreCase))
            {
                style = args[i]["--style=".Length..];
            }
        }

        try
        {
            var song = AbcSongParser.ParseFile(inputPath);
            var arrangement = ArrangementExpander.Expand(song, style);
            SmfType1Writer.Write(outputPath, arrangement);

            Console.WriteLine($"OK: {Path.GetFullPath(outputPath)}");
            Console.WriteLine($"Titel: {arrangement.Title} | BPM: {arrangement.Bpm:0.##} | Takte: {song.Bars.Count} | Stil: {arrangement.Style}");
            foreach (var trk in arrangement.Tracks)
                Console.WriteLine($"  - {trk.Name,-7} (Ch {trk.Channel + 1,2}): {trk.Notes.Count,4} Noten");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"FEHLER: {ex.Message}");
            return 2;
        }
    }
}
