using System.Security.Principal;
using CubeWatch.Core;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace CubeWatch.Sensors;

/// <summary>
/// Legge i sensori del computer (temperature, ventole, consumi, frequenze, carico...)
/// usando la libreria LibreHardwareMonitor.
/// Va aperta una volta sola (Open) e poi letta ogni secondo (Read). Alla chiusura: Dispose.
/// </summary>
public sealed class SensorMonitor : IDisposable
{
    private readonly object _lock = new();
    private Computer? _pc;

    /// <summary>
    /// Velocità della RAM in MT/s (es. 6000), letta all'avvio.
    /// Serve per convertire i timing da nanosecondi a cicli di clock, come li mostra CPU-Z.
    /// </summary>
    public static double? VelocitaRamMtps { get; private set; }

    /// <summary>Avvia la lettura dei sensori. Può richiedere qualche secondo.</summary>
    public void Open()
    {
        lock (_lock)
        {
            if (_pc != null) return;
            var pc = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMemoryEnabled = true,
                IsMotherboardEnabled = true,
                IsControllerEnabled = true,
                IsStorageEnabled = true,
                IsNetworkEnabled = true,
                IsBatteryEnabled = true,
                IsPsuEnabled = true,
                IsPowerMonitorEnabled = true,
            };
            pc.Open();
            _pc = pc;
            VelocitaRamMtps = LeggiVelocitaRam();
        }
    }

    /// <summary>Aggiorna tutti i sensori e restituisce i valori attuali.</summary>
    public SensorSnapshot Read()
    {
        var foto = new SensorSnapshot { TakenAt = DateTime.Now };
        lock (_lock)
        {
            if (_pc == null) return foto;
            foreach (var hw in _pc.Hardware)
            {
                try
                {
                    hw.Update();
                    foreach (var sub in hw.SubHardware) sub.Update();
                }
                catch
                {
                    continue; // un componente che dà errore non deve bloccare gli altri
                }

                string titolo = TitoloHardware(hw);
                AggiungiSensori(foto, titolo, hw.Sensors);
                foreach (var sub in hw.SubHardware)
                    AggiungiSensori(foto, $"{titolo} / {sub.Name}", sub.Sensors);
            }
        }
        return foto;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            try { _pc?.Close(); } catch { /* chiusura: ignoriamo eventuali errori */ }
            _pc = null;
        }
    }

    private static double? LeggiVelocitaRam()
    {
        try
        {
            using var s = new System.Management.ManagementObjectSearcher(
                "SELECT ConfiguredClockSpeed, Speed FROM Win32_PhysicalMemory");
            foreach (var o in s.Get())
            {
                double v = Convert.ToDouble(o["ConfiguredClockSpeed"] ?? o["Speed"] ?? 0);
                if (v > 0) return v;
            }
        }
        catch { }
        return null;
    }

    // ------------------------------------------------------------------ Controlli utili

    /// <summary>Vero se il programma è stato avviato come amministratore.</summary>
    public static bool IsAdministrator()
    {
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Vero se il driver PawnIO (serve per CPU e scheda madre) è installato.</summary>
    public static bool IsPawnIoInstalled()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
            return k != null;
        }
        catch
        {
            return false;
        }
    }

    // ------------------------------------------------------------------ Traduzione e formattazione

    private static readonly Dictionary<string, string> NomiHardware = new()
    {
        ["Cpu"] = "CPU",
        ["GpuNvidia"] = "GPU",
        ["GpuAmd"] = "GPU",
        ["GpuIntel"] = "GPU",
        ["Memory"] = "Memoria RAM",
        ["Motherboard"] = "Scheda madre",
        ["SuperIO"] = "Chip sensori",
        ["Storage"] = "Disco",
        ["Network"] = "Rete",
        ["Battery"] = "Batteria",
        ["Cooler"] = "Raffreddamento",
        ["EmbeddedController"] = "Controller integrato",
        ["Psu"] = "Alimentatore",
    };

    private static string TitoloHardware(IHardware hw)
    {
        string tipo = hw.HardwareType.ToString();
        return NomiHardware.TryGetValue(tipo, out var prefisso) ? $"{prefisso} - {hw.Name}" : hw.Name;
    }

    // Ordine in cui mostrare i tipi di sensore, con il nome italiano
    private static readonly (string Tipo, string Nome)[] Categorie =
    {
        ("Temperature", "Temperatura"),
        ("Load", "Carico"),
        ("Clock", "Frequenza"),
        ("Power", "Consumo"),
        ("Voltage", "Tensione"),
        ("Current", "Corrente"),
        ("Fan", "Ventola"),
        ("Control", "Controllo ventola"),
        ("Flow", "Flusso"),
        ("Level", "Livello"),
        ("Data", "Dati"),
        ("SmallData", "Dati"),
        ("Throughput", "Velocità"),
        ("Frequency", "Frequenza"),
        ("Factor", "Fattore"),
        ("Energy", "Energia"),
        ("TimeSpan", "Tempo"),
        ("Noise", "Rumore"),
        ("Humidity", "Umidità"),
        ("Conductivity", "Conducibilità"),
        ("Timing", "Timing RAM"),
    };

    private static int OrdineCategoria(string tipo)
    {
        int i = Array.FindIndex(Categorie, c => c.Tipo == tipo);
        return i < 0 ? 999 : i;
    }

    private static string NomeCategoria(string tipo)
    {
        int i = Array.FindIndex(Categorie, c => c.Tipo == tipo);
        return i < 0 ? tipo : Categorie[i].Nome;
    }

    private static void AggiungiSensori(SensorSnapshot foto, string hardware, ISensor[] sensori)
    {
        foreach (var s in sensori.OrderBy(s => OrdineCategoria(s.SensorType.ToString())).ThenBy(s => s.Index))
        {
            if (s.Value is not float v || float.IsNaN(v) || float.IsInfinity(v)) continue;
            string tipo = s.SensorType.ToString();
            // I timing "3DS" valgono solo per moduli server particolari: se sono zero non li mostriamo
            if (tipo == "Timing" && v == 0 && s.Name.Contains("3DS", StringComparison.OrdinalIgnoreCase)) continue;
            foto.Rows.Add(new SensorRow(
                s.Identifier.ToString(),
                hardware,
                NomeCategoria(tipo),
                s.Name,
                Formatta(tipo, v, s.Name),
                Formatta(tipo, s.Min, s.Name),
                Formatta(tipo, s.Max, s.Name),
                v,
                tipo));
        }
    }

    /// <summary>Scrive il valore con l'unità di misura giusta per il tipo di sensore.</summary>
    public static string Formatta(string tipo, float? valore, string nomeSensore = "")
    {
        if (valore is not float v || float.IsNaN(v) || float.IsInfinity(v)) return "";
        return tipo switch
        {
            "Timing" => FormattaTiming(v, nomeSensore),
            "Temperature" => Fmt.Num(v, 1) + " °C",
            "Load" or "Control" or "Level" or "Humidity" => Fmt.Num(v, 1) + " %",
            "Clock" => Fmt.Num(v, 0) + " MHz",
            "Power" => Fmt.Num(v, 1) + " W",
            "Voltage" => Fmt.Num(v, 3) + " V",
            "Current" => Fmt.Num(v, 2) + " A",
            "Fan" => Fmt.Num(v, 0) + " giri/min",
            "Flow" => Fmt.Num(v, 1) + " L/h",
            "Data" => Fmt.Num(v, 2) + " GB",
            "SmallData" => Fmt.Num(v, 0) + " MB",
            "Throughput" => Fmt.Bytes(v) + "/s",
            "Frequency" => Fmt.Num(v, 0) + " Hz",
            "Factor" => Fmt.Num(v, 3),
            "Energy" => Fmt.Num(v, 0) + " mWh",
            "TimeSpan" => TimeSpan.FromSeconds(v).ToString(@"d\.hh\:mm\:ss"),
            "Noise" => Fmt.Num(v, 1) + " dBA",
            "Conductivity" => Fmt.Num(v, 1) + " µS/cm",
            _ => Fmt.Num(v, 2),
        };
    }

    /// <summary>
    /// I timing della RAM arrivano in nanosecondi. Li convertiamo anche in cicli di clock
    /// alla velocità attuale (il numero che mostra CPU-Z, es. "CL 40"), con l'arrotondamento dello standard JEDEC.
    /// </summary>
    private static string FormattaTiming(float ns, string nome)
    {
        string testo = Fmt.Num(ns, 3) + " ns";
        // tCKAVG è la durata di un ciclo stesso: non ha senso convertirlo in cicli
        if (VelocitaRamMtps is not > 0 || nome.StartsWith("tCK", StringComparison.OrdinalIgnoreCase) || ns <= 0)
            return testo;
        double tCk = 2000.0 / VelocitaRamMtps.Value; // durata di un ciclo in ns (DDR: 2 trasferimenti per ciclo)
        int cicli = (int)Math.Ceiling(ns / tCk - 0.025);
        return $"{testo} ({cicli} cicli)";
    }
}
