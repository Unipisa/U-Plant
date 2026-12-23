# UPlant

## Regole di sviluppo del progetto

Usa questo file come riferimento permanente per lo sviluppo di UPlant.

- Prima di iniziare un intervento, leggi le regole del progetto e le eventuali istruzioni specifiche delle cartelle interessate. Tienine conto nella scelta della soluzione e dei test.
- Quando concordiamo una regola valida anche per i lavori futuri, aggiungila alla sezione pertinente. Distingui le decisioni permanenti dalle richieste occasionali e conserva le regole precedenti ancora valide.
- Se una nuova decisione modifica una regola, aggiorna la regola esistente per evitare indicazioni contraddittorie. Se la portata della modifica è ambigua, chiedi chiarimenti prima di renderla permanente.
- Prima di concludere, verifica che il lavoro rispetti le regole applicabili e segnala eventuali scostamenti o verifiche ancora da eseguire.
- Includi gli aggiornamenti di questo file nei commit pertinenti per condividere le regole con chi lavora sul repository.

## Stampa DYMO

Per ogni modifica alla stampa DYMO, verifica se va aggiornato anche il client Windows. Considera il formato delle etichette, i dati inviati dal portale, il protocollo di stampa e l’installatore.

Quando la modifica riguarda il client Windows o il setup:

1. Esegui `dotnet run --project tests/Dymo640BluetoothTrial -- --self-test`. Se cambia il portale, esegui anche `dotnet run --project tests/UPlant.RegressionChecks`.
2. Rigenera `UPlant-Dymo-Setup-win-x64.exe` con `./tools/DymoSetup/Build.ps1` in Release, con il runtime .NET incluso. Esegui il setup con `--self-test` e verifica il codice di uscita.
3. Prepara una nuova release GitHub dedicata al client con tag `dymo-vX.Y.Z`, collegata al commit distribuito. Allega l’EXE aggiornato e includi nelle note il link diretto, le novità, i requisiti del portale, il mini HowTo in italiano per installazione, aggiornamento e ripristino e lo SHA-256. Mantieni invariata la release generale Latest.
4. Quando la pubblicazione è autorizzata, pubblica la release e verifica che lo SHA-256 dell’allegato corrisponda al file locale. Altrimenti segnala esplicitamente che la pubblicazione è ancora da effettuare.

Nel riepilogo indica se occorre aggiornare il portale, il client Windows o entrambi. Il deploy del portale non aggiorna il client sui PC.
