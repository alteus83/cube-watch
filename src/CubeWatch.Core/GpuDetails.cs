using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CubeWatch.Core;

/// <summary>
/// Informazioni avanzate sulle schede video, come in GPU-Z:
/// collegamento PCIe (tutte le marche), produttore della scheda,
/// e per NVIDIA (tramite la libreria ufficiale NVML) BIOS, CUDA core, bus di memoria, ecc.
/// Ogni lettura è "a prova di errore": se un dato non c'è, viene semplicemente saltato.
/// </summary>
internal static class GpuDetails
{
    // ------------------------------------------------------------------ Collegamento PCIe (qualsiasi marca)

    // Chiavi delle proprietà PCIe dei dispositivi Windows (DEVPKEY_PciDevice_*)
    private const string PciGuid = "{3AB22E31-8264-4B4E-9AF5-A8D2D8E33E62}";

    /// <summary>Legge velocità e corsie PCIe (attuali e massime) dal dispositivo Windows.</summary>
    public static void AggiungiPcie(DeviceEntry e, string? pnpDeviceId)
    {
        if (string.IsNullOrEmpty(pnpDeviceId)) return;
        try
        {
            string id = pnpDeviceId.Replace(@"\", @"\\").Replace("'", @"\'");
            var dispositivo = Wmi.Query($"SELECT * FROM Win32_PnPEntity WHERE DeviceID = '{id}'").FirstOrDefault();
            if (dispositivo == null) return;

            var risultato = dispositivo.InvokeMethod("GetDeviceProperties", dispositivo.GetMethodParameters("GetDeviceProperties"), null);
            if (risultato?["deviceProperties"] is not ManagementBaseObject[] proprieta) return;

            uint? Leggi(int pid)
            {
                string chiave = $"{PciGuid} {pid}";
                foreach (var p in proprieta)
                {
                    if (!string.Equals(Wmi.Str(p, "key"), chiave, StringComparison.OrdinalIgnoreCase)) continue;
                    try { return Convert.ToUInt32(Wmi.Raw(p, "Data")); } catch { return null; }
                }
                return null;
            }

            // Numeri delle proprietà Windows: 9 = velocità attuale, 10 = corsie attuali,
            // 11 = velocità massima, 12 = corsie massime (DEVPKEY_PciDevice_*)
            uint? velAtt = Leggi(9), corsieAtt = Leggi(10), velMax = Leggi(11), corsieMax = Leggi(12);
            if (velAtt != null || corsieAtt != null)
                e.Add("Collegamento PCIe attuale", DescriviPcie(velAtt, corsieAtt));
            if (velMax != null || corsieMax != null)
                e.Add("Collegamento PCIe massimo", DescriviPcie(velMax, corsieMax));
            if (velAtt != null && velMax != null && velAtt < velMax)
                e.Add("Nota PCIe", "La velocità attuale può scendere quando la scheda è a riposo per risparmiare energia: è normale.");
        }
        catch
        {
            // dato facoltativo
        }
    }

    private static string DescriviPcie(uint? velocita, uint? corsie)
    {
        string? gen = velocita switch
        {
            1 => "PCIe 1.0 (2,5 GT/s)",
            2 => "PCIe 2.0 (5 GT/s)",
            3 => "PCIe 3.0 (8 GT/s)",
            4 => "PCIe 4.0 (16 GT/s)",
            5 => "PCIe 5.0 (32 GT/s)",
            6 => "PCIe 6.0 (64 GT/s)",
            _ => null,
        };
        string larghezza = corsie is > 0 ? $"x{corsie}" : "";
        return $"{larghezza} {gen}".Trim();
    }

    // ------------------------------------------------------------------ Identificativi PCI e produttore della scheda

    private static readonly Dictionary<string, string> ProduttoriSchede = new(StringComparer.OrdinalIgnoreCase)
    {
        ["10DE"] = "NVIDIA (Founders Edition)", ["1002"] = "AMD", ["8086"] = "Intel",
        ["1043"] = "ASUS", ["1458"] = "Gigabyte", ["1462"] = "MSI", ["19DA"] = "Zotac",
        ["1569"] = "Palit", ["10B0"] = "Gainward", ["196E"] = "PNY", ["3842"] = "EVGA",
        ["1849"] = "ASRock", ["1DA2"] = "Sapphire", ["148C"] = "PowerColor", ["1682"] = "XFX",
        ["7377"] = "Colorful", ["1B4C"] = "Galax / KFA2", ["17AA"] = "Lenovo", ["1028"] = "Dell",
        ["103C"] = "HP", ["1025"] = "Acer", ["144D"] = "Samsung", ["152D"] = "Quanta", ["1D05"] = "Tongfang",
        ["1558"] = "Clevo", ["1179"] = "Toshiba", ["104D"] = "Sony", ["106B"] = "Apple", ["1DA3"] = "Sapphire",
    };

    private static readonly Dictionary<string, string> ProduttoriChip = new(StringComparer.OrdinalIgnoreCase)
    {
        ["10DE"] = "NVIDIA", ["1002"] = "AMD", ["8086"] = "Intel", ["1414"] = "Microsoft (driver di base)",
        ["15AD"] = "VMware", ["80EE"] = "VirtualBox", ["5143"] = "Qualcomm",
    };

    public static void AggiungiIdPci(DeviceEntry e, string? pnpDeviceId)
    {
        if (string.IsNullOrEmpty(pnpDeviceId)) return;
        var ven = Regex.Match(pnpDeviceId, @"VEN_([0-9A-F]{4})", RegexOptions.IgnoreCase);
        var dev = Regex.Match(pnpDeviceId, @"DEV_([0-9A-F]{4})", RegexOptions.IgnoreCase);
        var sub = Regex.Match(pnpDeviceId, @"SUBSYS_([0-9A-F]{4})([0-9A-F]{4})", RegexOptions.IgnoreCase);
        if (ven.Success && ProduttoriChip.TryGetValue(ven.Groups[1].Value, out var chip))
            e.Add("Produttore del chip", chip);
        if (sub.Success)
        {
            string vSub = sub.Groups[2].Value;
            if (ProduttoriSchede.TryGetValue(vSub, out var marca)) e.Add("Produttore della scheda", marca);
        }
        if (ven.Success && dev.Success)
            e.Add("ID PCI", $"{ven.Groups[1].Value.ToUpperInvariant()}:{dev.Groups[1].Value.ToUpperInvariant()}"
                + (sub.Success ? $" (sottosistema {sub.Groups[2].Value.ToUpperInvariant()}:{sub.Groups[1].Value.ToUpperInvariant()})" : ""));
    }

    // ------------------------------------------------------------------ Versione BIOS dal registro (qualsiasi marca)

    public static string? BiosDalRegistro(string nomeScheda)
    {
        try
        {
            using var classe = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (classe == null) return null;
            foreach (var nome in classe.GetSubKeyNames())
            {
                if (!nome.All(char.IsDigit)) continue;
                using var k = classe.OpenSubKey(nome);
                if (k == null) continue;
                if (!string.Equals(k.GetValue("DriverDesc") as string, nomeScheda, StringComparison.OrdinalIgnoreCase)) continue;
                var v = k.GetValue("HardwareInformation.BiosString");
                string? s = v switch
                {
                    string str => str,
                    string[] arr => string.Join(" ", arr),
                    byte[] b => Encoding.Unicode.GetString(b),
                    _ => null,
                };
                s = s?.Replace("\0", "").Trim();
                if (!string.IsNullOrEmpty(s)) return s;
            }
        }
        catch { }
        return null;
    }

    // ------------------------------------------------------------------ NVIDIA: libreria ufficiale NVML

    private const string NvmlDll = "nvml.dll";

    [DllImport(NvmlDll, EntryPoint = "nvmlInit_v2")] private static extern int NvmlInit();
    [DllImport(NvmlDll, EntryPoint = "nvmlShutdown")] private static extern int NvmlShutdown();
    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetCount_v2")] private static extern int NvmlCount(out uint n);
    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetHandleByIndex_v2")] private static extern int NvmlHandle(uint i, out IntPtr h);
    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetName")] private static extern int NvmlName(IntPtr h, byte[] buf, uint len);
    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetVbiosVersion")] private static extern int NvmlVbios(IntPtr h, byte[] buf, uint len);
    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetMemoryBusWidth")] private static extern int NvmlBusWidth(IntPtr h, out uint bits);
    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetNumGpuCores")] private static extern int NvmlCores(IntPtr h, out uint n);
    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetArchitecture")] private static extern int NvmlArch(IntPtr h, out uint a);
    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetMaxClockInfo")] private static extern int NvmlMaxClock(IntPtr h, int tipo, out uint mhz);
    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetPowerManagementDefaultLimit")] private static extern int NvmlPowerLimit(IntPtr h, out uint mw);
    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetCudaComputeCapability")] private static extern int NvmlCompute(IntPtr h, out int major, out int minor);

    private static string? Testo(Func<byte[], uint, int> f, uint lunghezza = 96)
    {
        var buf = new byte[lunghezza];
        if (f(buf, lunghezza) != 0) return null;
        int fine = Array.IndexOf(buf, (byte)0);
        var s = Encoding.UTF8.GetString(buf, 0, fine < 0 ? buf.Length : fine).Trim();
        return s.Length == 0 ? null : s;
    }

    /// <summary>Esegue una chiamata NVML ignorando funzioni mancanti nei driver più vecchi.</summary>
    private static T? Prova<T>(Func<T?> f) where T : struct
    {
        try { return f(); } catch { return null; }
    }

    private static string? ProvaTesto(Func<string?> f)
    {
        try { return f(); } catch { return null; }
    }

    /// <summary>Dati NVIDIA per ogni scheda, indicizzati per nome (es. "NVIDIA GeForce RTX 5070").</summary>
    public static Dictionary<string, List<Prop>> LeggiNvidia()
    {
        var risultato = new Dictionary<string, List<Prop>>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (NvmlInit() != 0) return risultato;
        }
        catch
        {
            return risultato; // nessun driver NVIDIA installato
        }

        try
        {
            if (NvmlCount(out uint quante) != 0) return risultato;
            for (uint i = 0; i < quante; i++)
            {
                if (NvmlHandle(i, out var h) != 0) continue;
                string nome = ProvaTesto(() => Testo((b, l) => NvmlName(h, b, l))) ?? $"GPU NVIDIA {i}";
                var p = new List<Prop>();
                void Add(string etichetta, string? valore)
                {
                    if (!string.IsNullOrWhiteSpace(valore)) p.Add(new Prop(etichetta, valore));
                }

                string? arch = Prova<uint>(() => NvmlArch(h, out var a) == 0 ? a : null) switch
                {
                    2 => "Kepler", 3 => "Maxwell", 4 => "Pascal", 5 => "Volta", 6 => "Turing",
                    7 => "Ampere", 8 => "Ada Lovelace", 9 => "Hopper", 10 => "Blackwell", _ => null,
                };
                Add("Architettura", arch);
                Add("Capacità di calcolo CUDA", ProvaTesto(() => NvmlCompute(h, out int ma, out int mi) == 0 ? $"{ma}.{mi}" : null));
                Add("CUDA core (shader)", Prova<uint>(() => NvmlCores(h, out var c) == 0 && c > 0 ? c : null) is { } core ? Fmt.Num(core) : null);
                Add("Bus di memoria", Prova<uint>(() => NvmlBusWidth(h, out var bw) == 0 && bw > 0 ? bw : null) is { } bit ? $"{bit} bit" : null);
                Add("Frequenza massima GPU", Prova<uint>(() => NvmlMaxClock(h, 0, out var g) == 0 && g > 0 ? g : null) is { } gpu ? Fmt.Mhz(gpu) : null);
                Add("Frequenza massima memoria", Prova<uint>(() => NvmlMaxClock(h, 2, out var m) == 0 && m > 0 ? m : null) is { } mem ? Fmt.Mhz(mem) : null);
                Add("Consumo massimo predefinito (TGP)", Prova<uint>(() => NvmlPowerLimit(h, out var mw) == 0 && mw > 0 ? mw : null) is { } w ? Fmt.Num(w / 1000.0) + " W" : null);
                Add("Versione BIOS (VBIOS)", ProvaTesto(() => Testo((b, l) => NvmlVbios(h, b, l), 32)));
                risultato[nome] = p;
            }
        }
        catch
        {
            // in caso di problemi restituiamo quello che abbiamo
        }
        finally
        {
            try { NvmlShutdown(); } catch { }
        }
        return risultato;
    }
}
