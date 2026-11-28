using System.Globalization;
using System.Management;
using Microsoft.Win32;

namespace CubeWatch.Core;

/// <summary>
/// Legge da Windows l'elenco completo dell'hardware e lo mette in un <see cref="HardwareReport"/>.
/// Ogni categoria è letta separatamente: se una fallisce, le altre funzionano comunque.
/// </summary>
public static class WmiCollector
{
    // Dati raccolti "strada facendo" per costruire il riepilogo iniziale
    private sealed class RiepilogoDati
    {
        public string? Computer, Os, Cpu, Scheda, Ram;
        public List<string> Gpu = new();
        public List<string> Dischi = new();
    }

    public static HardwareReport Collect(IProgress<string>? progress = null)
    {
        var report = new HardwareReport { GeneratedAt = DateTime.Now, MachineName = Environment.MachineName };
        var r = new RiepilogoDati();

        var passi = new (string Id, string Nome, Func<List<DeviceEntry>> Leggi)[]
        {
            ("sistema",   "Computer e sistema operativo", () => Sistema(r)),
            ("cpu",       "Processore (CPU)",             () => Processore(r)),
            ("scheda",    "Scheda madre e BIOS",          () => SchedaMadre(r)),
            ("ram",       "Memoria RAM",                  () => Memoria(r)),
            ("gpu",       "Scheda video (GPU)",           () => SchedaVideo(r)),
            ("monitor",   "Monitor",                      Monitor),
            ("dischi",    "Dischi e unità",               () => Dischi(r)),
            ("rete",      "Rete",                         Rete),
            ("audio",     "Audio",                        Audio),
            ("periferiche", "USB e periferiche",          Periferiche),
            ("stampanti", "Stampanti",                    Stampanti),
            ("batteria",  "Batteria",                     Batteria),
        };

        foreach (var passo in passi)
        {
            progress?.Report($"Lettura in corso: {passo.Nome}...");
            var sezione = new HardwareSection(passo.Id, passo.Nome);
            try
            {
                sezione.Entries.AddRange(passo.Leggi());
            }
            catch (Exception ex)
            {
                sezione.Error = ex.Message;
            }
            report.Sections.Add(sezione);
        }

        // Riepilogo iniziale
        AddSummary(report, "Computer", r.Computer);
        AddSummary(report, "Sistema operativo", r.Os);
        AddSummary(report, "Processore", r.Cpu);
        AddSummary(report, "Scheda madre", r.Scheda);
        AddSummary(report, "Memoria RAM", r.Ram);
        if (r.Gpu.Count > 0) AddSummary(report, "Scheda video", string.Join(" / ", r.Gpu));
        if (r.Dischi.Count > 0) AddSummary(report, "Dischi", string.Join(" / ", r.Dischi));

        return report;
    }

