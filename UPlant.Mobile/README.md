# UPlant.Mobile

Client .NET MAUI per Android, con interfaccia italiana e inglese. Richiede un’istanza HTTPS di UPlant con i nuovi endpoint mobile e il provider di accesso del portale configurato.

Per accesso, ricerca, GPS, percorsi, stampa e interventi consulta la [guida utente di UPlant Mobile](../docs/uplant-mobile-guida.md).

## Compilazione

Installa .NET 10, il workload MAUI Android, Android SDK e JDK. Il progetto ha una compilazione indipendente da `UPlant.sln`.

```powershell
dotnet workload restore UPlant.Mobile/UPlant.Mobile.csproj
dotnet build UPlant.Mobile/UPlant.Mobile.csproj
```

Se SDK e JDK sono in percorsi personalizzati, passali al build come `AndroidSdkDirectory` e `JavaSdkDirectory`. Per ottenere un APK di debug installabile direttamente, usa `-p:EmbedAssembliesIntoApk=true`.

Il primo avvio chiede l’indirizzo HTTPS del portale, raggiungibile dal telefono e con un certificato attendibile. Per preimpostarlo nella build passa, ad esempio, `-p:UPlantServerUrl=https://uplant.example.org/`.

## APK per le release GitHub

Salva l’APK firmato da allegare alla release in `UPlant.Mobile/bin/Release/UPlant-Mobile-<versione>.apk`. Usa nel nome la versione visualizzata dall’app, ad esempio `UPlant-Mobile-0.2.6.apk`.

## Test interno su Google Play

Per i dispositivi che accettano solo installazioni dal Play Store, prepara un Android App Bundle con `-c Release -p:AndroidPackageFormats=aab`. Firma il file AAB con la chiave di caricamento associata all’app `it.unipi.uplant.mobile` e caricalo nel canale **Test interno** dalla Play Console dell’organizzazione. Aggiungi gli account Google dei tester e condividi il link di adesione. Su un dispositivo aziendale con Managed Google Play, chiedi all’amministratore di abilitare l’app per il profilo di lavoro.

La chiave di caricamento appartiene all’organizzazione. Tieni il keystore e le password fuori dal repository. Per ogni nuovo caricamento usa un `ApplicationVersion` maggiore di quello dell’ultimo bundle caricato. Consulta la [procedura di firma](https://support.google.com/googleplay/android-developer/answer/9842756) e la [guida al test interno](https://support.google.com/googleplay/android-developer/answer/9845334).

## Accesso e profilo

1. Nell’app, premi **Accedi** e annota il codice mostrato.
2. Nel browser, accedi a UPlant e conferma se il codice coincide. Il browser prova a riaprire UPlant Mobile. Se resta aperto, premi **Torna a UPlant Mobile**.
3. I pulsanti disponibili si basano sui ruoli del portale. **Individuo**, **Percorsi**, **Etichette** e **Alberi** aprono le schermate native dell’app.

La conferma è valida per tre minuti e utilizzabile una sola volta. La sessione mobile dura al massimo un’ora e si perde quando Android chiude il processo. **Esci dall’app** chiude quella sessione. Il browser gestisce la sua sessione UPlant.

Il prototipo conserva le conferme in memoria sul server. Esegui il collaudo con una singola istanza UPlant. Per un deployment con più repliche serve uno store condiviso che consumi ogni conferma una sola volta in modo atomico.

## Collaudo

- Confronta la schermata di un amministratore, un operatore e un lettore con e senza `TreeManager`. Cambia lingua prima e dopo l’accesso.
- Controlla annullamento, scadenza, account disabilitato ed uscita dall’app.
- **Individuo** apre la ricerca per consultazione. In **Etichette** la ricerca permette anche di stampare. Digita almeno tre caratteri del nome scientifico per vedere i suggerimenti o usa **Ricerca avanzata** per selezionare settore e collezione. Il server UPlant deve includere le rotte protette `mobile/individuals` e `mobile/individuals/filters`.
- In **Individuo**, **Leggi QR** apre la scheda del QR del portale configurato. Si può anche aprire la scheda dal risultato della ricerca. I ruoli abilitati possono aggiungere storico, immagini e documenti. Le scritture usano il database e le cartelle già configurati sul server. L’elaborazione delle immagini usa la stessa piattaforma Windows del portale.
- Verifica lo stato nei risultati della ricerca e nella scheda dell’individuo. Prova **Usa posizione GPS** da un telefono o tablet Android, sia confermando sia annullando il salvataggio. La scrittura usa la rotta protetta `mobile/individuals/{id}/coordinates`.
- In **Percorsi**, confronta i permessi di amministratore, operatore con **Discover** e lettore con **Discover**. Aggiungi un individuo dalla ricerca e uno dal QR, prova un doppio inserimento, controlla l’indicatore **Morta** e rimuovi una riga con il cestino. Il portale deve includere le rotte protette `mobile/routes`.
- Per stampare, accendi una DYMO 640CB con nastro da 24 mm e da **Etichette** tocca **Stampa etichetta** sul risultato. Concedi l’accesso ai dispositivi nelle vicinanze alla prima richiesta. L’app invia via Bluetooth LE il nome, l’IPEN, il progressivo breve e il QR del dettaglio, come sul PC.
- **Alberi** apre la ricerca per nome o progressivo e la lettura del QR. Chi ha i permessi può aprire, aggiornare e chiudere interventi. La chiusura aggiorna anche lo storico dell’individuo. Il portale deve includere le rotte protette `mobile/trees`.

La stampa usa la connessione Bluetooth LE alla 640CB direttamente da Android. Per l’uso della stampante consulta la [guida della 640CB](https://download.dymo.com/dymo/user-guides/LabelManager/LM640/LM640_UserGuide.en.pdf#page=19).
