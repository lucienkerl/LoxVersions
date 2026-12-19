# LoxVersions

Menüleisten-App für macOS, die mehrere Versionen von **Loxone Config für Mac** nebeneinander verwaltet: Release, Beta und Test parallel installiert, jede per Klick startbar.

> Inoffizielles Werkzeug, nicht mit der Loxone Electronics GmbH verbunden. Das Repo enthält keine Loxone-Software; die App lädt die offiziellen DMGs direkt von Loxone.

## Funktionen

- **Veröffentlichungsstand:** liest alle 30 Minuten den öffentlichen Update-Feed `https://update.loxone.com/updatecheck.xml` (Abschnitt `configmac`) und zeigt, welche Mac-Version gerade Release, Beta oder Test ist.
- **Kennzeichnung:** jede Version wird mit dem Level markiert, auf dem sie geladen wurde („geladen als Test“).
- **Aufstiege:** wird eine Testversion später Beta oder Release, zeigt das Menü „↑ aus Test“ und schickt eine Mitteilung.
- **Laden und Installieren:** per Klick oder automatisch. Größe und CRC32 werden gegen den Feed geprüft; installiert wird nur eine gültig von Loxone signierte App (Team-ID `6RTZZ2378K`).
- **Parallel starten:** jede Version läuft als eigene Instanz; ein grüner Punkt zeigt laufende Versionen.
- **Vorhandene Installationen** in `/Applications` und `~/Applications` werden erkannt (und nie gelöscht).
- **DMG importieren** für Builds aus anderen Quellen.

## Ablage

```
~/Library/Application Support/LoxVersions/
├── versions/<Version>/Loxone Config <Version>.app
├── downloads/        (DMG nur während Download und Installation)
└── registry.json     (Level, Aufstiege, Zeitpunkte)
```

Das Level steht bewusst nicht im Dateinamen, damit eine Version bei einem Aufstieg nicht umbenannt werden muss.

## Installation

1. `LoxVersions-<Version>.dmg` unter [Releases](../../releases) laden, öffnen und `LoxVersions.app` nach „Programme“ ziehen.
2. Die App ist nur ad-hoc signiert und nicht notarisiert. Beim ersten Start blockiert macOS sie: dann unter **Systemeinstellungen → Datenschutz & Sicherheit** auf **„Trotzdem öffnen“** klicken.

Voraussetzung: macOS 14 oder neuer, Mac mit Apple Silicon.

## Selbst bauen

```
./build.sh       # → build/LoxVersions.app
./make-dmg.sh    # → build/LoxVersions-<Version>.dmg
```

Benötigt Xcode bzw. die Swift-Toolchain (Swift 5.10+).

## Bekannte Grenzen

- Alle Config-Versionen teilen sich `~/Library/Application Support/Loxone Config` (Einstellungen, Logs, Add-ons).
- Der Feed enthält nur die jeweils aktuelle Version pro Level. Ältere Versionen, die die App nie im Feed gesehen hat, erscheinen als „unbekannt“.

## Lizenz

MIT, siehe [LICENSE](LICENSE).
