using System.Diagnostics;
using System.Text;
using CubeWatch.Core;

namespace CubeWatch.App;

/// <summary>
/// Gestisce l'aggiornamento automatico:
/// chiede all'utente, scarica la nuova versione, chiude il programma,
/// sostituisce l'exe e lo riavvia.
/// </summary>
internal static class Updater
{
    /// <summary>
    /// Controlla se c'è una nuova versione e, se l'utente accetta, aggiorna.
    /// Restituisce true se il programma si sta chiudendo per aggiornarsi.
    /// </summary>
    /// <param name="silenzioso">Se true (all'avvio) non dice nulla quando non ci sono aggiornamenti.</param>
    public static async Task<bool> CheckAndAskAsync(Form finestra, bool silenzioso)
    {
        var attuale = UpdateChecker.CurrentVersion;
        var esito = await UpdateChecker.CheckAsync(attuale);

        // All'avvio non disturbiamo: eventuali problemi si vedono solo col controllo manuale
        if (esito.Error != null)
        {
            if (!silenzioso)
                MessageBox.Show(finestra, "Non è stato possibile controllare gli aggiornamenti.\n\n" + esito.Error,
                    "CubeWatch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        var nuova = esito.Update;
        if (nuova == null)
        {
            if (!silenzioso)
                MessageBox.Show(finestra, $"Hai già l'ultima versione disponibile ({attuale}).",
                    "CubeWatch", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        var messaggio = new StringBuilder();
        messaggio.AppendLine($"È disponibile una nuova versione di CubeWatch: {nuova.Version}");
        messaggio.AppendLine($"Versione attuale: {attuale}");
        if (nuova.Notes.Length > 0)
        {
            messaggio.AppendLine();
            messaggio.AppendLine("Novità:");
            messaggio.AppendLine(nuova.Notes.Length > 600 ? nuova.Notes[..600] + "..." : nuova.Notes);
        }
        messaggio.AppendLine();
        messaggio.Append("Vuoi aggiornare adesso? Il programma si riavvierà da solo.");

        var risposta = MessageBox.Show(finestra, messaggio.ToString(), "Aggiornamento disponibile",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (risposta != DialogResult.Yes) return false;

        return await ScaricaEInstallaAsync(finestra, nuova);
    }

    private static async Task<bool> ScaricaEInstallaAsync(Form finestra, UpdateInfo nuova)
    {
        string exeAttuale = Environment.ProcessPath!;
        string cartella = Path.Combine(Path.GetTempPath(), "CubeWatch_aggiornamento");
        Directory.CreateDirectory(cartella);
        string exeNuovo = Path.Combine(cartella, "CubeWatch.exe");

        // Finestrella con la barra di avanzamento del download
        using var attesa = new Form
        {
            Text = "Aggiornamento di CubeWatch",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            ControlBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(420, 90),
            Font = finestra.Font,
        };
        var etichetta = new Label { Text = $"Download della versione {nuova.Version} in corso...", Left = 16, Top = 14, Width = 388 };
        var barra = new ProgressBar { Left = 16, Top = 44, Width = 388, Height = 22, Maximum = 100 };
        attesa.Controls.Add(etichetta);
        attesa.Controls.Add(barra);
        attesa.Show(finestra);
        finestra.Enabled = false;

        try
        {
            var progresso = new Progress<int>(p => barra.Value = Math.Clamp(p, 0, 100));
            await UpdateChecker.DownloadAsync(nuova, exeNuovo, progresso);
        }
        catch (Exception ex)
        {
            attesa.Close();
            finestra.Enabled = true;
            MessageBox.Show(finestra, "Non è stato possibile scaricare l'aggiornamento:\n\n" + ex.Message,
                "CubeWatch", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        etichetta.Text = "Installazione in corso, CubeWatch si riavvierà tra poco...";
        try
        {
            AvviaSostituzione(exeAttuale, exeNuovo, Environment.ProcessId);
        }
        catch (Exception ex)
        {
            attesa.Close();
            finestra.Enabled = true;
            MessageBox.Show(finestra, "Non è stato possibile installare l'aggiornamento:\n\n" + ex.Message,
                "CubeWatch", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        // Ci chiudiamo: lo script sostituirà il file appena il programma è terminato
        attesa.Close();
        finestra.Close();
        return true;
    }

    /// <summary>
    /// Un exe in uso non può sovrascrivere sé stesso. Per questo creiamo un piccolo script
    /// che aspetta la chiusura di CubeWatch, copia il nuovo exe al posto del vecchio e lo riavvia.
    /// </summary>
    private static void AvviaSostituzione(string exeAttuale, string exeNuovo, int pid)
    {
        string script = Path.Combine(Path.GetDirectoryName(exeNuovo)!, "aggiorna.cmd");
        string contenuto = $"""
            @echo off
            chcp 65001 >nul
            rem Script temporaneo di aggiornamento di CubeWatch
            :attendi
            tasklist /FI "PID eq {pid}" 2>nul | find "{pid}" >nul
            if not errorlevel 1 (
              timeout /t 1 /nobreak >nul
              goto attendi
            )
            set tentativi=0
            :copia
            copy /y "{exeNuovo}" "{exeAttuale}" >nul 2>&1
            if errorlevel 1 (
              set /a tentativi+=1
              if %tentativi% geq 15 goto riavvia
              timeout /t 1 /nobreak >nul
              goto copia
            )
            del "{exeNuovo}" >nul 2>&1
            :riavvia
            start "" "{exeAttuale}"
            (goto) 2>nul & del "%~f0"
            """;
        // UTF-8 (con "chcp 65001" nello script) evita problemi con lettere accentate nei percorsi
        File.WriteAllText(script, contenuto.Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(false));

        Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{script}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Path.GetDirectoryName(exeNuovo)!,
        });
    }
}
