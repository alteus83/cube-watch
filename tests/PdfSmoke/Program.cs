using CubeWatch.Core;

// Prova di verifica: crea un rapporto con dati inventati e lo salva in PDF.
// Serve per controllare l'esportazione anche su un computer senza Windows.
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

PdfExporter.Export(report, percorso);
Console.WriteLine($"PDF creato: {percorso} ({new FileInfo(percorso).Length} byte)");
