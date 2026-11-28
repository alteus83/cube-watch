using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace CubeWatch.Core;

/// <summary>Informazioni su una versione più nuova disponibile su GitHub.</summary>
public sealed record UpdateInfo(Version Version, string DownloadUrl, string Notes);

/// <summary>
/// Esito del controllo: Update è la nuova versione (o null se non ce n'è),
/// Error spiega perché il controllo non è riuscito (null se è andato bene).
/// </summary>
public sealed record UpdateCheckResult(UpdateInfo? Update, string? Error);

/// <summary>
/// Controlla su GitHub se esiste una versione più nuova di CubeWatch.
/// Le versioni sono le "Release" del repository, create automaticamente a ogni compilazione.
/// </summary>
public static class UpdateChecker
{
    public const string Repository = "alteus83/cube-watch";
    private const string NomeFile = "CubeWatch.exe";

    /// <summary>La versione del programma in esecuzione (es. 1.0.12).</summary>
    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
        }
    }

    /// <summary>
    /// Controlla se c'è una versione più nuova. Non dà mai errori: se qualcosa va storto
    /// lo scrive in <see cref="UpdateCheckResult.Error"/>.
    /// </summary>
    public static async Task<UpdateCheckResult> CheckAsync(Version versioneAttuale, CancellationToken annulla = default)
    {
        try
        {
            using var http = CreaClient(TimeSpan.FromSeconds(8));
            using var risposta = await http.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest", annulla);
            if (!risposta.IsSuccessStatusCode)
            {
                int codice = (int)risposta.StatusCode;
                string motivo = codice switch
                {
                    404 => "GitHub non trova le versioni pubblicate. Probabilmente il repository è ancora privato: "
                           + "gli aggiornamenti funzionano solo se è pubblico.",
                    403 or 429 => "GitHub ha rifiutato temporaneamente la richiesta (troppi controlli). Riprova tra un'ora.",
                    _ => $"GitHub ha risposto con il codice {codice}.",
                };
                return new UpdateCheckResult(null, motivo);
            }

            using var json = JsonDocument.Parse(await risposta.Content.ReadAsStringAsync(annulla));
            var radice = json.RootElement;

            string tag = radice.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var versione))
                return new UpdateCheckResult(null, $"Numero di versione non riconosciuto: {tag}");
            if (versione <= versioneAttuale) return new UpdateCheckResult(null, null);

            string? url = null;
            foreach (var file in radice.GetProperty("assets").EnumerateArray())
            {
                if (string.Equals(file.GetProperty("name").GetString(), NomeFile, StringComparison.OrdinalIgnoreCase))
                {
                    url = file.GetProperty("browser_download_url").GetString();
                    break;
                }
            }
            if (url == null)
                return new UpdateCheckResult(null, $"La versione {versione} non contiene il file {NomeFile}.");

            string note = radice.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
            return new UpdateCheckResult(new UpdateInfo(versione, url, note.Trim()), null);
        }
        catch (HttpRequestException)
        {
            return new UpdateCheckResult(null, "Impossibile collegarsi a GitHub: controlla la connessione a internet.");
        }
        catch (TaskCanceledException)
        {
            return new UpdateCheckResult(null, "GitHub non ha risposto in tempo: riprova più tardi.");
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(null, ex.Message);
        }
    }

    /// <summary>Scarica il nuovo exe nel percorso indicato, segnalando l'avanzamento (0-100).</summary>
    public static async Task DownloadAsync(UpdateInfo info, string destinazione, IProgress<int>? progresso = null,
        CancellationToken annulla = default)
    {
        using var http = CreaClient(TimeSpan.FromMinutes(10));
        using var risposta = await http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, annulla);
        risposta.EnsureSuccessStatusCode();

        long? totale = risposta.Content.Headers.ContentLength;
        string temporaneo = destinazione + ".part";
        await using (var sorgente = await risposta.Content.ReadAsStreamAsync(annulla))
        await using (var file = File.Create(temporaneo))
        {
            var buffer = new byte[81920];
            long letti = 0;
            int n;
            while ((n = await sorgente.ReadAsync(buffer, annulla)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, n), annulla);
                letti += n;
                if (totale is > 0) progresso?.Report((int)(letti * 100 / totale.Value));
            }
        }

        // Un exe valido inizia sempre con le lettere "MZ" ed è grande parecchi MB
        var info2 = new FileInfo(temporaneo);
        using (var f = File.OpenRead(temporaneo))
        {
            if (info2.Length < 1_000_000 || f.ReadByte() != 'M' || f.ReadByte() != 'Z')
                throw new InvalidDataException("Il file scaricato non è un programma valido.");
        }
        File.Move(temporaneo, destinazione, overwrite: true);
    }

    private static HttpClient CreaClient(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("CubeWatch", CurrentVersion.ToString()));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return http;
    }
}
