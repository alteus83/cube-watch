using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using CubeWatch.Core;
using CubeWatch.Sensors;

namespace CubeWatch.App;

/// <summary>
/// La finestra principale: a sinistra l'elenco delle categorie,
/// a destra i dettagli, in alto i pulsanti "Aggiorna" ed "Esporta PDF".
/// La voce "Sensori in tempo reale" mostra i valori aggiornati ogni secondo.
/// </summary>
public sealed class MainForm : Form
{
    private const string NomeRiepilogo = "Riepilogo";
    private const string NomeSensori = "Sensori in tempo reale";
    private const string LinkPawnIo = "https://pawnio.eu";

    private readonly ListBox _categorie = new()
    {
        Dock = DockStyle.Fill,
        IntegralHeight = false,
        BorderStyle = BorderStyle.None,
        Font = new Font("Segoe UI", 10.5f),
    };

    // Vista dei dettagli (informazioni fisse)
    private readonly ListView _dettagli = NuovaLista(ColumnHeaderStyle.None);

    // Vista dei sensori (valori che cambiano)
    private readonly Panel _pannelloSensori = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly ListView _sensori = NuovaLista(ColumnHeaderStyle.Nonclickable);
    private readonly LinkLabel _avviso = new()
    {
        Dock = DockStyle.Top,
        AutoSize = false,
        Height = 64,
        Padding = new Padding(10, 8, 10, 8),
        BackColor = Color.FromArgb(255, 244, 206),
        ForeColor = Color.FromArgb(90, 70, 0),
        Visible = false,
    };

    private readonly ToolStripButton _btnAggiorna = new("Aggiorna") { DisplayStyle = ToolStripItemDisplayStyle.Text };
    private readonly ToolStripButton _btnPdf = new("Esporta PDF...") { DisplayStyle = ToolStripItemDisplayStyle.Text, Enabled = false };
    private readonly ToolStripButton _btnAggiornamenti = new("Controlla aggiornamenti") { DisplayStyle = ToolStripItemDisplayStyle.Text };
    private readonly ToolStripLabel _stato = new("Pronto");

    private readonly SensorMonitor _monitor = new();
    private readonly System.Windows.Forms.Timer _timerSensori = new() { Interval = 1000 };
    private SensorSnapshot? _ultimaFoto;
    private List<string> _chiaviMostrate = new();

    // Grafico dei sensori e storico degli ultimi minuti (per ogni sensore)
    private readonly SensorChart _grafico = new() { Dock = DockStyle.Fill };
    private readonly SplitContainer _divisoreSensori = new()
    {
        Dock = DockStyle.Fill,
        Orientation = Orientation.Horizontal,
        FixedPanel = FixedPanel.Panel2,
        SplitterWidth = 5,
    };
    private bool _divisoreSensoriImpostato;
    private static readonly TimeSpan DurataStorico = TimeSpan.FromMinutes(10);
    private readonly Dictionary<string, List<(DateTime Ora, float Valore)>> _storico = new();
    private bool _sensoriPronti;
    private bool _letturaSensoriInCorso;
    private string? _erroreSensori;

    private readonly SplitContainer _divisore;
    private HardwareReport? _report;
    private bool _occupato;

    // Ricerca
    private readonly ToolStripTextBox _cerca = new() { AutoSize = false, Width = 260 };
    private string _filtro = "";
    private readonly List<(ListViewItem Riga, string Chiave)> _sensoriTrovati = new();

    public MainForm()
    {
        Text = $"CubeWatch {UpdateChecker.CurrentVersion} - Informazioni sull'hardware";
        Size = new Size(1150, 720);
        MinimumSize = new Size(800, 480);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);

        // Usa come icona della finestra la stessa icona incorporata nell'exe
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch { /* resta l'icona standard */ }

        if (SensorMonitor.IsAdministrator()) Text += " (amministratore)";

        _dettagli.Columns.Add("Proprietà", 260);
        _dettagli.Columns.Add("Valore", 600);

        _sensori.Columns.Add("Tipo", 130);
        _sensori.Columns.Add("Sensore", 260);
        _sensori.Columns.Add("Attuale", 120, HorizontalAlignment.Right);
        _sensori.Columns.Add("Minimo", 120, HorizontalAlignment.Right);
        _sensori.Columns.Add("Massimo", 120, HorizontalAlignment.Right);

