# UPlant Mobile per Android

UPlant Mobile permette di consultare gli individui, aggiornare le coordinate sul campo, gestire gli individui nei percorsi, stampare le etichette con la DYMO 640CB e gestire gli interventi sugli alberi. L’interfaccia è disponibile in italiano e inglese.

## Primo accesso

1. Installa l’APK di UPlant Mobile dagli allegati della [release GitHub](https://github.com/Unipisa/U-Plant/releases/latest). Lo stesso APK serve per una nuova installazione e per aggiornare una copia con la stessa firma. Se il telefono accetta solo app da Google Play, usa il link di distribuzione o di test interno fornito dall’amministratore, quando disponibile.
2. Apri **UPlant Mobile** e scegli **IT** o **EN**. Inserisci l’indirizzo HTTPS del portale UPlant, includendo il percorso se fa parte dell’indirizzo. Per esempio, `https://uplant.example.org/`.
3. Tocca **Accedi**. Prendi nota del codice mostrato e tocca **Apri il browser**.
4. Accedi al portale con l’account UPlant. Confronta il codice e conferma solo se coincide con quello che vedi nell’app. Se il browser resta aperto, tocca **Torna a UPlant Mobile**.
5. Nel menu compaiono le funzioni consentite dal tuo profilo. Se la sessione scade, accedi di nuovo. Per terminarla, usa **Esci dall’app**.

## Individuo

1. Apri **Individuo**. Tocca **Leggi QR**, autorizza la fotocamera e inquadra il codice dell’etichetta del portale configurato. Puoi anche inserire il **Nome scientifico**, scegliere un suggerimento o toccare **Cerca**, poi aprire il risultato con **Apri scheda**.
2. Usa **Ricerca avanzata** se vuoi restringere la ricerca per **Settore** o **Collezione**. I suggerimenti del nome compaiono da tre caratteri. Quando ne selezioni uno, la ricerca parte e la tastiera si chiude. Dal risultato puoi leggere lo **Stato** sotto il nome scientifico, ad esempio **Vivo**, **Malato** o **Morto**. Lo stato **Morto** è evidenziato in rosso.
3. Nella scheda puoi consultare stato attuale, progressivo, IPEN, settore, collezione e storico. Quando sono presenti, vedi anche latitudine e longitudine. Tocca il nome di un’immagine per vederla in UPlant Mobile. Tocca il nome di un documento per aprirlo con un’app compatibile sul telefono.

L’apertura degli allegati richiede UPlant Mobile **0.2.3** e il portale aggiornato.

Dalla versione **0.2.2**, **Leggi QR** riconosce anche il collegamento breve stampato sull’etichetta dell’individuo da 12 mm. Per leggere un QR di un altro portale, tocca **Esci dall’app**, inserisci l’indirizzo HTTPS completo di quel portale e accedi di nuovo. Il QR della bustina stampata dal dettaglio dell’accessione apre l’accessione nel browser con la fotocamera del telefono.

Se il profilo consente la modifica, puoi aggiungere storico, immagini e documenti dalla scheda.

- **+ Storico** aggiunge una riga di storico. Seleziona stato e condizione, descrivi le operazioni colturali e tocca **Salva**. La riga riporta l’utente che l’ha registrata.
- **+ Immagine** permette di scegliere un’immagine sul telefono e inserire descrizione e crediti prima di salvarla.
- **+ Documento** permette di scegliere un file sul telefono e aggiungere una descrizione prima di salvarlo.

Attendi **Salvato sul server** prima di lasciare la scheda. Storico, documenti e immagini sono associati all’individuo nel portale. Formati e dimensioni degli allegati dipendono dalla configurazione del server. L’elaborazione delle immagini richiede un server Windows.

### Salvare la posizione GPS

1. Raggiungi l’individuo e apri la sua scheda con la ricerca oppure con **Leggi QR**.
2. Tocca **Usa posizione GPS**. Alla prima richiesta, consenti ad Android l’accesso alla posizione mentre usi l’app. Se Android offre la scelta, seleziona la posizione precisa.
3. Controlla latitudine, longitudine e precisione stimata, quando disponibile. Tocca **Salva** per aggiornare le coordinate nel portale oppure **Annulla** per scartare il rilevamento.
4. Attendi **Salvato sul server** e verifica le coordinate nella scheda.

Il pulsante è disponibile per **Administrator** e **Operator**. Il GPS e lo stato nei risultati richiedono UPlant Mobile **0.2.6** e il portale aggiornato.

## Percorsi

1. Dal menu apri **Percorsi** e seleziona un percorso esistente. Nella scheda trovi gli individui già associati. Un indicatore rosso e la scritta **Morta** evidenziano le piante registrate come morte.
2. Tocca **Aggiungi individui**. Puoi usare la stessa ricerca di **Individuo**, con nome scientifico, suggerimenti, filtri per settore e collezione, oppure toccare **Leggi QR** e inquadrare l’etichetta.
3. Dalla ricerca tocca **Aggiungi al percorso** sul risultato desiderato. I risultati mostrano già lo stato della pianta. Con il QR, l’app passa direttamente alla conferma.
4. Controlla nome, progressivo, stato e percorso, quindi tocca **Aggiungi**. Puoi continuare ad aggiungere individui allo stesso percorso. Se uno è già presente, l’app lo segnala.
5. Tocca **Torna al percorso** per vedere la lista aggiornata. Per rimuovere un individuo, tocca il **cestino** sulla sua riga e conferma con **Rimuovi**. L’operazione rimuove il collegamento al percorso selezionato.

Possono aggiungere e rimuovere individui gli **Administrator** e gli **Operator** con ruolo **Discover**. I **Reader** con ruolo **Discover** possono consultare i percorsi. La sezione richiede UPlant Mobile **0.2.6** e il portale aggiornato.

## Etichette

1. Accendi la **DYMO LabelManager Executive 640CB**, inserisci un nastro da **24 mm** e tieni la stampante vicino al telefono.
2. In **Etichette** cerca l’individuo per nome scientifico. Puoi usare gli stessi suggerimenti e filtri della ricerca **Individuo**. La tastiera si chiude quando tocchi un suggerimento.
3. Controlla il progressivo del risultato e tocca **Stampa etichetta**. Alla prima richiesta, consenti a UPlant l’accesso ai **dispositivi nelle vicinanze**. Su Android 11 o precedenti, la ricerca Bluetooth richiede anche il permesso di posizione.
4. La stampante riceve direttamente dal telefono una copia con nome botanico, IPEN, progressivo breve e QR. Controlla il messaggio di esito nella schermata. Se la stampante ha già fatto uscire l’etichetta, evita di ritoccare **Stampa etichetta** anche se l’app non ha ricevuto la conferma.

## Alberi

1. Apri **Alberi**. Nell’elenco compaiono prima gli alberi con interventi aperti, ordinati per priorità. Cerca per **nome scientifico o progressivo**, oppure usa **Leggi QR**.
2. La tastiera si chiude quando avvii la ricerca o apri un risultato. Tocca **Interventi** per vedere gli interventi aperti e chiusi nella scheda dell’albero.
3. Se puoi modificare gli interventi, tocca **+ Intervento** per aprirne uno. Indica priorità, tipo, fornitore e motivo. Scegli stato e condizione se la scheda non li ha già recuperati dallo storico.
4. Per aggiornare un intervento usa **Modifica intervento**. Per chiuderlo, indica l’**Esito**, seleziona **Intervento chiuso**, conferma stato e condizione e salva. L’esito viene aggiunto anche allo storico dell’individuo.

Per aprire, aggiornare e chiudere interventi serve un profilo **Administrator** oppure **Operator** con il ruolo **TreeManager**. La modifica di un intervento già chiuso è riservata agli amministratori.

## Se qualcosa non funziona

| Cosa succede | Cosa controllare |
| --- | --- |
| Il portale non si apre o la ricerca mobile è indisponibile | Verifica l’indirizzo HTTPS, la connessione del telefono e che il portale sia stato aggiornato per UPlant Mobile. |
| Un pulsante manca o una schermata dice che non hai accesso | Chiedi all’amministratore di verificare i ruoli del tuo account nel portale. |
| Il QR non apre la scheda | Controlla il permesso della fotocamera e che il codice provenga dallo stesso portale configurato nell’app. Puoi cercare la scheda manualmente. |
| Il GPS non rileva la posizione o mostra una precisione insufficiente | Attiva la posizione, controlla il permesso di UPlant Mobile e riprova in un luogo con segnale migliore. |
| Dopo una rimozione l’app chiede di verificare | Riapri il percorso per verificare se l’individuo è ancora presente. |
| La stampante non viene trovata | Attiva il Bluetooth e controlla che la 640CB sia accesa e vicina. Se l’app ne trova più di una, lascia accesa quella che vuoi usare. |
| Un allegato viene rifiutato | Verifica il formato e la dimensione consentiti dal portale. |
| L’app dice che l’intervento è stato modificato | Tocca **Aggiorna scheda**, controlla i dati aggiornati e ripeti la modifica. |

Per compilazione, configurazione e pubblicazione, consulta il [README del progetto Android](../UPlant.Mobile/README.md).
