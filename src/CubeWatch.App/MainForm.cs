using System.Diagnostics;
using System.Text;
using CubeWatch.Core;

namespace CubeWatch.App;

/// <summary>
/// La finestra principale: a sinistra l'elenco delle categorie,
/// a destra i dettagli, in alto i pulsanti "Aggiorna" ed "Esporta PDF".
/// </summary>
public sealed class MainForm : Form
{
    private const string NomeRiepilogo = "Riepilogo";

    private readonly ListBox _categorie = new()
    {
        Dock = DockStyle.Fill,
        IntegralHeight = false,
        BorderStyle = BorderStyle.None,
        Font = new Font("Segoe UI", 10.5f),
    };

    private readonly ListView _dettagli = new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        ShowGroups = true,
        HeaderStyle = ColumnHeaderStyle.None,
        BorderStyle = BorderStyle.None,
        MultiSelect = true,
        Font = new Font("Segoe UI", 9.5f),
    };

    private readonly ToolStripButton _btnAggiorna = new("Aggiorna") { DisplayStyle = ToolStripItemDisplayStyle.Text };
    private readonly ToolStripButton _btnPdf = new("Esporta PDF...") { DisplayStyle = ToolStripItemDisplayStyle.Text, Enabled = false };
    private readonly ToolStripLabel _stato = new("Pronto");

    private HardwareReport? _report;
    private bool _occupato;

    public MainForm()
    {
        Text = "CubeWatch - Informazioni sull'hardware";
        Size = new Size(1150, 720);
        MinimumSize = new Size(800, 480);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);

        // Usa come icona della finestra la stessa icona incorporata nell'exe
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch { /* resta l'icona standard */ }

        _dettagli.Columns.Add("Proprietà", 260);
        _dettagli.Columns.Add("Valore", 600);

        var divisore = new SplitContainer
        {
            Dock = DockStyle.Fill,
            FixedPanel = FixedPanel.Panel1,
            SplitterWidth = 5,
            Panel1MinSize = 160,
        };
        divisore.Panel1.Controls.Add(_categorie);
        divisore.Panel2.Controls.Add(_dettagli);
        divisore.SplitterDistance = 250;

        var barra = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 4, 6, 4) };
        barra.Items.Add(_btnAggiorna);
        barra.Items.Add(_btnPdf);
        barra.Items.Add(new ToolStripSeparator());
        barra.Items.Add(_stato);

        // L'ordine conta: prima il contenuto che riempie, poi la barra in alto
        Controls.Add(divisore);
        Controls.Add(barra);

        _btnAggiorna.Click += async (_, _) => await LeggiHardwareAsync();
        _btnPdf.Click += async (_, _) => await EsportaPdfAsync();
        _categorie.SelectedIndexChanged += (_, _) => MostraCategoriaSelezionata();
        _dettagli.KeyDown += CopiaConCtrlC;
        _dettagli.SizeChanged += (_, _) => AdattaColonne();
        Shown += async (_, _) => await LeggiHardwareAsync();
    }

    // ------------------------------------------------------------------ Lettura hardware

    private async Task LeggiHardwareAsync()
    {
        if (_occupato) return;
        ImpostaOccupato(true, "Lettura dell'hardware in corso...");

        try
        {
            var progresso = new Progress<string>(msg => _stato.Text = msg);
            _report = await Task.Run(() => WmiCollector.Collect(progresso));
            RiempiElencoCategorie();
            _stato.Text = $"Lettura completata alle {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            _stato.Text = "Errore nella lettura";
            MessageBox.Show(this, "Non è stato possibile leggere l'hardware:\n\n" + ex.Message,
                "CubeWatch", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            ImpostaOccupato(false, null);
        }
    }

    private void ImpostaOccupato(bool occupato, string? messaggio)
    {
        _occupato = occupato;
        _btnAggiorna.Enabled = !occupato;
        _btnPdf.Enabled = !occupato && _report != null;
        UseWaitCursor = occupato;
        if (messaggio != null) _stato.Text = messaggio;
    }

    // ------------------------------------------------------------------ Elenco categorie e dettagli

    private void RiempiElencoCategorie()
    {
        if (_report == null) return;

        string? selezionata = _categorie.SelectedItem as string;
        _categorie.BeginUpdate();
        _categorie.Items.Clear();
        _categorie.Items.Add(NomeRiepilogo);
        foreach (var s in _report.Sections) _categorie.Items.Add(s.Name);
        _categorie.EndUpdate();

        int indice = selezionata != null ? _categorie.Items.IndexOf(selezionata) : -1;
        _categorie.SelectedIndex = indice >= 0 ? indice : 0;
        MostraCategoriaSelezionata();
    }

    private void MostraCategoriaSelezionata()
    {
        if (_report == null || _categorie.SelectedItem is not string nome) return;

        _dettagli.BeginUpdate();
        _dettagli.Items.Clear();
        _dettagli.Groups.Clear();

        if (nome == NomeRiepilogo)
        {
            var gruppo = new ListViewGroup($"Riepilogo del computer \"{_report.MachineName}\"");
            _dettagli.Groups.Add(gruppo);
            foreach (var p in _report.Summary) AggiungiRiga(gruppo, p);
        }
        else
        {
            var sezione = _report.Sections.FirstOrDefault(s => s.Name == nome);
            if (sezione != null)
            {
                if (sezione.Error != null)
                {
                    var g = new ListViewGroup("Errore");
                    _dettagli.Groups.Add(g);
                    AggiungiRiga(g, new Prop("Non è stato possibile leggere", sezione.Error));
                }
                else if (sezione.Entries.Count == 0)
                {
                    var g = new ListViewGroup(sezione.Name);
                    _dettagli.Groups.Add(g);
                    AggiungiRiga(g, new Prop("Nessun dispositivo rilevato", ""));
                }

                foreach (var voce in sezione.Entries)
                {
                    var gruppo = new ListViewGroup(voce.Title);
                    _dettagli.Groups.Add(gruppo);
                    foreach (var p in voce.Props) AggiungiRiga(gruppo, p);
                }
            }
        }

        _dettagli.EndUpdate();
        AdattaColonne();
    }

    private void AggiungiRiga(ListViewGroup gruppo, Prop p)
    {
        var riga = new ListViewItem(p.Label) { Group = gruppo };
        riga.SubItems.Add(p.Value);
        _dettagli.Items.Add(riga);
    }

    /// <summary>Fa in modo che la colonna dei valori occupi tutto lo spazio rimasto.</summary>
    private void AdattaColonne()
    {
        if (_dettagli.Columns.Count < 2) return;
        int larghezza = _dettagli.ClientSize.Width - _dettagli.Columns[0].Width - 4;
        _dettagli.Columns[1].Width = Math.Max(200, larghezza);
    }

    /// <summary>Ctrl+C copia le righe selezionate negli appunti, per poterle incollare altrove.</summary>
    private void CopiaConCtrlC(object? sender, KeyEventArgs e)
    {
        if (!(e.Control && e.KeyCode == Keys.C) || _dettagli.SelectedItems.Count == 0) return;

        var sb = new StringBuilder();
        foreach (ListViewItem riga in _dettagli.SelectedItems)
            sb.AppendLine($"{riga.Text}: {riga.SubItems[1].Text}");
        try { Clipboard.SetText(sb.ToString()); } catch { /* appunti occupati: pazienza */ }
        e.Handled = true;
    }

    // ------------------------------------------------------------------ Esportazione in PDF

    private async Task EsportaPdfAsync()
    {
        if (_report == null || _occupato) return;

        using var finestra = new SaveFileDialog
        {
            Title = "Salva il rapporto PDF",
            Filter = "Documento PDF (*.pdf)|*.pdf",
            FileName = $"CubeWatch_{_report.MachineName}_{_report.GeneratedAt:yyyyMMdd_HHmm}.pdf",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            OverwritePrompt = true,
        };
        if (finestra.ShowDialog(this) != DialogResult.OK) return;

        string percorso = finestra.FileName;
        var report = _report;
        ImpostaOccupato(true, "Creazione del PDF in corso...");
        try
        {
            await Task.Run(() => PdfExporter.Export(report, percorso));
            _stato.Text = "PDF salvato";

            var risposta = MessageBox.Show(this, $"Rapporto salvato in:\n{percorso}\n\nVuoi aprirlo adesso?",
                "CubeWatch", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (risposta == DialogResult.Yes)
                Process.Start(new ProcessStartInfo(percorso) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _stato.Text = "Errore nella creazione del PDF";
            MessageBox.Show(this, "Non è stato possibile creare il PDF:\n\n" + ex.Message,
                "CubeWatch", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            ImpostaOccupato(false, null);
        }
    }
}
