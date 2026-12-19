using System;
using System.Text;
using ICTCKey;

internal static class VietEngineChecks
{
    private static VietEngine Type(string keys, InputMethod method = InputMethod.Telex, bool modern = true)
    {
        var engine = new VietEngine { Method = method, ModernTone = modern };
        foreach (char key in keys) engine.Feed(key);
        return engine;
    }

    private static void Check(string keys, string expected, InputMethod method = InputMethod.Telex, bool modern = true)
    {
        var engine = Type(keys, method, modern);
        if (engine.Shown != expected || !engine.IsValidSyllable())
            throw new Exception(keys + " → " + engine.Shown + ", expected " + expected);
    }

    public static void Main()
    {
        Check("Tieengs", "Tiếng");
        Check("Vieetj", "Việt");
        Check("banj", "bạn");
        Check("taams", "tấm");
        Check("chuyeenr", "chuyển");
        Check("dduwowngf", "đường");
        Check("quys", "quý");
        Check("gifs", "gí");
        Check("gif", "gì");
        Check("hoaf", "hoà");
        Check("hoaf", "hòa", InputMethod.Telex, false);
        Check("thuys", "thuý");
        Check("thuys", "thúy", InputMethod.Telex, false);
        Check("bans", "bán", InputMethod.SimpleTelex);
        Check("tie6ng1", "tiếng", InputMethod.Vni);
        Check("ba5n", "bạn", InputMethod.Vni);
        Check("d9uo7ng2", "đường", InputMethod.Vni);
        Check("cho7", "chơ", InputMethod.Vni);

        var engine = Type("banj");
        engine.Backspace();
        if (engine.Shown != "ban") throw new Exception("Backspace did not undo the tone key.");
        engine.Reset();
        if (!engine.Empty || engine.Shown.Length != 0) throw new Exception("Reset retained input.");
        if (Type("windows").IsValidSyllable()) throw new Exception("English word accepted as a Vietnamese syllable.");
        engine = new VietEngine { Decomposed = true };
        foreach (char key in "tieengs") engine.Feed(key);
        if (engine.Shown != "tiếng".Normalize(NormalizationForm.FormD))
            throw new Exception("Decomposed Unicode is incorrect.");
        Console.WriteLine("Telex, VNI, spelling, tone placement, Backspace and Unicode checks passed.");
    }
}
