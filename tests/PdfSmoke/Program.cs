using CubeWatch.Core;

// Prova di verifica: crea un rapporto con dati inventati e lo salva in PDF.
// Serve per controllare l'esportazione anche su un computer senza Windows.
// Con "--aggiornamenti" prova invece il controllo delle nuove versioni su GitHub
if (args.Length > 0 && args[0] == "--aggiornamenti")
{
    var esito = await UpdateChecker.CheckAsync(new Version(0, 0, 1));
    var trovata = esito.Update;
    Console.WriteLine(esito.Error != null ? "Errore: " + esito.Error
        : trovata == null ? "Nessun aggiornamento trovato"
        : $"Trovata {trovata.Version}: {trovata.DownloadUrl} - {trovata.Notes}");
    return;
}

var percorso = args.Length > 0 ? args[0] : "prova.pdf";

var report = new HardwareReport { GeneratedAt = DateTime.Now, MachineName = "PC-DI-PROVA" };
report.Summary.Add(new Prop("Computer", "Produttore Fantasia Modello X1"));
report.Summary.Add(new Prop("Processore", "Processore di prova 8 core @ 3,6 GHz"));
report.Summary.Add(new Prop("Memoria RAM", "32 GB"));

string[] categorie = { "Processore (CPU)", "Memoria RAM", "Scheda video (GPU)", "Dischi e unità", "Rete", "USB e periferiche" };
foreach (var nome in categorie)
{
    var sez = new HardwareSection(nome.ToLowerInvariant(), nome);
    int quanti = nome.StartsWith("USB") ? 40 : 3;
    for (int i = 1; i <= quanti; i++)
    {
        var e = new DeviceEntry($"{nome} - dispositivo {i}");
        for (int k = 1; k <= 8; k++)
            e.Add($"Proprietà numero {k}", $"Valore {k} con accenti àèìòù e un testo abbastanza lungo da andare a capo se serve davvero, dispositivo {i}");
        sez.Entries.Add(e);
    }
    report.Sections.Add(sez);
}
report.Sections.Add(new HardwareSection("vuota", "Categoria senza dispositivi"));
report.Sections.Add(new HardwareSection("errore", "Categoria con errore") { Error = "Accesso negato (prova)" });

var sensori = new SensorSnapshot { TakenAt = DateTime.Now };
foreach (var hw in new[] { "CPU - Processore di prova", "GPU - Scheda video di prova", "Disco - SSD di prova" })
{
    for (int i = 0; i < 12; i++)
    {
        string tipo = i % 3 == 0 ? "Temperatura" : i % 3 == 1 ? "Carico" : "Frequenza";
        sensori.Rows.Add(new SensorRow($"{hw}/{i}", hw, tipo, $"Sensore {i}", "54,0 °C", "38,5 °C", "81,2 °C"));
    }
}

PdfExporter.Export(report, percorso, sensori);
Console.WriteLine($"PDF creato: {percorso} ({new FileInfo(percorso).Length} byte)");