    private static void AddSummary(HardwareReport report, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value)) report.Summary.Add(new Prop(label, value));
    }

    // ------------------------------------------------------------------ Computer e sistema operativo

    private static List<DeviceEntry> Sistema(RiepilogoDati r)
    {
        var lista = new List<DeviceEntry>();

        var cs = Wmi.Query("SELECT * FROM Win32_ComputerSystem").FirstOrDefault();
        var prodotto = Wmi.Query("SELECT * FROM Win32_ComputerSystemProduct").FirstOrDefault();

        var pc = new DeviceEntry("Computer");
        if (cs != null)
        {
            string? tipo = Wmi.Num(cs, "PCSystemType") switch
            {
                1 => "Desktop",
                2 => "Portatile",
                3 => "Workstation",
                4 => "Server aziendale",
                5 => "Server per piccoli uffici",
                6 => "PC elettrodomestico",
                7 => "Server ad alte prestazioni",
                9 => "Tablet",
                _ => null,
            };
            pc.Add("Produttore", Wmi.Str(cs, "Manufacturer"))
              .Add("Modello", Wmi.Str(cs, "Model"))
              .Add("Tipo di PC", tipo)
              .Add("Tipo di sistema", Wmi.Str(cs, "SystemType"))
              .Add("Nome del computer", Wmi.Str(cs, "Name"))
              .Add("Dominio / gruppo di lavoro", Wmi.Str(cs, "Domain"))
              .Add("Utente collegato", Wmi.Str(cs, "UserName"));
            r.Computer = $"{Wmi.Str(cs, "Manufacturer")} {Wmi.Str(cs, "Model")}".Trim();
        }
        if (prodotto != null)
        {
            pc.Add("Numero di serie", Wmi.Str(prodotto, "IdentifyingNumber"))
              .Add("UUID", Wmi.Str(prodotto, "UUID"));
        }
        if (pc.Props.Count > 0) lista.Add(pc);

        var os = Wmi.Query("SELECT * FROM Win32_OperatingSystem").FirstOrDefault();
        if (os != null)
        {
            var e = new DeviceEntry("Sistema operativo");
            e.Add("Nome", Wmi.Str(os, "Caption"))
             .Add("Versione", Wmi.Str(os, "Version"))
             .Add("Build", Wmi.Str(os, "BuildNumber"))
             .Add("Architettura", Wmi.Str(os, "OSArchitecture"))
             .Add("Cartella di Windows", Wmi.Str(os, "WindowsDirectory"))
             .Add("Data di installazione", Fmt.WmiDate(Wmi.Str(os, "InstallDate")))
             .Add("Ultimo avvio", Fmt.WmiDate(Wmi.Str(os, "LastBootUpTime")));
            lista.Add(e);
            r.Os = $"{Wmi.Str(os, "Caption")} (build {Wmi.Str(os, "BuildNumber")})";
        }
        return lista;
    }

    // ------------------------------------------------------------------ Processore

    private static List<DeviceEntry> Processore(RiepilogoDati r)
    {
        var lista = new List<DeviceEntry>();
        int n = 0;
        foreach (var p in Wmi.Query("SELECT * FROM Win32_Processor"))
        {
            n++;
            string nome = Wmi.Str(p, "Name") ?? "Processore";
            var e = new DeviceEntry(nome);

            string? architettura = Wmi.Num(p, "Architecture") switch
            {
                0 => "x86 (32 bit)",
                5 => "ARM",
                9 => "x64 (64 bit)",
                12 => "ARM64",
                _ => null,
            };

            e.Add("Produttore", Wmi.Str(p, "Manufacturer"))
             .Add("Famiglia / descrizione", Wmi.Str(p, "Description"))
             .Add("Zoccolo (socket)", Wmi.Str(p, "SocketDesignation"))
             .Add("Core fisici", Wmi.Num(p, "NumberOfCores") is { } c ? Fmt.Num(c) : null)
             .Add("Thread (processori logici)", Wmi.Num(p, "NumberOfLogicalProcessors") is { } t ? Fmt.Num(t) : null)
             .Add("Frequenza massima", Wmi.Num(p, "MaxClockSpeed") is { } mx ? Fmt.Mhz(mx) : null)
             .Add("Frequenza attuale", Wmi.Num(p, "CurrentClockSpeed") is { } cu ? Fmt.Mhz(cu) : null)
             .Add("Cache L2", Wmi.Num(p, "L2CacheSize") is { } l2 && l2 > 0 ? Fmt.Bytes(l2 * 1024) : null)
             .Add("Cache L3", Wmi.Num(p, "L3CacheSize") is { } l3 && l3 > 0 ? Fmt.Bytes(l3 * 1024) : null)
             .Add("Architettura", architettura)
             .Add("Virtualizzazione attiva nel BIOS", Fmt.YesNo(Wmi.Bool(p, "VirtualizationFirmwareEnabled")))
             .Add("ID processore", Wmi.Str(p, "ProcessorId"))
             .Add("Carico attuale", Wmi.Num(p, "LoadPercentage") is { } l ? Fmt.Num(l) + " %" : null);
            lista.Add(e);

            if (n == 1) r.Cpu = nome.Trim();
        }
        return lista;
    }

    // ------------------------------------------------------------------ Scheda madre e BIOS

    private static List<DeviceEntry> SchedaMadre(RiepilogoDati r)
    {
        var lista = new List<DeviceEntry>();

        var bb = Wmi.Query("SELECT * FROM Win32_BaseBoard").FirstOrDefault();
        if (bb != null)
        {
            var e = new DeviceEntry("Scheda madre");
            e.Add("Produttore", Wmi.Str(bb, "Manufacturer"))
             .Add("Modello", Wmi.Str(bb, "Product"))
             .Add("Versione", Wmi.Str(bb, "Version"))
             .Add("Numero di serie", Wmi.Str(bb, "SerialNumber"));
            lista.Add(e);
            r.Scheda = $"{Wmi.Str(bb, "Manufacturer")} {Wmi.Str(bb, "Product")}".Trim();
        }

        var bios = Wmi.Query("SELECT * FROM Win32_BIOS").FirstOrDefault();
        if (bios != null)
        {
            var e = new DeviceEntry("BIOS / UEFI");
            e.Add("Produttore", Wmi.Str(bios, "Manufacturer"))
             .Add("Versione", Wmi.Str(bios, "SMBIOSBIOSVersion"))
             .Add("Data", Fmt.WmiDate(Wmi.Str(bios, "ReleaseDate"), conOra: false))
             .Add("Versione SMBIOS", Wmi.Num(bios, "SMBIOSMajorVersion") is { } ma && Wmi.Num(bios, "SMBIOSMinorVersion") is { } mi
                 ? $"{ma:0}.{mi:0}" : null)
             .Add("Numero di serie", Wmi.Str(bios, "SerialNumber"));
            lista.Add(e);
        }
        return lista;
    }

    // ------------------------------------------------------------------ Memoria RAM

    private static string? TipoRam(double? smbios) => smbios switch
    {
        20 => "DDR",
        21 => "DDR2",
        24 => "DDR3",
        26 => "DDR4",
        27 => "LPDDR",
        28 => "LPDDR2",
        29 => "LPDDR3",
        30 => "LPDDR4",
        34 => "DDR5",
        35 => "LPDDR5",
        _ => null,
    };

    private static List<DeviceEntry> Memoria(RiepilogoDati r)
    {
        var lista = new List<DeviceEntry>();

        var cs = Wmi.Query("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem").FirstOrDefault();
        var os = Wmi.Query("SELECT FreePhysicalMemory, TotalVirtualMemorySize, FreeVirtualMemory FROM Win32_OperatingSystem").FirstOrDefault();
        var matrice = Wmi.Query("SELECT * FROM Win32_PhysicalMemoryArray").FirstOrDefault();
        var moduli = Wmi.Query("SELECT * FROM Win32_PhysicalMemory");

        var tot = new DeviceEntry("Riepilogo memoria");
        double? totale = cs != null ? Wmi.Num(cs, "TotalPhysicalMemory") : null;
        if (totale != null)
        {
            tot.Add("Memoria installata", Fmt.Bytes(totale.Value));
            r.Ram = Fmt.Bytes(totale.Value);
        }
        if (os != null)
        {
            if (Wmi.Num(os, "FreePhysicalMemory") is { } libera)
                tot.Add("Memoria disponibile adesso", Fmt.Bytes(libera * 1024));
            if (Wmi.Num(os, "TotalVirtualMemorySize") is { } virt)
                tot.Add("Memoria virtuale totale (RAM + file di paging)", Fmt.Bytes(virt * 1024));
        }
        if (matrice != null)
        {
            tot.Add("Slot (alloggiamenti) totali", Wmi.Num(matrice, "MemoryDevices") is { } slot ? Fmt.Num(slot) : null);
            double? max = Wmi.Num(matrice, "MaxCapacityEx") ?? Wmi.Num(matrice, "MaxCapacity");
            if (max is > 0) tot.Add("Capacità massima supportata", Fmt.Bytes(max.Value * 1024));
        }
        tot.Add("Moduli installati", moduli.Count > 0 ? Fmt.Num(moduli.Count) : null);
        if (tot.Props.Count > 0) lista.Add(tot);

        int i = 0;
        foreach (var m in moduli)
        {
            i++;
            string posizione = Wmi.Str(m, "DeviceLocator") ?? $"Modulo {i}";
            var e = new DeviceEntry($"Modulo RAM {i} - {posizione}");

            double? tipoSm = Wmi.Num(m, "SMBIOSMemoryType");
            string? tipo = TipoRam(tipoSm);
            string? forma = Wmi.Num(m, "FormFactor") switch
            {
                8 => "DIMM (desktop)",
                12 => "SO-DIMM (portatile)",
                _ => null,
            };

            e.Add("Posizione", Wmi.Str(m, "BankLabel") is { } b ? $"{posizione} ({b})" : posizione)
             .Add("Capacità", Wmi.Num(m, "Capacity") is { } cap ? Fmt.Bytes(cap) : null)
             .Add("Tipo", tipo)
             .Add("Formato", forma)
             .Add("Velocità nominale", Wmi.Num(m, "Speed") is { } sp && sp > 0 ? Fmt.Num(sp) + " MT/s" : null)
             .Add("Velocità configurata", Wmi.Num(m, "ConfiguredClockSpeed") is { } cc && cc > 0 ? Fmt.Num(cc) + " MT/s" : null)
             .Add("Tensione configurata", Wmi.Num(m, "ConfiguredVoltage") is { } v && v > 0 ? Fmt.Num(v / 1000.0, 2) + " V" : null)
             .Add("Produttore", Wmi.Str(m, "Manufacturer"))
             .Add("Codice prodotto", Wmi.Str(m, "PartNumber"))
             .Add("Numero di serie", Wmi.Str(m, "SerialNumber"));
            lista.Add(e);
        }
        return lista;
    }

    // ------------------------------------------------------------------ Scheda video

    /// <summary>
    /// WMI dice sempre "massimo 4 GB" per la memoria video (limite di Windows).
    /// Il valore vero si trova nel registro di sistema: lo cerchiamo lì.
    /// </summary>
    private static double? MemoriaVideoDalRegistro(string nomeScheda)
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

                var v = k.GetValue("HardwareInformation.qwMemorySize");
                if (v is long l && l > 0) return l;
                if (v is byte[] b && b.Length >= 8) return BitConverter.ToUInt64(b, 0);
            }
        }
        catch
        {
            // se non si riesce a leggere si usa il valore di WMI
        }
        return null;
    }

    private static List<DeviceEntry> SchedaVideo(RiepilogoDati r)
    {
        var lista = new List<DeviceEntry>();
        var nvidia = GpuDetails.LeggiNvidia(); // dati extra NVIDIA (vuoto se non ci sono schede NVIDIA)

        foreach (var g in Wmi.Query("SELECT * FROM Win32_VideoController"))
        {
            string nome = Wmi.Str(g, "Name") ?? "Scheda video";
            var e = new DeviceEntry(nome);

            double? vram = MemoriaVideoDalRegistro(nome);
            string? vramTesto = null;
            if (vram != null) vramTesto = Fmt.Bytes(vram.Value);
            else if (Wmi.Num(g, "AdapterRAM") is { } ar && ar > 0)
                vramTesto = Fmt.Bytes(ar) + (ar >= 4294967295 - 1 ? " (o più: Windows non indica oltre 4 GB)" : "");

            string? risoluzione = Wmi.Num(g, "CurrentHorizontalResolution") is { } h && Wmi.Num(g, "CurrentVerticalResolution") is { } v
                ? $"{h:0} x {v:0}" : null;

            e.Add("Produttore", Wmi.Str(g, "AdapterCompatibility"))
             .Add("Processore grafico", Wmi.Str(g, "VideoProcessor"))
             .Add("Memoria video", vramTesto)
             .Add("Versione driver", Wmi.Str(g, "DriverVersion"))
             .Add("Data driver", Fmt.WmiDate(Wmi.Str(g, "DriverDate"), conOra: false))
             .Add("Risoluzione attuale", risoluzione)
             .Add("Frequenza di aggiornamento", Wmi.Num(g, "CurrentRefreshRate") is { } hz && hz > 0 ? Fmt.Num(hz) + " Hz" : null)
             .Add("Profondità colore", Wmi.Num(g, "CurrentBitsPerPixel") is { } bpp && bpp > 0 ? Fmt.Num(bpp) + " bit" : null)
             .Add("Stato", Wmi.Str(g, "Status"));

            string? pnp = Wmi.Str(g, "PNPDeviceID");
            GpuDetails.AggiungiIdPci(e, pnp);
            GpuDetails.AggiungiPcie(e, pnp);

            bool eNvidia = pnp != null && pnp.Contains("VEN_10DE", StringComparison.OrdinalIgnoreCase);
            if (!nvidia.TryGetValue(nome, out var extra) && eNvidia && nvidia.Count == 1)
                extra = nvidia.Values.First(); // nomi leggermente diversi, ma c'è una sola scheda NVIDIA
            if (extra != null)
                foreach (var p in extra) e.Add(p.Label, p.Value);
            if (!e.Props.Any(p => p.Label.StartsWith("Versione BIOS")))
                e.Add("Versione BIOS (VBIOS)", GpuDetails.BiosDalRegistro(nome));
            if (eNvidia && extra == null)
                e.Add("Dettagli NVIDIA", "Non disponibili: la libreria NVML dei driver NVIDIA non risponde.");

            e.Add("ID dispositivo", pnp);
            lista.Add(e);

            r.Gpu.Add(vramTesto != null ? $"{nome} ({vramTesto})" : nome);
        }
        return lista;
    }

    // ------------------------------------------------------------------ Monitor

    private static readonly Dictionary<string, string> ProduttoriMonitor = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SAM"] = "Samsung", ["SDC"] = "Samsung Display", ["GSM"] = "LG Electronics", ["LGD"] = "LG Display",
        ["DEL"] = "Dell", ["AOC"] = "AOC", ["ACR"] = "Acer", ["AUS"] = "ASUS", ["BNQ"] = "BenQ",
        ["LEN"] = "Lenovo", ["HWP"] = "HP", ["HPN"] = "HP", ["PHL"] = "Philips", ["MSI"] = "MSI",
        ["VSC"] = "ViewSonic", ["SNY"] = "Sony", ["IVM"] = "Iiyama", ["GBT"] = "Gigabyte",
        ["CMN"] = "Chimei Innolux", ["BOE"] = "BOE", ["AUO"] = "AU Optronics", ["NEC"] = "NEC",
        ["APP"] = "Apple", ["EIZ"] = "Eizo", ["MEI"] = "Panasonic", ["TSB"] = "Toshiba", ["HSD"] = "HannStar",
    };

    private static List<DeviceEntry> Monitor()
    {
        var lista = new List<DeviceEntry>();
        const string scope = @"root\wmi";

        // Dimensioni fisiche, indicizzate per identificativo del monitor
        var dimensioni = new Dictionary<string, (double H, double V)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var p in Wmi.Query("SELECT * FROM WmiMonitorBasicDisplayParams", scope))
            {
                if (Wmi.Str(p, "InstanceName") is { } inst && Wmi.Num(p, "MaxHorizontalImageSize") is { } h && Wmi.Num(p, "MaxVerticalImageSize") is { } v)
                    dimensioni[inst] = (h, v);
            }
        }
        catch { /* facoltativo */ }

        try
        {
            int n = 0;
            foreach (var m in Wmi.Query("SELECT * FROM WmiMonitorID", scope))
            {
                n++;
                string? codice = Wmi.DecodeChars(Wmi.Raw(m, "ManufacturerName"));
                string? produttore = codice != null && ProduttoriMonitor.TryGetValue(codice, out var nomeProd) ? nomeProd : codice;
                string? modello = Wmi.DecodeChars(Wmi.Raw(m, "UserFriendlyName"));
                var e = new DeviceEntry(string.IsNullOrWhiteSpace(modello) ? $"Monitor {n}" : modello!);

                string? dim = null;
                if (Wmi.Str(m, "InstanceName") is { } inst && dimensioni.TryGetValue(inst, out var d) && d.H > 0 && d.V > 0)
                {
                    double pollici = Math.Sqrt(d.H * d.H + d.V * d.V) / 2.54;
                    dim = $"{d.H:0} x {d.V:0} cm (circa {pollici:0.0} pollici)".Replace('.', ',');
                }

                string? data = Wmi.Num(m, "YearOfManufacture") is { } anno && anno > 1990
                    ? (Wmi.Num(m, "WeekOfManufacture") is { } sett && sett > 0 ? $"settimana {sett:0} del {anno:0}" : $"{anno:0}")
                    : null;

                e.Add("Produttore", produttore)
                 .Add("Codice prodotto", Wmi.DecodeChars(Wmi.Raw(m, "ProductCodeID")))
                 .Add("Numero di serie", Wmi.DecodeChars(Wmi.Raw(m, "SerialNumberID")))
                 .Add("Dimensioni dello schermo", dim)
                 .Add("Data di produzione", data)
                 .Add("Attivo", Fmt.YesNo(Wmi.Bool(m, "Active")));
                lista.Add(e);
            }
        }
        catch { /* si prova il metodo alternativo */ }

        // Metodo alternativo, meno preciso, se il primo non ha trovato nulla
        if (lista.Count == 0)
        {
            foreach (var m in Wmi.Query("SELECT * FROM Win32_DesktopMonitor"))
            {
                var e = new DeviceEntry(Wmi.Str(m, "Name") ?? "Monitor");
                e.Add("Produttore", Wmi.Str(m, "MonitorManufacturer"))
                 .Add("Tipo", Wmi.Str(m, "MonitorType"))
                 .Add("Risoluzione", Wmi.Num(m, "ScreenWidth") is { } w && Wmi.Num(m, "ScreenHeight") is { } h ? $"{w:0} x {h:0}" : null)
                 .Add("Stato", Wmi.Str(m, "Status"));
                lista.Add(e);
            }
        }
        return lista;
    }

    // ------------------------------------------------------------------ Dischi

    private static List<DeviceEntry> Dischi(RiepilogoDati r)
    {
        var lista = new List<DeviceEntry>();

        // Informazioni extra (SSD/HDD, NVMe, salute) dall'archivio moderno di Windows. Facoltative.
        var extra = new Dictionary<string, ManagementObject>();
        try
        {
            foreach (var d in Wmi.Query("SELECT * FROM MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage"))
                if (Wmi.Str(d, "DeviceId") is { } id) extra[id] = d;
        }
        catch { /* non disponibile su alcuni PC: si va avanti senza */ }

        foreach (var d in Wmi.Query("SELECT * FROM Win32_DiskDrive"))
        {
            string modello = Wmi.Str(d, "Model") ?? "Disco";
            var e = new DeviceEntry($"Disco fisico - {modello}");

            string? tipo = null, bus = null, salute = null;
            if (Wmi.Str(d, "Index") is { } indice && extra.TryGetValue(indice, out var x))
            {
                tipo = Wmi.Num(x, "MediaType") switch { 3 => "HDD (disco meccanico)", 4 => "SSD", 5 => "SCM", _ => null };
                bus = Wmi.Num(x, "BusType") switch
                {
                    1 => "SCSI", 3 => "ATA", 7 => "USB", 8 => "RAID", 10 => "SAS", 11 => "SATA",
                    12 => "SD", 13 => "MMC", 17 => "NVMe", _ => null,
                };
                salute = Wmi.Num(x, "HealthStatus") switch { 0 => "Buona", 1 => "Attenzione", 2 => "Problemi", _ => null };
            }

            double? dim = Wmi.Num(d, "Size");
            e.Add("Modello", modello)
             .Add("Tipo", tipo)
             .Add("Connessione", bus ?? Wmi.Str(d, "InterfaceType"))
             .Add("Capacità", dim is { } s ? Fmt.Bytes(s) : null)
             .Add("Partizioni", Wmi.Num(d, "Partitions") is { } pt ? Fmt.Num(pt) : null)
             .Add("Versione firmware", Wmi.Str(d, "FirmwareRevision"))
             .Add("Numero di serie", Wmi.Str(d, "SerialNumber"))
             .Add("Salute", salute)
             .Add("Stato", Wmi.Str(d, "Status"));
            lista.Add(e);

            r.Dischi.Add(dim is { } sz ? $"{modello} ({Fmt.Bytes(sz)})" : modello);
        }

        foreach (var v in Wmi.Query("SELECT * FROM Win32_LogicalDisk"))
        {
            string lettera = Wmi.Str(v, "DeviceID") ?? "?";
            string? nomeVol = Wmi.Str(v, "VolumeName");
            var e = new DeviceEntry($"Volume {lettera}" + (nomeVol != null ? $" - {nomeVol}" : ""));

            string? tipo = Wmi.Num(v, "DriveType") switch
            {
                2 => "Rimovibile (chiavetta, scheda SD)",
                3 => "Disco locale",
                4 => "Unità di rete",
                5 => "CD / DVD",
                6 => "Disco RAM",
                _ => null,
            };

            double? tot = Wmi.Num(v, "Size"), libero = Wmi.Num(v, "FreeSpace");
            string? usato = null;
            if (tot is > 0 && libero != null)
                usato = $"{Fmt.Bytes(tot.Value - libero.Value)} ({Fmt.Num((tot.Value - libero.Value) / tot.Value * 100)} %)";

            e.Add("Tipo", tipo)
             .Add("File system", Wmi.Str(v, "FileSystem"))
             .Add("Capacità", tot is > 0 ? Fmt.Bytes(tot.Value) : null)
             .Add("Spazio usato", usato)
             .Add("Spazio libero", libero is { } l && tot is > 0 ? Fmt.Bytes(l) : null)
             .Add("Numero di serie del volume", Wmi.Str(v, "VolumeSerialNumber"));
            lista.Add(e);
        }
        return lista;
    }

    // ------------------------------------------------------------------ Rete

    private static List<DeviceEntry> Rete()
    {
        var lista = new List<DeviceEntry>();

        var configurazioni = new Dictionary<int, ManagementObject>();
        foreach (var c in Wmi.Query("SELECT * FROM Win32_NetworkAdapterConfiguration"))
            if (Wmi.Num(c, "Index") is { } idx) configurazioni[(int)idx] = c;

        foreach (var a in Wmi.Query("SELECT * FROM Win32_NetworkAdapter WHERE PhysicalAdapter = TRUE"))
        {
            var e = new DeviceEntry(Wmi.Str(a, "Name") ?? "Scheda di rete");

            string? stato = Wmi.Num(a, "NetConnectionStatus") switch
            {
                0 => "Disconnessa",
                1 => "Connessione in corso",
                2 => "Connessa",
                3 => "Disconnessione in corso",
                4 => "Hardware non presente",
                5 => "Hardware disabilitato",
                6 => "Hardware con problemi",
                7 => "Cavo scollegato / nessun segnale",
                _ => null,
            };

            e.Add("Produttore", Wmi.Str(a, "Manufacturer"))
             .Add("Nome della connessione", Wmi.Str(a, "NetConnectionID"))
             .Add("Stato", stato)
             .Add("Indirizzo MAC", Wmi.Str(a, "MACAddress"))
             .Add("Velocità", Wmi.Num(a, "Speed") is { } sp && sp > 0 && sp < 1e15 ? Fmt.Bps(sp) : null);

            if (Wmi.Num(a, "DeviceID") is { } id && configurazioni.TryGetValue((int)id, out var cfg))
            {
                e.Add("Indirizzi IP", Wmi.Str(cfg, "IPAddress"))
                 .Add("Gateway", Wmi.Str(cfg, "DefaultIPGateway"))
                 .Add("Server DNS", Wmi.Str(cfg, "DNSServerSearchOrder"))
                 .Add("DHCP attivo", Fmt.YesNo(Wmi.Bool(cfg, "DHCPEnabled")));
            }
            lista.Add(e);
        }
        return lista;
    }

    // ------------------------------------------------------------------ Audio

    private static List<DeviceEntry> Audio()
    {
        var lista = new List<DeviceEntry>();
        foreach (var s in Wmi.Query("SELECT * FROM Win32_SoundDevice"))
        {
            var e = new DeviceEntry(Wmi.Str(s, "Name") ?? "Dispositivo audio");
            e.Add("Produttore", Wmi.Str(s, "Manufacturer"))
             .Add("Stato", Wmi.Str(s, "Status"))
             .Add("ID dispositivo", Wmi.Str(s, "PNPDeviceID"));
            lista.Add(e);
        }
        return lista;
    }

    // ------------------------------------------------------------------ USB e periferiche

    private static readonly Dictionary<string, string> CategoriePeriferiche = new(StringComparer.OrdinalIgnoreCase)
    {
        ["USB"] = "USB",
        ["Keyboard"] = "Tastiera",
        ["Mouse"] = "Mouse",
        ["HIDClass"] = "Dispositivo di input (HID)",
        ["Bluetooth"] = "Bluetooth",
        ["Camera"] = "Fotocamera / webcam",
        ["Image"] = "Immagini / scanner",
        ["Biometric"] = "Lettore biometrico",
        ["SmartCardReader"] = "Lettore di smart card",
        ["WPD"] = "Dispositivo portatile (telefono, fotocamera)",
        ["Ports"] = "Porte (COM / LPT)",
        ["Modem"] = "Modem",
    };

    private static List<DeviceEntry> Periferiche()
    {
        var filtro = string.Join(" OR ", CategoriePeriferiche.Keys.Select(k => $"PNPClass = '{k}'"));
        var trovati = new List<(string Categoria, string Nome, ManagementObject Obj)>();

        foreach (var d in Wmi.Query($"SELECT * FROM Win32_PnPEntity WHERE {filtro}"))
        {
            string? nome = Wmi.Str(d, "Name");
            if (nome == null) continue;
            string classe = Wmi.Str(d, "PNPClass") ?? "";
            string categoria = CategoriePeriferiche.TryGetValue(classe, out var c) ? c : classe;
            trovati.Add((categoria, nome, d));
        }

        var lista = new List<DeviceEntry>();
        foreach (var (categoria, nome, d) in trovati.OrderBy(t => t.Categoria).ThenBy(t => t.Nome))
        {
            var e = new DeviceEntry(nome);
            e.Add("Categoria", categoria)
             .Add("Produttore", Wmi.Str(d, "Manufacturer"))
             .Add("Stato", Wmi.Str(d, "Status"))
             .Add("ID dispositivo", Wmi.Str(d, "DeviceID"));
            lista.Add(e);
        }
        return lista;
    }

    // ------------------------------------------------------------------ Stampanti

    private static List<DeviceEntry> Stampanti()
    {
        var lista = new List<DeviceEntry>();
        foreach (var p in Wmi.Query("SELECT * FROM Win32_Printer"))
        {
            var e = new DeviceEntry(Wmi.Str(p, "Name") ?? "Stampante");
            e.Add("Driver", Wmi.Str(p, "DriverName"))
             .Add("Porta", Wmi.Str(p, "PortName"))
             .Add("Predefinita", Fmt.YesNo(Wmi.Bool(p, "Default")))
             .Add("Di rete", Fmt.YesNo(Wmi.Bool(p, "Network")))
             .Add("Condivisa", Fmt.YesNo(Wmi.Bool(p, "Shared")));
            lista.Add(e);
        }
        return lista;
    }

    // ------------------------------------------------------------------ Batteria

    private static List<DeviceEntry> Batteria()
    {
        var lista = new List<DeviceEntry>();
        foreach (var b in Wmi.Query("SELECT * FROM Win32_Battery"))
        {
            var e = new DeviceEntry(Wmi.Str(b, "Name") ?? "Batteria");

            string? stato = Wmi.Num(b, "BatteryStatus") switch
            {
                1 => "In scarica",
                2 => "Collegata all'alimentatore",
                3 => "Carica completa",
                4 => "Bassa",
                5 => "Critica",
                6 or 7 or 8 or 9 => "In carica",
                11 => "Parzialmente carica",
                _ => null,
            };
            string? chimica = Wmi.Num(b, "Chemistry") switch
            {
                1 => "Altro", 3 => "Piombo-acido", 4 => "Nichel-cadmio", 5 => "Nichel-metallo idruro",
                6 => "Ioni di litio", 7 => "Zinco-aria", 8 => "Litio-polimero", _ => null,
            };
            double? minuti = Wmi.Num(b, "EstimatedRunTime");

            e.Add("Carica residua", Wmi.Num(b, "EstimatedChargeRemaining") is { } c ? Fmt.Num(c) + " %" : null)
             .Add("Stato", stato)
             .Add("Autonomia stimata", minuti is > 0 and < 71582788 ? $"{minuti:0} minuti" : null)
             .Add("Tecnologia", chimica)
             .Add("Produttore", Wmi.Str(b, "Manufacturer"));
            lista.Add(e);
        }
        return lista;
    }
}
