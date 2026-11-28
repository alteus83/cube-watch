# CubeWatch

Programma per Windows che mostra tutti i componenti del computer (CPU, RAM, scheda madre,
scheda video, monitor, dischi, rete, audio, USB, stampanti, batteria) e li esporta in un PDF.

## Come ottenere il programma (CubeWatch.exe)

1. Su GitHub, nella pagina del progetto, apri **Releases** (colonna di destra).
2. Nell'ultima versione scarica **CubeWatch.exe** e fai doppio clic. Non serve installare nulla.

## Aggiornamenti automatici

A ogni avvio CubeWatch controlla se su GitHub c'è una versione più nuova e, se c'è,
chiede se aggiornare: scarica il nuovo exe, si chiude e si riapre già aggiornato.
Si può controllare anche a mano con il pulsante **Controlla aggiornamenti**.
Ogni modifica salvata su GitHub crea da sola una nuova versione (1.0.N).
Funziona solo se il repository è **pubblico**.

## Come si usa

- All'avvio legge l'hardware da solo.
- A sinistra scegli la categoria, a destra vedi i dettagli. Ctrl+C copia le righe selezionate.
- **Cerca** (in alto, oppure Ctrl+F): mostra solo le righe che contengono il testo scritto,
  in tutte le categorie e nei sensori (aggiornati in tempo reale). Esc annulla la ricerca.
- **Aggiorna** rilegge tutto. **Esporta PDF...** salva il rapporto completo (con i valori dei sensori).
- **Sensori in tempo reale**: temperature, carico, frequenze, consumi, ventole, tensioni,
  aggiornati ogni secondo, con minimo e massimo da quando il programma è aperto.
  Seleziona uno o più sensori (Ctrl+clic, massimo 6) per vederne il **grafico** degli ultimi 10 minuti.
- **Scheda video**: oltre ai dati base mostra collegamento PCIe (attuale e massimo), produttore della
  scheda, versione BIOS e, per NVIDIA, architettura, CUDA core, bus di memoria, frequenze massime e consumo massimo.
- **Timing della RAM** (tra i sensori, con PawnIO): tAA/CL, tRCD, tRP, tRAS... in nanosecondi e in cicli
  alla velocità attuale. Sono i valori scritti nel chip SPD del banco (profilo JEDEC), che possono
  differire da quelli applicati con XMP/EXPO.

## Per vedere tutti i sensori

- Avvia CubeWatch **come amministratore** (tasto destro sull'exe → "Esegui come amministratore",
  oppure il collegamento nel riquadro giallo della vista sensori).
- Per temperature, ventole e tensioni di **CPU e scheda madre** installa il driver gratuito
  **PawnIO** (https://pawnio.eu), poi riavvia CubeWatch.
  Senza PawnIO funzionano comunque i sensori di schede video, dischi, RAM, rete e batteria.

## Struttura

- `src/CubeWatch.Core` - lettura dell'hardware (WMI) ed esportazione PDF
- `src/CubeWatch.Sensors` - sensori in tempo reale (libreria LibreHardwareMonitor)
- `src/CubeWatch.App` - finestra del programma (Windows Forms)
- `tests/PdfSmoke` - prova dell'esportazione PDF con dati inventati
- `tools/make_icon.py` - disegna l'icona del programma
