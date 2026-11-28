using System.Drawing.Drawing2D;
using CubeWatch.Sensors;

namespace CubeWatch.App;

/// <summary>
/// Grafico dell'andamento dei sensori negli ultimi minuti.
/// Disegnato "a mano" (senza librerie esterne) per tenere il programma leggero.
/// </summary>
internal sealed class SensorChart : Control
{
    /// <summary>Una linea del grafico: un sensore con i suoi valori nel tempo.</summary>
    public sealed record Serie(string Nome, string Tipo, IReadOnlyList<(DateTime Ora, float Valore)> Punti);

    public static readonly Color[] Colori =
    {
        Color.FromArgb(31, 119, 180), Color.FromArgb(214, 39, 40), Color.FromArgb(44, 160, 44),
        Color.FromArgb(255, 127, 14), Color.FromArgb(148, 103, 189), Color.FromArgb(23, 190, 207),
    };

    public TimeSpan Finestra { get; set; } = TimeSpan.FromMinutes(10);

    private IReadOnlyList<Serie> _serie = Array.Empty<Serie>();

    public SensorChart()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 8.5f);
    }

    public void Imposta(IReadOnlyList<Serie> serie)
    {
        _serie = serie;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);

        using var testoGrigio = new SolidBrush(Color.FromArgb(110, 110, 110));
        if (_serie.Count == 0 || _serie.All(s => s.Punti.Count == 0))
        {
            const string invito = "Seleziona uno o più sensori nell'elenco (Ctrl+clic per sceglierne più di uno) per vederne il grafico.";
            var formato = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(invito, Font, testoGrigio, ClientRectangle, formato);
            return;
        }

        // Spazi: a sinistra per i valori, in basso per il tempo, in alto per la legenda
        int altezzaRiga = Font.Height + 2;
        int righeLegenda = (int)Math.Ceiling(_serie.Count / 3.0);
        var area = new Rectangle(80, 8 + righeLegenda * altezzaRiga, Width - 80 - 16, Height - 8 - righeLegenda * altezzaRiga - 24);
        if (area.Width < 50 || area.Height < 30) return;

        DateTime adesso = DateTime.Now;
        DateTime inizio = adesso - Finestra;

        // Valori minimo e massimo per la scala (comune a tutte le linee)
        var visibili = _serie.SelectMany(s => s.Punti).Where(p => p.Ora >= inizio).Select(p => p.Valore).ToList();
        if (visibili.Count == 0) return;
        float min = visibili.Min(), max = visibili.Max();
        if (Math.Abs(max - min) < 0.0001f)
        {
            float margine = Math.Max(1f, Math.Abs(max) * 0.05f);
            min -= margine;
            max += margine;
        }
        else
        {
            float margine = (max - min) * 0.08f;
            min -= margine;
            max += margine;
        }
        if (min < 0 && visibili.Min() >= 0) min = 0; // niente valori negativi se non ci sono

        // Griglia orizzontale con i valori
        string tipoScala = _serie[0].Tipo;
        string nomeScala = _serie[0].Nome;
        using var penGriglia = new Pen(Color.FromArgb(230, 230, 230));
        using var penAssi = new Pen(Color.FromArgb(180, 180, 180));
        var destra = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        const int divisioni = 4;
        for (int i = 0; i <= divisioni; i++)
        {
            float valore = min + (max - min) * i / divisioni;
            int y = area.Bottom - (int)(area.Height * (double)i / divisioni);
            g.DrawLine(penGriglia, area.Left, y, area.Right, y);
            string etichetta = SensorMonitor.Formatta(tipoScala, valore, nomeScala);
            int parentesi = etichetta.IndexOf(" (", StringComparison.Ordinal);
            if (parentesi > 0) etichetta = etichetta[..parentesi]; // niente "(cicli)" sull'asse
            g.DrawString(etichetta, Font, testoGrigio, new RectangleF(0, y - altezzaRiga / 2f, area.Left - 6, altezzaRiga), destra);
        }

        // Asse del tempo
        g.DrawRectangle(penAssi, area);
        var centro = new StringFormat { Alignment = StringAlignment.Center };
        int minuti = (int)Finestra.TotalMinutes;
        for (int m = 0; m <= minuti; m += Math.Max(1, minuti / 5))
        {
            int x = area.Right - (int)(area.Width * (double)m / minuti);
            g.DrawLine(penGriglia, x, area.Top, x, area.Bottom);
            string t = m == 0 ? "adesso" : $"-{m} min";
            g.DrawString(t, Font, testoGrigio, new RectangleF(x - 40, area.Bottom + 4, 80, altezzaRiga), centro);
        }

        // Linee dei sensori
        g.SetClip(area);
        for (int i = 0; i < _serie.Count; i++)
        {
            var punti = _serie[i].Punti.Where(p => p.Ora >= inizio).ToList();
            if (punti.Count == 0) continue;
            var pt = punti.Select(p => new PointF(
                area.Left + (float)((p.Ora - inizio).TotalSeconds / Finestra.TotalSeconds * area.Width),
                area.Bottom - (p.Valore - min) / (max - min) * area.Height)).ToArray();
            using var pen = new Pen(Colori[i % Colori.Length], 2f);
            if (pt.Length == 1) g.FillEllipse(new SolidBrush(pen.Color), pt[0].X - 2, pt[0].Y - 2, 4, 4);
            else g.DrawLines(pen, pt);
        }
        g.ResetClip();

        // Legenda in alto (valore attuale accanto al nome)
        int colonna = Math.Max(150, (Width - 80) / 3);
        for (int i = 0; i < _serie.Count; i++)
        {
            int x = 80 + (i % 3) * colonna;
            int y = 4 + (i / 3) * altezzaRiga;
            using var pennello = new SolidBrush(Colori[i % Colori.Length]);
            g.FillRectangle(pennello, x, y + altezzaRiga / 2 - 3, 12, 6);
            var ultimo = _serie[i].Punti.Count > 0 ? _serie[i].Punti[^1].Valore : (float?)null;
            string valore = ultimo is float u ? SensorMonitor.Formatta(_serie[i].Tipo, u, _serie[i].Nome) : "";
            string testo = $"{_serie[i].Nome}: {valore}";
            g.DrawString(testo, Font, Brushes.Black, new RectangleF(x + 16, y, colonna - 20, altezzaRiga),
                new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
        }
    }
}
