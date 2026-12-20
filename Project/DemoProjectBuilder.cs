using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace WellenEditor;

/// <summary>Erzeugt ein kleines, lizenzfreies 2-Spur-Beispielprojekt ohne externe Medien- oder Plugin-Abhängigkeiten.</summary>
internal static class DemoProjectBuilder
{
    internal static async Task<string> CreateOrLoadDemoProjectAsync(string? baseDirectory = null)
    {
        var root = string.IsNullOrWhiteSpace(baseDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WaveBenchPro", "DemoProject")
            : Path.GetFullPath(baseDirectory);
        var mediaDir = Path.Combine(root, "Media");
        Directory.CreateDirectory(mediaDir);

        const int sampleRate = 44100;
        const double bpm = 120.0;
        const int bars = 2;
        var totalFrames = (int)(sampleRate * (bars * 4.0 * 60.0 / bpm)); // 4s @ 120 BPM

        var chordsPath = Path.Combine(mediaDir, "Demo_Pad_Chords.wav");
        var bassPath = Path.Combine(mediaDir, "Demo_Bassline.wav");

        if (!File.Exists(chordsPath))
        {
            var chordSamples = SynthesizeChords(totalFrames, sampleRate);
            using var chordDoc = AudioDocument.FromSamples(chordSamples, 2, sampleRate, chordsPath);
            chordDoc.SaveAsWave(chordsPath, 16);
        }

        if (!File.Exists(bassPath))
        {
            var bassSamples = SynthesizeBass(totalFrames, sampleRate, bpm);
            using var bassDoc = AudioDocument.FromSamples(bassSamples, 2, sampleRate, bassPath);
            bassDoc.SaveAsWave(bassPath, 16);
        }

        var projectPath = Path.Combine(root, "WaveBench_Demo.wbproj");
        var project = new MultitrackProject { Name = "WaveBench Demo (120 BPM)" };
        project.SetBpm(bpm);

        using var chords = AudioDocument.Load(chordsPath);
        using var bass = AudioDocument.Load(bassPath);
        var track1 = project.AddEmptyTrack();
        track1.Name = "Pad Chords";
        track1.Gain = 0.75;
        track1.Clips.Add(new MultitrackClip(chords, 0));

        var track2 = project.AddEmptyTrack();
        track2.Name = "Bassline";
        track2.Gain = 0.85;
        track2.Clips.Add(new MultitrackClip(bass, 0));

        await ProjectStorage.SaveReferenceAsync(projectPath, project, CancellationToken.None);
        return projectPath;
    }

    private static float[] SynthesizeChords(int frames, int sampleRate)
    {
        var data = new float[frames * 2];
        double[] bar1 = [220.0, 261.63, 329.63];
        double[] bar2 = [174.61, 220.0, 261.63];
        var half = frames / 2;

        for (var i = 0; i < frames; i++)
        {
            var t = i / (double)sampleRate;
            var chord = i < half ? bar1 : bar2;
            var localPos = (i % half) / (double)half;
            var env = Math.Min(1.0, localPos / 0.05) * Math.Min(1.0, (1.0 - localPos) / 0.08);
            double sum = 0;
            foreach (var f in chord) sum += Math.Sin(2.0 * Math.PI * f * t);
            var sample = (float)(sum / chord.Length * 0.35 * env);
            data[i * 2] = sample;
            data[i * 2 + 1] = sample;
        }
        return data;
    }

    private static float[] SynthesizeBass(int frames, int sampleRate, double bpm)
    {
        var data = new float[frames * 2];
        var framesPerBeat = (int)(sampleRate * 60.0 / bpm);
        var half = frames / 2;

        for (var i = 0; i < frames; i++)
        {
            var t = i / (double)sampleRate;
            var freq = i < half ? 110.0 : 87.31;
            var beatPhase = (i % framesPerBeat) / (double)framesPerBeat;
            var env = Math.Min(1.0, beatPhase / 0.02) * Math.Exp(-beatPhase * 4.5);
            var tri = 2.0 * Math.Abs(2.0 * (t * freq - Math.Floor(t * freq + 0.5))) - 1.0;
            var sample = (float)(tri * 0.4 * env);
            data[i * 2] = sample;
            data[i * 2 + 1] = sample;
        }
        return data;
    }
}
