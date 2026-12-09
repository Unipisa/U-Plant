# Stampa etichette con DYMO LabelManager Executive 640CB

## Stampa Bluetooth su Windows

Il programma `UPlant.Dymo.Windows` riceve l’etichetta dal portale e stampa via Bluetooth LE sulla 640CB. Per questa modalità serve il programma UPlant, senza DYMO Connect. Sul PC è necessaria una versione di Windows con Bluetooth LE e compatibile con il pacchetto pubblicato.

### Installazione sul PC che stampa

1. Scarica [UPlant-Dymo-Bluetooth-win-x64.zip](https://github.com/Unipisa/U-Plant/releases/latest/download/UPlant-Dymo-Bluetooth-win-x64.zip). Il pacchetto include il runtime .NET.
2. Estrai tutto lo ZIP in una cartella definitiva sul PC Windows x64 che stampa. Apri PowerShell in quella cartella con l’utente Windows che userà la stampa ed esegui questi comandi.

   ```powershell
   Set-ExecutionPolicy -Scope Process -ExecutionPolicy RemoteSigned
   .\Register-UPlantDymo.ps1 -PortalUrl 'https://uplant.miosito.it/'
   ```

   Sostituisci `https://uplant.miosito.it/` con l’indirizzo HTTPS effettivo del portale, includendo il percorso se presente. Se PowerShell chiede conferma per il criterio, scegli **Sì**. Il criterio vale solo per la sessione corrente. La registrazione resta attiva per quell’utente dopo la chiusura di PowerShell e dopo il riavvio del PC. Conserva i file nella cartella da cui hai eseguito lo script.

   Se PowerShell segnala che lo script scaricato non è firmato, verifica che provenga dallo ZIP UPlant ricevuto e sblocca quel file con `Unblock-File -LiteralPath .\Register-UPlantDymo.ps1`. Poi ripeti il comando di registrazione.

3. Dopo la configurazione del server, apri UPlant dal PC e premi **Stampa etichetta** con la DYMO accesa. Al primo avvio il browser può chiedere il permesso di aprire il programma Windows.

### Configurazione sul server

Pubblica il portale aggiornato e aggiungi queste chiavi dentro `AppSettings` nella configurazione dell’ambiente.

```json
{
  "AppSettings": {
    "LabelPrinting": {
      "BluetoothOnWindows": true,
      "ShowDialog": false,
      "BluetoothIndividualTapeMm": 24
    }
  }
}
```

Con `BluetoothOnWindows: true` e `ShowDialog: false`, ogni pulsante invia una copia direttamente alla 640CB.

- **Icona stampante** per l’etichetta dell’individuo con nome, IPEN, progressivo e QR. La larghezza predefinita è 24 mm. Imposta `BluetoothIndividualTapeMm` a `19` per usare la cassetta da 19 mm. Il programma adatta il QR alla fascia stampabile usando moduli interi e un bordo bianco di almeno quattro moduli.
- **Icona seme** per la bustina. Inserisci il nastro da 12 mm. L’etichetta riporta nome scientifico e IPEN, oppure il progressivo dell’accessione quando l’IPEN manca nel dettaglio. La trovi nella ricerca individui e nei dettagli di individuo e accessione.

Per collaudare un QR AutoFit anche sulla bustina, imposta `BluetoothSeedPacketQr` a `true` dentro `LabelPrinting`. Sulla riga o sulla scheda di un individuo, il pulsante da 12 mm stampa anche il progressivo e il QR apre la stessa scheda del pulsante stampante. Nel dettaglio dell’accessione, il QR apre invece la scheda dell’accessione. Usa la fotocamera del telefono o, per il QR dell’individuo, una versione aggiornata di UPlant Mobile. Con `false` la bustina viene stampata con il solo testo.

Inserisci la cassetta del formato scelto prima di stampare. Per i formati da 19 e 12 mm, aggiorna il portale e il programma Windows insieme. Puoi sostituire i file nella cartella già registrata.

Con `ShowDialog: true`, il popup resta disponibile per l’etichetta da 24 mm e permette di scegliere da 1 a 20 copie. Se Windows rileva più 640CB, il programma ti chiede quale usare.

Per la stampa diretta lascia accesa solo la 640CB da usare. Per rimuovere la registrazione, esegui lo stesso script con lo stesso indirizzo e aggiungi `-Unregister`.

Aggiorna il programma Windows e il portale insieme. Le richieste di stampa scadono dopo un minuto e sono conservate in memoria sul server. L’emissione e il ritiro devono passare per la stessa istanza UPlant.

### Preparazione del pacchetto dal progetto sorgente

Dalla radice del repository, pubblica il programma con il runtime incluso. Comprimi il contenuto della cartella `publish` in `UPlant-Dymo-Bluetooth-win-x64.zip`, con `Register-UPlantDymo.ps1` e `UPlant.Dymo.Windows.exe` alla radice dello ZIP.

```powershell
dotnet publish UPlant.Dymo.Windows -c Release -r win-x64 --self-contained true
```

## Stampa USB

UPlant usa il framework JavaScript DYMO Connect incluso nel progetto. Sul PC
che apre il browser servono DYMO Connect Desktop, il servizio web locale attivo
e la 640CB collegata via USB. La stampante non deve essere collegata al server.

Ricerca individui e Dettaglio accessione condividono il modulo
`UPlant/wwwroot/js/uplant-dymo.js` e la finestra `_DymoLabelPrinting.cshtml`.
La finestra permette di selezionare una 640CB connessa, visualizzare l'anteprima
e inviare da 1 a 20 copie con taglio automatico e allineamento a sinistra.
L'invio avviene solo premendo Stampa; non vengono effettuati tentativi automatici.
La conferma riguarda l'accettazione del comando, non la conclusione fisica.
Gli esiti di invio, sia in modalità diretta sia con popup, usano lo stesso
avviso in alto nella pagina: verde per l'invio riuscito e rosso per l'errore.
Al termine dell'invio la popup si chiude. La pagina e i risultati della ricerca
restano caricati; i messaggi non vengono inseriti nelle celle della tabella.

### Popup oppure stampa diretta via USB

In `appsettings.json`, all'interno di `AppSettings`, è disponibile:

```json
"LabelPrinting": {
  "BluetoothOnWindows": false,
  "ShowDialog": true,
  "PrinterName": ""
}
```

Se la sezione o `ShowDialog` mancano, il popup rimane attivo. Con
`ShowDialog: false`, il pulsante invia direttamente una sola copia senza aprire
il popup o generare l'anteprima. L'esito e gli errori compaiono in alto nella pagina
come avvisi verdi o rossi, senza ricaricamenti o modifiche alle colonne della tabella;
durante l'operazione i doppi clic non producono stampe aggiuntive.

Nella popup compaiono sia le LabelWriter 450 sia le LabelManager 640CB connesse.
`PrinterName` è facoltativo e corrisponde al nome restituito da DYMO Connect,
ad esempio `LME640CB <identificativo>`. Se è vuoto, la stampa diretta richiede una sola
stampante compatibile connessa (450 o 640CB). Con più stampanti occorre indicare il nome esatto; se quella configurata
non è connessa, UPlant segnala l'errore senza usare un'altra stampante.
Nel popup, il nome configurato è proposto come selezione iniziale.
La selezione determina automaticamente il template e i parametri di stampa:
640CB usa il nastro da 24 mm; 450 usa il modello originale 11352.
Senza nome configurato, la popup propone la 640CB se connessa, altrimenti la 450.
Riavviare l'applicazione dopo una modifica alla configurazione.

## Template verificato

Il template originale della DYMO LabelWriter 450 è conservato in
`UPlant/wwwroot/labels/individual-450-11352.xml`. Deriva dall'XML incorporato nella
precedente pagina Ricerca individui e conserva formato `11352 Return Address Int`,
caratteri e posizioni originali. I campi sono riempiti attraverso il DOM XML;
il nome conserva l'a capo dopo la prima parola quando supera 15 caratteri.
Per la 450 vengono usati `LabelWriterPrintParams`, con il numero di copie scelto
nella popup oppure una sola copia in modalità diretta.

`UPlant/wwwroot/labels/individual-640cb-24mm.xml` deriva dal modello da 24 mm
creato e verificato direttamente in DYMO Connect dall'operatore:

- formato nastro `24X7-TAPE BLACK/WHITE`;
- layout `GrowingDynamicLayoutManager`, lunghezza automatica;
- QR nativo con `Size=AutoFit`, geometria conservata dal modello;
- testo Segoe UI da 12 punti in grassetto, con adattamento `None`;
- nome botanico, IPEN e numero dell'individuo su tre righe.

Il modello non ha una lunghezza fissa di 60 mm. Il formato originale occupa
circa 83 mm di nastro; per testi più lunghi UPlant aumenta la larghezza della
riga e dell'area di stampa, conservando il carattere, anziché tagliare il testo
oppure rimpicciolirlo. Gli altri riquadri e la larghezza del nastro restano invariati.

I segnaposto `{{nome}}`, `{{ipen}}`, `{{progressivo}}` e `{{url}}` sono riempiti
attraverso il DOM XML. Il QR contiene l'URL assoluto generato da MVC per il
dettaglio dell'individuo. Sono aggiornati sia `Data/DataString` sia
`TextDataHolder/Value`, conservando `EQRCodeType=QRCodeText`.

Il template usa estensione `.xml` per essere distribuito dai file statici di
ASP.NET Core. Una copia con estensione `.dymo` è apribile in Connect.
Il caricamento rivalida la cache e include una versione per le prove successive.
La cassetta da 24 mm va verificata sulla stampante: il template non ne rileva
la larghezza. I margini predefiniti e l'avanzamento meccanico non possono essere
valutati soltanto dall'anteprima: serve una verifica su nastro.

## Verifica

- Compilazione: `dotnet build UPlant/UPlant.csproj --no-restore`.
- Browser: `pwsh -File tests/Test-DymoPrinting.ps1` (Edge installato).
  Usa il DOM e il framework DYMO reali, simulando rilevamento, anteprima e invio
  per non consumare nastro. Verifica valori speciali, URL del QR, AutoFit,
  caratteri originali, lunghezza automatica, disconnessione, copie, taglio e doppi clic.
- Postazione: stampare una copia da entrambe le pagine, controllare dimensioni,
  taglio e lettura del QR. Verificare anche un nome botanico lungo.

Il metodo storico `CommonController.PrintLabel` non viene richiamato dai pulsanti
aggiornati: la stampa passa dal browser al servizio DYMO sul PC dell'operatore.
