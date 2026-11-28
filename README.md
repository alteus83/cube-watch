# CubeWatch

Programma per Windows che mostra tutti i componenti del computer (CPU, RAM, scheda madre,
scheda video, monitor, dischi, rete, audio, USB, stampanti, batteria) e li esporta in un PDF.

## Come ottenere il programma (CubeWatch.exe)

1. Vai su GitHub, nella pagina del progetto, scheda **Actions**.
2. Apri l'esecuzione più recente di **Compila CubeWatch** (deve avere la spunta verde).
3. In fondo alla pagina, sezione **Artifacts**, scarica **CubeWatch-exe** (è uno zip).
4. Estrai lo zip e fai doppio clic su `CubeWatch.exe`. Non serve installare nulla.

## Come si usa

- All'avvio legge l'hardware da solo.
- A sinistra scegli la categoria, a destra vedi i dettagli. Ctrl+C copia le righe selezionate.
- **Aggiorna** rilegge tutto. **Esporta PDF...** salva il rapporto completo (con i valori dei sensori).
- **Sensori in tempo reale**: temperature, carico, frequenze, consumi, ventole, tensioni,
  aggiornati ogni secondo, con minimo e massimo da quando il programma è aperto.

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
