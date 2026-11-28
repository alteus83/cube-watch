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

    public static void Export(HardwareReport report, string percorsoFile)
    {
        // Licenza gratuita "Community" di QuestPDF (uso personale / piccole realtà)
        QuestPDF.Settings.License = LicenseType.Community;

        Document.Create(documento =>
        {
            documento.Page(pagina =>
            {
                pagina.Size(PageSizes.A4);
                pagina.Margin(32);
                pagina.DefaultTextStyle(s => s.FontSize(9.5f));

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
        }).GeneratePdf(percorsoFile);
    }

    private static void IntestazioneSezione(IContainer c, string titolo)
    {
        c.Background(ColoreTitolo).PaddingVertical(4).PaddingHorizontal(8)
            .Text(titolo).FontSize(12).Bold().FontColor(Colors.White);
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
