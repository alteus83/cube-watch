using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace CubeWatch.Core;

/// <summary>Crea il rapporto PDF con tutte le informazioni raccolte.</summary>
public static class PdfExporter
{
    private const string ColoreTitolo = "#1F3A5F";   // blu scuro
    private const string ColoreEtichetta = "#555555"; // grigio per i nomi delle righe
    private const string ColoreLinea = "#DDDDDD";     // grigio chiaro per le linee

    /// <param name="sensori">Valori dei sensori da includere (facoltativo).</param>
    public static void Export(HardwareReport report, string percorsoFile, SensorSnapshot? sensori = null)
    {
        // Licenza gratuita "Community" di QuestPDF (uso personale / piccole realtà)
        QuestPDF.Settings.License = LicenseType.Community;

        // Usa i caratteri già installati in Windows (Segoe UI / Arial): il carattere interno
        // della libreria non è disponibile quando il programma è un unico file .exe
        QuestPDF.Settings.UseSystemFonts = true;
        // Se un carattere dell'elenco manca, usa il primo disponibile invece di fermarsi con un errore
        QuestPDF.Settings.ThrowOnMissingFontFamilies = false;

        // Il PDF viene creato prima in memoria e scritto su disco solo se è completo:
        // così, in caso di errore, non resta un file vuoto.
        byte[] contenuto = Document.Create(documento =>
        {
            documento.Page(pagina =>
            {
                pagina.Size(PageSizes.A4);
                pagina.Margin(32);
                pagina.DefaultTextStyle(s => s.FontSize(9.5f).FontFamily("Segoe UI", "Arial", "DejaVu Sans"));

                pagina.Header().PaddingBottom(10).Column(col =>
                {
                    col.Item().Row(riga =>
                    {
                        riga.RelativeItem().Text("CubeWatch").FontSize(22).Bold().FontColor(ColoreTitolo);
                        riga.ConstantItem(220).AlignRight().AlignBottom()
                            .Text($"Generato il {Fmt.DataOra(report.GeneratedAt)}").FontColor(ColoreEtichetta);
                    });
                    col.Item().Text($"Rapporto hardware del computer \"{report.MachineName}\"").FontSize(11).FontColor(ColoreEtichetta);
                    col.Item().PaddingTop(4).LineHorizontal(1.5f).LineColor(ColoreTitolo);
                });

                pagina.Content().Column(col =>
                {
                    col.Spacing(12);

                    if (report.Summary.Count > 0)
                    {
                        col.Item().Column(sez =>
                        {
                            sez.Item().Element(c => IntestazioneSezione(c, "Riepilogo"));
                            sez.Item().PaddingTop(4).Element(c => TabellaProprieta(c, report.Summary));
                        });
                    }

                    foreach (var sezione in report.Sections)
                    {
                        col.Item().Column(sez =>
                        {
                            sez.Item().EnsureSpace(110).Element(c => IntestazioneSezione(c, sezione.Name));

                            if (sezione.Error != null)
                            {
                                sez.Item().PaddingTop(4).Text($"Non è stato possibile leggere questa categoria: {sezione.Error}")
                                    .FontColor(Colors.Red.Darken2);
                            }
                            else if (sezione.Entries.Count == 0)
                            {
                                sez.Item().PaddingTop(4).Text("Nessun dispositivo rilevato.").Italic().FontColor(ColoreEtichetta);
                            }

                            foreach (var voce in sezione.Entries)
                            {
                                sez.Item().PaddingTop(8).ShowEntire().Column(v =>
                                {
                                    v.Item().Text(voce.Title).Bold().FontSize(10.5f);
                                    v.Item().PaddingTop(2).Element(c => TabellaProprieta(c, voce.Props));
                                });
                            }
                        });
                    }

                    if (sensori != null && sensori.Rows.Count > 0)
                        col.Item().Element(c => SezioneSensori(c, sensori));
                });

                pagina.Footer().AlignCenter().Text(t =>
                {
                    t.DefaultTextStyle(s => s.FontSize(8).FontColor(ColoreEtichetta));
                    t.Span("CubeWatch - pagina ");
                    t.CurrentPageNumber();
                    t.Span(" di ");
                    t.TotalPages();
                });
            });
        }).GeneratePdf();

        if (contenuto.Length == 0)
            throw new InvalidOperationException("Il PDF generato è vuoto.");
        File.WriteAllBytes(percorsoFile, contenuto);
    }

    private static void IntestazioneSezione(IContainer c, string titolo)
    {
        c.Background(ColoreTitolo).PaddingVertical(4).PaddingHorizontal(8)
            .Text(titolo).FontSize(12).Bold().FontColor(Colors.White);
    }

    private static void SezioneSensori(IContainer c, SensorSnapshot sensori)
    {
        c.Column(sez =>
        {
            sez.Item().EnsureSpace(110).Element(x => IntestazioneSezione(x, "Sensori in tempo reale"));
            sez.Item().PaddingTop(4)
                .Text($"Valori letti il {Fmt.DataOra(sensori.TakenAt)}. Minimo e massimo sono quelli registrati da quando il programma è aperto.")
                .FontColor(ColoreEtichetta).Italic();

            foreach (var gruppo in sensori.Rows.GroupBy(r => r.Hardware))
            {
                sez.Item().PaddingTop(8).Column(v =>
                {
                    v.Item().EnsureSpace(60).Text(gruppo.Key).Bold().FontSize(10.5f);
                    v.Item().PaddingTop(2).Table(t =>
                    {
                        t.ColumnsDefinition(cd =>
                        {
                            cd.ConstantColumn(95);
                            cd.RelativeColumn();
                            cd.ConstantColumn(72);
                            cd.ConstantColumn(72);
                            cd.ConstantColumn(72);
                        });

                        t.Header(h =>
                        {
                            foreach (var titolo in new[] { "Tipo", "Sensore", "Attuale", "Minimo", "Massimo" })
                                h.Cell().BorderBottom(1).BorderColor(ColoreEtichetta).PaddingVertical(2)
                                    .Text(titolo).Bold().FontColor(ColoreEtichetta);
                        });

                        foreach (var r in gruppo)
                        {
                            foreach (var testo in new[] { r.Category, r.Name, r.Value, r.Min, r.Max })
                                t.Cell().BorderBottom(0.5f).BorderColor(ColoreLinea).PaddingVertical(2).PaddingRight(4)
                                    .Text(testo);
                        }
                    });
                });
            }
        });
    }

    private static void TabellaProprieta(IContainer c, List<Prop> righe)
    {
        c.Table(tabella =>
        {
            tabella.ColumnsDefinition(cd =>
            {
                cd.ConstantColumn(165);
                cd.RelativeColumn();
            });

            foreach (var p in righe)
            {
                tabella.Cell().BorderBottom(0.5f).BorderColor(ColoreLinea).PaddingVertical(2).PaddingRight(6)
                    .Text(p.Label).FontColor(ColoreEtichetta);
                tabella.Cell().BorderBottom(0.5f).BorderColor(ColoreLinea).PaddingVertical(2)
                    .Text(p.Value);
            }
        });
    }
}
