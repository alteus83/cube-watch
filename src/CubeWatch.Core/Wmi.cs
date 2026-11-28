using System.Management;

namespace CubeWatch.Core;

/// <summary>
/// Piccolo aiuto per interrogare WMI, la "banca dati" interna di Windows
/// che contiene l'elenco di tutto l'hardware.
/// Tutte le letture sono "a prova di errore": se un dato manca restituiscono null invece di bloccarsi.
/// </summary>
internal static class Wmi
{
    public const string Cimv2 = @"root\cimv2";

    public static List<ManagementObject> Query(string wql, string scope = Cimv2)
    {
        var risultati = new List<ManagementObject>();
        using var searcher = new ManagementObjectSearcher(scope, wql);
        foreach (ManagementBaseObject o in searcher.Get())
            risultati.Add((ManagementObject)o);
        return risultati;
    }

    public static object? Raw(ManagementBaseObject o, string prop)
    {
        try { return o[prop]; }
        catch { return null; }
    }

    /// <summary>Legge una proprietà come testo (gli elenchi vengono uniti con la virgola).</summary>
    public static string? Str(ManagementBaseObject o, string prop)
    {
        var v = Raw(o, prop);
        if (v == null) return null;
        string s = v is Array arr
            ? string.Join(", ", arr.Cast<object?>().Where(x => x != null).Select(x => x!.ToString()))
            : v.ToString() ?? "";
        s = s.Trim();
        return s.Length == 0 ? null : s;
    }

    /// <summary>Legge una proprietà numerica (qualunque tipo di numero WMI).</summary>
    public static double? Num(ManagementBaseObject o, string prop)
    {
        var v = Raw(o, prop);
        if (v == null) return null;
        try { return Convert.ToDouble(v); }
        catch { return null; }
    }

    public static bool? Bool(ManagementBaseObject o, string prop)
    {
        var v = Raw(o, prop);
        if (v is bool b) return b;
        return null;
    }

    /// <summary>Trasforma un elenco di numeri (usato da WMI per i nomi dei monitor) in testo.</summary>
    public static string? DecodeChars(object? v)
    {
        if (v is not ushort[] arr) return null;
        var s = new string(arr.TakeWhile(c => c != 0).Select(c => (char)c).ToArray()).Trim();
        return s.Length == 0 ? null : s;
    }
}
