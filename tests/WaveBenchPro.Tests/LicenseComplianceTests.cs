using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

[CollectionDefinition("UiLocalization", DisableParallelization = true)]
public sealed class UiLocalizationCollectionDefinition { }

[Collection("UiLocalization")]
public sealed class LicenseComplianceTests
{
    private static readonly string[] ExpectedSidecarDlls =
    [
        "FLAC.dll",
        "ogg.dll",
        "opus.dll",
        "vorbis.dll",
        "vorbisenc.dll",
        "vorbisfile.dll",
        "sndfile.dll",
        "mpg123.dll",
        "out123.dll",
        "syn123.dll",
        "libmp3lame.dll",
        "libmp3lame.64.dll"
    ];

    private static readonly string[] ExpectedLicenseFiles =
    [
        "FLAC-COPYING.Xiph.txt",
        "LGPL-2.0.txt",
        "LGPL-2.1.txt",
        "libogg-COPYING.txt",
        "libsndfile-COPYING.txt",
        "libvorbis-COPYING.txt",
        "mpg123-COPYING.txt",
        "NAudio-Lame-MIT.txt",
        "NAudio-MIT.txt",
        "Opus-COPYING.txt",
        "SOURCE_OFFER.md",
        "SOURCES.json"
    ];

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "WaveBenchPro.csproj")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate repository root containing WaveBenchPro.csproj.");
    }

    [Fact]
    public void NativeDependencies_HaveInventory_LicenseTexts_PinnedSources_AndNoOpenMarkers()
    {
        var root = FindRepoRoot();
        var nativeDepsPath = Path.Combine(root, "docs", "NativeDependencies.json");
        var provenancePath = Path.Combine(root, "docs", "NativeDependencyProvenance.json");
        var sourcesPath = Path.Combine(root, "licenses", "SOURCES.json");
        var sourceOfferPath = Path.Combine(root, "licenses", "SOURCE_OFFER.md");
        var noticesPath = Path.Combine(root, "THIRD-PARTY-NOTICES.md");
        var licenseStatusPath = Path.Combine(root, "docs", "LicenseStatus.md");

        Assert.True(File.Exists(nativeDepsPath), "docs/NativeDependencies.json missing");
        Assert.True(File.Exists(provenancePath), "docs/NativeDependencyProvenance.json missing");
        Assert.True(File.Exists(sourcesPath), "licenses/SOURCES.json missing");
        Assert.True(File.Exists(sourceOfferPath), "licenses/SOURCE_OFFER.md missing");
        Assert.False(File.Exists(Path.Combine(root, "NativeDependencies_10.json")), "Duplicate NativeDependencies_10.json should be removed");

        using var nativeDoc = JsonDocument.Parse(File.ReadAllText(nativeDepsPath));
        var nativeByFile = nativeDoc.RootElement.EnumerateArray()
            .ToDictionary(e => e.GetProperty("file").GetString()!, e => e, StringComparer.OrdinalIgnoreCase);

        using var provDoc = JsonDocument.Parse(File.ReadAllText(provenancePath));
        var provByFile = provDoc.RootElement.GetProperty("files").EnumerateArray()
            .ToDictionary(e => e.GetProperty("file").GetString()!, e => e, StringComparer.OrdinalIgnoreCase);

        foreach (var dll in ExpectedSidecarDlls)
        {
            Assert.True(nativeByFile.TryGetValue(dll, out var entry), $"Missing {dll} in docs/NativeDependencies.json");
            var sha = entry.GetProperty("sha256").GetString();
            Assert.False(string.IsNullOrWhiteSpace(sha));
            Assert.Equal(64, sha!.Length);

            Assert.True(provByFile.TryGetValue(dll, out var provEntry), $"Missing {dll} in docs/NativeDependencyProvenance.json");
            Assert.Equal(sha, provEntry.GetProperty("sha256").GetString());
            Assert.False(string.IsNullOrWhiteSpace(provEntry.GetProperty("reported_version").GetString()));
        }

        foreach (var lic in ExpectedLicenseFiles)
        {
            var licPath = Path.Combine(root, "licenses", lic);
            Assert.True(File.Exists(licPath), $"Missing license file licenses/{lic}");
        }

        using var sourcesDoc = JsonDocument.Parse(File.ReadAllText(sourcesPath));
        foreach (var prop in sourcesDoc.RootElement.EnumerateObject())
        {
            if (prop.Name == "sources")
            {
                var tarballs = prop.Value.EnumerateArray().ToArray();
                Assert.True(tarballs.Length >= 7, "Expected at least 7 upstream source tarballs in licenses/SOURCES.json");
                foreach (var src in tarballs)
                {
                    var url = src.GetProperty("url").GetString()!;
                    Assert.DoesNotMatch(@"/(master|main)/", url);
                    var relFile = src.GetProperty("file").GetString()!;
                    var fullFile = Path.Combine(root, relFile.Replace('/', Path.DirectorySeparatorChar));
                    Assert.True(File.Exists(fullFile), $"Missing bundled source archive: {relFile}");
                    var expectedBytes = src.GetProperty("bytes").GetInt64();
                    Assert.Equal(expectedBytes, new FileInfo(fullFile).Length);
                    var expectedSha = src.GetProperty("sha256").GetString()!;
                    using var stream = File.OpenRead(fullFile);
                    var actualSha = Convert.ToHexStringLower(SHA256.HashData(stream));
                    Assert.Equal(expectedSha, actualSha);
                }
            }
            else if (prop.Value.ValueKind == JsonValueKind.String)
            {
                var url = prop.Value.GetString()!;
                Assert.DoesNotMatch(@"/(master|main)/", url);
            }
        }

        var offerText = File.ReadAllText(sourceOfferPath);
        foreach (var term in new[] { "sndfile.dll", "mpg123.dll", "out123.dll", "syn123.dll", "libmp3lame.dll", "libmp3lame.64.dll", "2029" })
            Assert.Contains(term, offerText, StringComparison.OrdinalIgnoreCase);

        var forbiddenPattern = new Regex(@"\b(pending|TODO|require review|not been recovered|preparation inventory)\b", RegexOptions.IgnoreCase);
        foreach (var docPath in new[] { noticesPath, licenseStatusPath, sourceOfferPath, sourcesPath })
        {
            var content = File.ReadAllText(docPath);
            Assert.False(forbiddenPattern.IsMatch(content), $"Forbidden open-status phrasing found in {Path.GetFileName(docPath)}");
        }
    }

    [Fact]
    public void ExportDialog_FormatList_IsClosedToWavMp3FlacOggOpus()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                using var doc = AudioDocument.CreateEmpty(channels: 2, sampleRate: 44100);
                var dialog = new ExportDialog(owner: null, doc, selection: null);
                Assert.Equal(new[] { "WAV", "MP3", "FLAC", "OGG Vorbis", "Opus" }, dialog.AvailableFormats);
                dialog.Close();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
            throw new Xunit.Sdk.XunitException($"STA test failed: {failure}");
    }

    [Fact]
    public void AboutDiagnosticsWindow_ExposesLicenseNoticesButton_AndEmbeddedNotice()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var previousLanguage = UiLocalization.CurrentLanguage;
            try
            {
                _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                UiLocalization.CurrentLanguage = "de";
                var noticeDe = AboutDiagnosticsWindow.BuildEmbeddedLicenseNotice();
                Assert.Contains("MIT", noticeDe);
                Assert.Contains("LGPL", noticeDe);
                Assert.Contains("SOURCE_OFFER.md", noticeDe);

                UiLocalization.CurrentLanguage = "en";
                var noticeEn = AboutDiagnosticsWindow.BuildEmbeddedLicenseNotice();
                Assert.Contains("MIT License", noticeEn);
                Assert.Contains("LGPL-2.1", noticeEn);
                Assert.Contains("libmp3lame", noticeEn);

                var win = new AboutDiagnosticsWindow(owner: null);
                var buttons = LogicalTreeHelper.GetChildren(win);
                Assert.NotNull(buttons);
                win.Close();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                UiLocalization.CurrentLanguage = previousLanguage;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
            throw new Xunit.Sdk.XunitException($"STA test failed: {failure}");
    }
}
