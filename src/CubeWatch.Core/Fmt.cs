using System.Globalization;
using System.Management;

namespace CubeWatch.Core;

/// <summary>Funzioni per scrivere numeri, date e dimensioni in modo leggibile (in italiano).</summary>
public static class Fmt
{
    private static readonly CultureInfo It = CreateCulture();

    private static CultureInfo CreateCulture()
    {
        try { return new CultureInfo("it-IT"); }
        catch { return CultureInfo.InvariantCulture; }
    }

    /// <summary>Trasforma un numero di byte in "16 GB", "931,51 GB", ecc. (unità come le mostra Windows).</summary>
    public static string Bytes(double bytes)
    {
        string[] unita = { "B", "KB", "MB", "GB", "TB", "PB" };
        int i = 0;
        while (bytes >= 1024 && i < unita.Length - 1)
        {
            bytes /= 1024;
            i++;
        }
        string numero = i == 0 ? bytes.ToString("0", It) : bytes.ToString("0.##", It);
        return numero + " " + unita[i];
    }

    /// <summary>Megahertz → "3,6 GHz" oppure "800 MHz".</summary>
    public static string Mhz(double mhz) =>
        mhz >= 1000 ? (mhz / 1000).ToString("0.##", It) + " GHz" : mhz.ToString("0", It) + " MHz";

    /// <summary>Bit al secondo → "1 Gbps", "100 Mbps".</summary>
    public static string Bps(double bps)
    {
        if (bps >= 1e9) return (bps / 1e9).ToString("0.##", It) + " Gbps";
        if (bps >= 1e6) return (bps / 1e6).ToString("0.##", It) + " Mbps";
        return (bps / 1e3).ToString("0.##", It) + " Kbps";
    }

    public static string Num(double v, int decimali = 0) => v.ToString("F" + decimali, It);

    public static string YesNo(bool? v) => v == null ? "" : v.Value ? "Sì" : "No";

    /// <summary>Converte una data nel formato strano di Windows (WMI) in "28/11/2026 15:30".</summary>
    public static string? WmiDate(string? s, bool conOra = true)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        try
        {
            var d = ManagementDateTimeConverter.ToDateTime(s);
            if (d.Year < 1990) return null;
            return d.ToString(conOra ? "dd/MM/yyyy HH:mm" : "dd/MM/yyyy", It);
        }
        catch
        {
            return null;
        }
    }

    public static string DataOra(DateTime d) => d.ToString("dd/MM/yyyy HH:mm", It);
}
