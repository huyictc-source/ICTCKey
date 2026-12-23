using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using ICTCKey;

internal static class UpdaterChecks
{
    private static int passed, failed;

    private static void Assert(bool cond, string name)
    {
        if (cond) passed++;
        else { failed++; Console.WriteLine("FAIL: " + name); }
    }

    private static void Main()
    {
        // 1. SemVer comparison tests
        Assert(Updater.CompareSemVer("1.2.0", "1.1.1") > 0, "1.2.0 > 1.1.1");
        Assert(Updater.CompareSemVer("1.10.0", "1.2.0") > 0, "1.10.0 > 1.2.0");
        Assert(Updater.CompareSemVer("2.0.0", "1.9.9") > 0, "2.0.0 > 1.9.9");
        Assert(Updater.CompareSemVer("v1.2.0", "1.2.0") == 0, "v1.2.0 == 1.2.0");
        Assert(Updater.CompareSemVer("1.1.0", "1.2.0") < 0, "1.1.0 < 1.2.0");
        Assert(Updater.CompareSemVer("1.2.0", "1.2.0-beta.1") > 0, "1.2.0 > 1.2.0-beta.1");
        Assert(Updater.CompareSemVer("1.2.0-beta.2", "1.2.0-beta.1") > 0, "beta.2 > beta.1");

        int[] parts; string pre;
        Assert(!Updater.TryParseSemVer("abc", out parts, out pre), "reject invalid semver");
        Assert(!Updater.TryParseSemVer("", out parts, out pre), "reject empty semver");

        // 2. SHA-512 Base64 computation & verification tests
        string tmp = Path.Combine(Path.GetTempPath(), "ictc-sha512-" + Guid.NewGuid().ToString("N") + ".bin");
        try
        {
            byte[] sample = Encoding.UTF8.GetBytes("ICTCKey-Update-Integrity-Check-1.2.0");
            File.WriteAllBytes(tmp, sample);
            string expected;
            using (var sha = SHA512.Create()) expected = Convert.ToBase64String(sha.ComputeHash(sample));

            Assert(Updater.ComputeSha512Base64(tmp) == expected, "ComputeSha512Base64 matches");
            Assert(Updater.VerifySha512(tmp, expected), "VerifySha512 accepts matching hash");
            Assert(!Updater.VerifySha512(tmp, "AAAA" + expected.Substring(4)), "VerifySha512 rejects tampered hash");
            Assert(!Updater.VerifySha512(tmp, ""), "VerifySha512 rejects empty hash");
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }

        // 3. Manifest parsing & HTTPS enforcement tests
        string validJson = "{\"version\":\"1.2.0\",\"tag\":\"v1.2.0\",\"notes\":\"Test\",\"installerName\":\"ICTCKey-Setup-1.2.0.exe\",\"installerUrl\":\"https://github.com/huyictc-source/ICTCKey/releases/download/v1.2.0/ICTCKey-Setup-1.2.0.exe\",\"sha512\":\"abc123\",\"size\":12345,\"releasePage\":\"https://github.com/huyictc-source/ICTCKey/releases/tag/v1.2.0\"}";
        var info = Updater.ParseManifest(validJson, "1.1.1");
        Assert(info.IsNewer, "Manifest 1.2.0 > 1.1.1");
        Assert(info.Sha512 == "abc123", "Manifest parses sha512");
        Assert(info.Size == 12345, "Manifest parses size");

        var same = Updater.ParseManifest(validJson, "1.2.0");
        Assert(!same.IsNewer, "Manifest 1.2.0 == 1.2.0 not newer");

        bool rejectedHttp = false;
        try
        {
            Updater.ParseManifest("{\"version\":\"1.2.0\",\"installerUrl\":\"http://example.com/a.exe\"}", "1.1.0");
        }
        catch (InvalidOperationException) { rejectedHttp = true; }
        Assert(rejectedHttp, "Manifest rejects non-HTTPS installerUrl");

        Console.WriteLine("UPDATER_TESTS PASS=" + passed + " FAIL=" + failed);
        if (failed > 0) Environment.Exit(1);
    }
}
