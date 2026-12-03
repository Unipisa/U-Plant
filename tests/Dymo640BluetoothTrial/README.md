# Prova Bluetooth da Windows

Questa prova invia una sola etichetta `UPLANT PC BLE` a una DYMO LabelManager Executive 640CB. Il programma usa il Bluetooth LE del PC e lo stesso formato di stampa di UPlant Mobile.

Su Windows con il SDK .NET 10, dalla cartella principale del repository:

```powershell
dotnet run --project tests/Dymo640BluetoothTrial -- --scan
```

La scansione elenca le stampanti rilevate senza stampare. Per verificare la stampa, scollega il cavo della DYMO dal PC, accendi la stampante con un nastro da 24 mm e chiudi eventuali app sul telefono che la stanno usando. Poi esegui:

```powershell
dotnet run --project tests/Dymo640BluetoothTrial
```

Il programma mostra la stampante trovata. Digita `STAMPA` per confermare. Se l'invio parte ma manca una conferma, verifica se l'etichetta è uscita prima di riprovare. Se Windows rifiuta una scrittura, il programma mostra il blocco, la sua lunghezza e lo stato Bluetooth.

`--self-test` verifica il lavoro di stampa generato senza accedere al Bluetooth.