        // Ordine: prima ciò che riempie, poi ciò che sta in alto
        _divisoreSensori.Panel1.Controls.Add(_sensori);
        _divisoreSensori.Panel2.Controls.Add(_grafico);
        _pannelloSensori.Controls.Add(_divisoreSensori);
        _pannelloSensori.Controls.Add(_avviso);

        _divisore = new SplitContainer
        {
            Dock = DockStyle.Fill,
            FixedPanel = FixedPanel.Panel1,
            SplitterWidth = 5,
            Panel1MinSize = 160,
        };
        _divisore.Panel1.Controls.Add(_categorie);
        _divisore.Panel2.Controls.Add(_dettagli);
        _divisore.Panel2.Controls.Add(_pannelloSensori);

        var barra = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 4, 6, 4) };
        barra.Items.Add(_btnAggiorna);
        barra.Items.Add(_btnPdf);
        barra.Items.Add(_btnAggiornamenti);
        barra.Items.Add(new ToolStripSeparator());
        barra.Items.Add(new ToolStripLabel("Cerca:"));
        barra.Items.Add(_cerca);
        _cerca.TextBox.PlaceholderText = "es. temperatura, PCIe, ASUS (Ctrl+F)";
        barra.Items.Add(new ToolStripSeparator());
        barra.Items.Add(_stato);

        Controls.Add(_divisore);
        Controls.Add(barra);

        _btnAggiorna.Click += async (_, _) => await LeggiHardwareAsync();
        _btnPdf.Click += async (_, _) => await EsportaPdfAsync();
        _btnAggiornamenti.Click += async (_, _) => await ControllaAggiornamentiAsync(silenzioso: false);
        _categorie.SelectedIndexChanged += (_, _) => MostraCategoriaSelezionata();
        // Cliccando una categoria si esce dalla ricerca
        _categorie.Click += (_, _) => { if (_filtro.Length > 0) _cerca.Text = ""; };

        _cerca.TextChanged += (_, _) =>
        {
            _filtro = _cerca.Text.Trim();
            if (_filtro.Length == 0) _stato.Text = "Pronto";
            MostraCategoriaSelezionata();
        };
        _cerca.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                _cerca.Text = "";
                e.SuppressKeyPress = true;
            }
        };
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.F)
            {
                _cerca.Focus();
                _cerca.SelectAll();
                e.SuppressKeyPress = true;
            }
        };
        _dettagli.KeyDown += CopiaConCtrlC;
        _sensori.KeyDown += CopiaConCtrlC;
        _sensori.SelectedIndexChanged += (_, _) => AggiornaGrafico(coloraRighe: true);
        _dettagli.SizeChanged += (_, _) => AdattaColonneDettagli();
        _avviso.LinkClicked += AvvisoLinkCliccato;
        _timerSensori.Tick += async (_, _) => await LeggiSensoriAsync();

        // La larghezza della colonna di sinistra va impostata quando la finestra ha già
        // la sua dimensione definitiva, altrimenti Windows la ignora. Tiene conto dello zoom dello schermo.
        Load += (_, _) => _divisore.SplitterDistance = (int)(270 * DeviceDpi / 96f);

        Shown += async (_, _) =>
        {
            // Prima si controlla se c'è un aggiornamento: se l'utente accetta, il programma si riavvia subito
            if (await ControllaAggiornamentiAsync(silenzioso: true)) return;
            await Task.WhenAll(LeggiHardwareAsync(), AvviaSensoriAsync());
        };
        FormClosed += (_, _) =>
        {
            _timerSensori.Stop();
            _monitor.Dispose();
        };
    }

    private static ListView NuovaLista(ColumnHeaderStyle intestazione) => new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        ShowGroups = true,
        HeaderStyle = intestazione,
        BorderStyle = BorderStyle.None,
        MultiSelect = true,
        Font = new Font("Segoe UI", 9.5f),
    };

    // ------------------------------------------------------------------ Aggiornamenti

    private bool _controlloAggiornamentiInCorso;

    /// <summary>Restituisce true se il programma si sta chiudendo per installare l'aggiornamento.</summary>
    private async Task<bool> ControllaAggiornamentiAsync(bool silenzioso)
    {
        if (_controlloAggiornamentiInCorso) return false;
        _controlloAggiornamentiInCorso = true;
        _btnAggiornamenti.Enabled = false;
        string statoPrecedente = _stato.Text;
        _stato.Text = "Controllo aggiornamenti...";
        try
        {
            return await Updater.CheckAndAskAsync(this, silenzioso);
        }
        finally
        {
            _controlloAggiornamentiInCorso = false;
            if (!IsDisposed)
            {
                _btnAggiornamenti.Enabled = true;
                if (_stato.Text == "Controllo aggiornamenti...") _stato.Text = statoPrecedente;
            }
        }
    }

    // ------------------------------------------------------------------ Lettura hardware (informazioni fisse)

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
            MessageBox.Show(this, "Non è stato possibile leggere l'hardware:\n\n" + DescriviErrore(ex),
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

    // ------------------------------------------------------------------ Sensori in tempo reale

    private async Task AvviaSensoriAsync()
    {
        try
        {
            await Task.Run(_monitor.Open);
            _sensoriPronti = true;
            await LeggiSensoriAsync();
            _timerSensori.Start();
        }
        catch (Exception ex)
        {
            _erroreSensori = DescriviErrore(ex);
            if (_pannelloSensori.Visible) MostraSensori();
        }
    }

    private async Task LeggiSensoriAsync()
    {
        if (!_sensoriPronti || _letturaSensoriInCorso) return;
        _letturaSensoriInCorso = true;
        try
        {
            _ultimaFoto = await Task.Run(_monitor.Read);
            RegistraStorico(_ultimaFoto);
            if (_filtro.Length > 0) AggiornaSensoriTrovati(_ultimaFoto);
            if (_pannelloSensori.Visible) MostraSensori();
        }
        catch (Exception ex)
        {
            _erroreSensori = DescriviErrore(ex);
        }
        finally
        {
            _letturaSensoriInCorso = false;
        }
    }

    private void MostraSensori()
    {
        AggiornaAvviso();

        var foto = _ultimaFoto;
        if (foto == null || foto.Rows.Count == 0)
        {
            string messaggio = _erroreSensori != null ? "Errore: " + _erroreSensori
                : !_sensoriPronti ? "Avvio dei sensori in corso..."
                : "Nessun sensore disponibile";
            _sensori.BeginUpdate();
            _sensori.Items.Clear();
            _sensori.Groups.Clear();
            _sensori.Items.Add(new ListViewItem(new[] { "", messaggio, "", "", "" }));
            _sensori.EndUpdate();
            _chiaviMostrate = new();
            return;
        }

        var chiavi = foto.Rows.Select(r => r.Key).ToList();
        if (chiavi.SequenceEqual(_chiaviMostrate))
        {
            // Stessi sensori di prima: aggiorniamo solo i numeri (niente sfarfallio)
            for (int i = 0; i < foto.Rows.Count; i++)
            {
                var r = foto.Rows[i];
                var riga = _sensori.Items[i];
                if (riga.SubItems[2].Text != r.Value) riga.SubItems[2].Text = r.Value;
                if (riga.SubItems[3].Text != r.Min) riga.SubItems[3].Text = r.Min;
                if (riga.SubItems[4].Text != r.Max) riga.SubItems[4].Text = r.Max;
            }
            AggiornaGrafico(coloraRighe: false);
            return;
        }

        // Elenco cambiato (o prima volta): ricostruiamo tutto
        _sensori.BeginUpdate();
        _sensori.Items.Clear();
        _sensori.Groups.Clear();
        var gruppi = new Dictionary<string, ListViewGroup>();
        foreach (var r in foto.Rows)
        {
            if (!gruppi.TryGetValue(r.Hardware, out var g))
            {
                g = new ListViewGroup(r.Hardware);
                gruppi[r.Hardware] = g;
                _sensori.Groups.Add(g);
            }
            _sensori.Items.Add(new ListViewItem(new[] { r.Category, r.Name, r.Value, r.Min, r.Max }) { Group = g });
        }
        _sensori.EndUpdate();
        _chiaviMostrate = chiavi;
        AggiornaGrafico(coloraRighe: true);
    }

    /// <summary>Aggiunge i valori appena letti allo storico e toglie quelli più vecchi di 10 minuti.</summary>
    private void RegistraStorico(SensorSnapshot foto)
    {
        DateTime limite = foto.TakenAt - DurataStorico;
        foreach (var r in foto.Rows)
        {
            if (r.Raw is not float v) continue;
            if (!_storico.TryGetValue(r.Key, out var punti))
                _storico[r.Key] = punti = new List<(DateTime, float)>();
            punti.Add((foto.TakenAt, v));
            int vecchi = 0;
            while (vecchi < punti.Count && punti[vecchi].Ora < limite) vecchi++;
            if (vecchi > 0) punti.RemoveRange(0, vecchi);
        }
    }

    /// <summary>Ridisegna il grafico con i sensori selezionati nell'elenco (massimo 6).</summary>
    private void AggiornaGrafico(bool coloraRighe)
    {
        var foto = _ultimaFoto;
        var perChiave = foto?.Rows.GroupBy(r => r.Key).ToDictionary(g => g.Key, g => g.First())
            ?? new Dictionary<string, SensorRow>();
        var serie = new List<SensorChart.Serie>();
        var coloriRighe = new Dictionary<int, Color>();

        foreach (int indice in _sensori.SelectedIndices)
        {
            if (serie.Count >= SensorChart.Colori.Length) break;
            if (indice >= _chiaviMostrate.Count) continue;
            string chiave = _chiaviMostrate[indice];
            if (!perChiave.TryGetValue(chiave, out var r)) continue;

            string componente = r.Hardware.Split(" - ")[0];
            var punti = _storico.TryGetValue(chiave, out var p) ? p : new List<(DateTime, float)>();
            coloriRighe[indice] = SensorChart.Colori[serie.Count];
            serie.Add(new SensorChart.Serie($"{r.Name} ({componente})", r.Type, punti));
        }
        _grafico.Imposta(serie);

        if (coloraRighe)
        {
            // Il testo delle righe nel grafico prende lo stesso colore della linea
            _sensori.BeginUpdate();
            foreach (ListViewItem riga in _sensori.Items)
            {
                var colore = coloriRighe.TryGetValue(riga.Index, out var c) ? c : _sensori.ForeColor;
                if (riga.ForeColor != colore) riga.ForeColor = colore;
            }
            _sensori.EndUpdate();
        }
    }

    /// <summary>Mostra il riquadro giallo se mancano i permessi o il driver PawnIO.</summary>
    private void AggiornaAvviso()
    {
        bool admin = SensorMonitor.IsAdministrator();
        bool pawnIo = SensorMonitor.IsPawnIoInstalled();
        if (admin && pawnIo)
        {
            _avviso.Visible = false;
            return;
        }

        var testo = new StringBuilder();
        var link = new List<(int Inizio, int Lunghezza, string Azione)>();

        void Aggiungi(string s) => testo.Append(s);
        void AggiungiLink(string s, string azione)
        {
            link.Add((testo.Length, s.Length, azione));
            testo.Append(s);
        }

        if (!admin)
        {
            Aggiungi("CubeWatch non è avviato come amministratore: alcuni sensori (CPU, scheda madre, dischi) potrebbero mancare. ");
            AggiungiLink("Riavvia come amministratore", "admin");
            Aggiungi("\n");
        }
        if (!pawnIo)
        {
            Aggiungi("Per temperature, ventole e tensioni di CPU e scheda madre serve il driver gratuito PawnIO: ");
            AggiungiLink("scaricalo da " + LinkPawnIo, "pawnio");
            Aggiungi(", installalo e riavvia CubeWatch.");
        }

        string nuovoTesto = testo.ToString();
        if (_avviso.Text != nuovoTesto)
        {
            _avviso.Text = nuovoTesto;
            _avviso.Links.Clear();
            foreach (var (inizio, lunghezza, azione) in link)
                _avviso.Links.Add(inizio, lunghezza, azione);
        }
        _avviso.Visible = true;
    }

    private void AvvisoLinkCliccato(object? sender, LinkLabelLinkClickedEventArgs e)
    {
        switch (e.Link?.LinkData as string)
        {
            case "admin":
                RiavviaComeAmministratore();
                break;
            case "pawnio":
                try { Process.Start(new ProcessStartInfo(LinkPawnIo) { UseShellExecute = true }); }
                catch { /* nessun browser disponibile */ }
                break;
        }
    }

    private void RiavviaComeAmministratore()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            Close();
        }
        catch (Win32Exception)
        {
            // L'utente ha risposto "No" alla richiesta di Windows: restiamo aperti
        }
    }

    // ------------------------------------------------------------------ Elenco categorie e dettagli

    private void RiempiElencoCategorie()
    {
        if (_report == null) return;

        string? selezionata = _categorie.SelectedItem as string;
        _categorie.BeginUpdate();
        _categorie.Items.Clear();
        _categorie.Items.Add(NomeRiepilogo);
        _categorie.Items.Add(NomeSensori);
        foreach (var s in _report.Sections) _categorie.Items.Add(s.Name);
        _categorie.EndUpdate();

        int indice = selezionata != null ? _categorie.Items.IndexOf(selezionata) : -1;
        _categorie.SelectedIndex = indice >= 0 ? indice : 0;
        MostraCategoriaSelezionata();
    }

    // ------------------------------------------------------------------ Ricerca

    private bool Contiene(string? testo) =>
        testo != null && testo.Contains(_filtro, StringComparison.CurrentCultureIgnoreCase);

    private static string TestoSensore(SensorRow r) => $"{r.Value}     (min {r.Min}, max {r.Max})";

    /// <summary>Mostra solo le righe (di tutte le categorie e dei sensori) che contengono il testo cercato.</summary>
    private void MostraRisultatiRicerca()
    {
        _pannelloSensori.Visible = false;
        _dettagli.Visible = true;

        _dettagli.BeginUpdate();
        _dettagli.Items.Clear();
        _dettagli.Groups.Clear();
        _sensoriTrovati.Clear();
        int trovati = 0;

        if (_report != null)
        {
            var riepilogo = _report.Summary.Where(p => Contiene(p.Label) || Contiene(p.Value)).ToList();
            if (riepilogo.Count > 0)
            {
                var g = new ListViewGroup("Riepilogo");
                _dettagli.Groups.Add(g);
                foreach (var p in riepilogo) { AggiungiRiga(g, p); trovati++; }
            }

            foreach (var sezione in _report.Sections)
            {
                foreach (var voce in sezione.Entries)
                {
                    // Se il nome del dispositivo corrisponde, mostriamo tutte le sue righe
                    bool titolo = Contiene(voce.Title);
                    var righe = voce.Props.Where(p => titolo || Contiene(p.Label) || Contiene(p.Value)).ToList();
                    if (righe.Count == 0) continue;
                    var g = new ListViewGroup($"{sezione.Name}  ›  {voce.Title}");
                    _dettagli.Groups.Add(g);
                    foreach (var p in righe) { AggiungiRiga(g, p); trovati++; }
                }
            }
        }

        if (_ultimaFoto != null)
        {
            foreach (var gruppo in _ultimaFoto.Rows.GroupBy(r => r.Hardware))
            {
                bool componente = Contiene(gruppo.Key);
                var righe = gruppo.Where(r => componente || Contiene(r.Name) || Contiene(r.Category)).ToList();
                if (righe.Count == 0) continue;
                var g = new ListViewGroup($"Sensori  ›  {gruppo.Key}");
                _dettagli.Groups.Add(g);
                foreach (var r in righe)
                {
                    var riga = new ListViewItem($"{r.Category}: {r.Name}") { Group = g };
                    riga.SubItems.Add(TestoSensore(r));
                    _dettagli.Items.Add(riga);
                    _sensoriTrovati.Add((riga, r.Key));
                    trovati++;
                }
            }
        }

        if (trovati == 0)
        {
            var g = new ListViewGroup("Nessun risultato");
            _dettagli.Groups.Add(g);
            AggiungiRiga(g, new Prop($"Nessuna riga contiene \"{_filtro}\"", "Prova con un'altra parola, oppure premi Esc"));
        }

        _dettagli.EndUpdate();
        AdattaColonneDettagli();
        _stato.Text = trovati == 1 ? "1 risultato" : $"{trovati} risultati";
    }

    /// <summary>Durante una ricerca, aggiorna ogni secondo i valori dei sensori trovati.</summary>
    private void AggiornaSensoriTrovati(SensorSnapshot foto)
    {
        if (_sensoriTrovati.Count == 0) return;
        var perChiave = foto.Rows.GroupBy(r => r.Key).ToDictionary(g => g.Key, g => g.First());
        foreach (var (riga, chiave) in _sensoriTrovati)
        {
            if (!perChiave.TryGetValue(chiave, out var r)) continue;
            string testo = TestoSensore(r);
            if (riga.SubItems[1].Text != testo) riga.SubItems[1].Text = testo;
        }
    }

    private void MostraCategoriaSelezionata()
    {
        if (_filtro.Length > 0)
        {
            MostraRisultatiRicerca();
            return;
        }

        if (_categorie.SelectedItem is not string nome) return;

        if (nome == NomeSensori)
        {
            _dettagli.Visible = false;
            _pannelloSensori.Visible = true;
            if (!_divisoreSensoriImpostato && _divisoreSensori.Height > 200)
            {
                // Il grafico occupa circa 260 pixel in basso (adattati allo zoom dello schermo)
                int altezzaGrafico = Math.Min((int)(260 * DeviceDpi / 96f), _divisoreSensori.Height / 2);
                _divisoreSensori.SplitterDistance = _divisoreSensori.Height - altezzaGrafico;
                _divisoreSensoriImpostato = true;
            }
            _chiaviMostrate = new(); // forza il ridisegno completo
            MostraSensori();
            return;
        }

        _pannelloSensori.Visible = false;
        _dettagli.Visible = true;
        if (_report == null) return;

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
        AdattaColonneDettagli();
    }

    private void AggiungiRiga(ListViewGroup gruppo, Prop p)
    {
        var riga = new ListViewItem(p.Label) { Group = gruppo };
        riga.SubItems.Add(p.Value);
        _dettagli.Items.Add(riga);
    }

    /// <summary>Fa in modo che la colonna dei valori occupi tutto lo spazio rimasto.</summary>
    private void AdattaColonneDettagli()
    {
        if (_dettagli.Columns.Count < 2) return;
        int larghezza = _dettagli.ClientSize.Width - _dettagli.Columns[0].Width - 4;
        _dettagli.Columns[1].Width = Math.Max(200, larghezza);
    }

    /// <summary>Ctrl+C copia le righe selezionate negli appunti, per poterle incollare altrove.</summary>
    private void CopiaConCtrlC(object? sender, KeyEventArgs e)
    {
        if (sender is not ListView lista || !(e.Control && e.KeyCode == Keys.C) || lista.SelectedItems.Count == 0) return;

        var sb = new StringBuilder();
        foreach (ListViewItem riga in lista.SelectedItems)
        {
            var celle = riga.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text).Where(t => t.Length > 0);
            sb.AppendLine(string.Join("\t", celle));
        }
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
        var sensori = _ultimaFoto;
        ImpostaOccupato(true, "Creazione del PDF in corso...");
        try
        {
            await Task.Run(() => PdfExporter.Export(report, percorso, sensori));
            _stato.Text = "PDF salvato";

            var risposta = MessageBox.Show(this, $"Rapporto salvato in:\n{percorso}\n\nVuoi aprirlo adesso?",
                "CubeWatch", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (risposta == DialogResult.Yes)
                Process.Start(new ProcessStartInfo(percorso) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _stato.Text = "Errore nella creazione del PDF";
            MessageBox.Show(this, "Non è stato possibile creare il PDF:\n\n" + DescriviErrore(ex),
                "CubeWatch", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            ImpostaOccupato(false, null);
        }
    }

    /// <summary>Testo dell'errore con tutti i dettagli utili (anche gli errori "interni").</summary>
    private static string DescriviErrore(Exception ex)
    {
        var sb = new StringBuilder();
        for (Exception? e = ex; e != null; e = e.InnerException)
            sb.AppendLine($"{e.GetType().Name}: {e.Message}");
        return sb.ToString().Trim();
    }
}
