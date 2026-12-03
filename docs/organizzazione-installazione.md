# Organizzazione dell’installazione

Le maschere operative di UPlant usano l’organizzazione predefinita per i nuovi record. Le modifiche ai record esistenti conservano la loro associazione. La gestione delle organizzazioni è riservata all’account sviluppatore configurato per l’installazione.

Nei User Secrets del progetto UPlant o nella configurazione dell’ambiente, imposta:

- `AppSettings:DeveloperUsername` con lo username istituzionale usato dall’account sviluppatore in questa installazione. L’account trova **Organizzazioni** nella sezione degli strumenti riservati. Se il valore manca, la voce e le sue rotte rimangono inaccessibili.
- `AppSettings:DefaultOrganizationId` con il GUID dell’organizzazione attiva da usare. Se il database contiene una sola organizzazione attiva, UPlant la usa automaticamente. Se ce ne sono più di una, imposta il GUID esplicitamente.

Una nuova installazione può configurare questi valori in base all’istituzione che la ospita. Il valore di `DeveloperUsername` è uno username, senza password.
