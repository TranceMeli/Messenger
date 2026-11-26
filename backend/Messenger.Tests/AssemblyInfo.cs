// Die Integrationstests setzen Konfiguration über Prozess-Umgebungsvariablen und dürfen daher nicht parallel laufen.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
