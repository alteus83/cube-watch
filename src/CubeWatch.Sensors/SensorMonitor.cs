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
            };
            pc.Open();
            _pc = pc;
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
            foto.Rows.Add(new SensorRow(
                s.Identifier.ToString(),
                hardware,
                NomeCategoria(tipo),
                s.Name,
                Formatta(tipo, v),
                Formatta(tipo, s.Min),
                Formatta(tipo, s.Max)));
        }
    }

    /// <summary>Scrive il valore con l'unità di misura giusta per il tipo di sensore.</summary>
    public static string Formatta(string tipo, float? valore)
    {
        if (valore is not float v || float.IsNaN(v) || float.IsInfinity(v)) return "";
        return tipo switch
        {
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
}
