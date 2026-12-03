# Organizzazione dell’installazione

Le maschere operative di UPlant usano l’organizzazione predefinita per i nuovi record. Le modifiche ai record esistenti conservano la loro associazione. La gestione delle organizzazioni è riservata all’account sviluppatore configurato per l’installazione.

Puoi aggiungere le chiavi direttamente dentro `AppSettings` nel file `appsettings` dell’ambiente. Nei User Secrets usa i percorsi completi `AppSettings:DeveloperUsername` e `AppSettings:DefaultOrganizationId`.

```json
{
  "AppSettings": {
    "DeveloperUsername": "",
    "DefaultOrganizationId": ""
  }
}
```

- `DeveloperUsername` contiene lo username istituzionale dell’account sviluppatore. Quell’account trova **Organizzazioni** negli strumenti riservati. Con il valore vuoto, la gestione rimane inaccessibile.
- `DefaultOrganizationId` contiene il GUID dell’organizzazione attiva da usare. Se il database contiene una sola organizzazione attiva, lascia il valore vuoto oppure ometti la chiave e UPlant la usa automaticamente. Se ce ne sono più di una, imposta il GUID esplicitamente.
