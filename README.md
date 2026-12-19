# LoxVersions

App für macOS und Windows, die mehrere Versionen von **Loxone Config** nebeneinander verwaltet: Release, Beta und Test parallel installiert, jede per Klick startbar. Auf dem Mac lebt sie in der Menüleiste, unter Windows im Infobereich der Taskleiste.

> Inoffizielles Werkzeug, nicht mit der Loxone Electronics GmbH verbunden. Das Repo enthält keine Loxone-Software; die App lädt die offiziellen Dateien direkt von Loxone.

## Funktionen (Mac und Windows)

- **Veröffentlichungsstand:** liest alle 30 Minuten den öffentlichen Update-Feed `https://update.loxone.com/updatecheck.xml` und zeigt, welche Version gerade Release, Beta oder Test ist.
- **Kennzeichnung:** jede Version wird mit dem Level markiert, auf dem sie geladen wurde („geladen als Test“).
- **Aufstiege:** wird eine Testversion später Beta oder Release, zeigt die App „↑ aus Test“ und schickt eine Mitteilung.
- **Laden und Installieren:** per Klick oder automatisch. Größe und CRC32 werden gegen den Feed geprüft; installiert wird nur, was gültig von Loxone signiert ist.
- **Parallel starten:** jede Version läuft als eigene Instanz; ein grüner Punkt zeigt laufende Versionen.
- **Vorhandene Installationen** werden erkannt und angezeigt (aber nie entfernt).
- **Setup importieren** für Builds aus anderen Quellen.

## macOS

- Feed-Abschnitt `configmac` (DMG).
- Installation als `~/Library/Application Support/LoxVersions/versions/<Version>/Loxone Config <Version>.app`.
- Prüft die Code-Signatur mit Loxones Team-ID `6RTZZ2378K`.
- Erkennt Installationen in `/Applications` und `~/Applications`.
- Löschen legt die Version in den Papierkorb.

**Installation:** `LoxVersions-<Version>.dmg` unter [Releases](../../releases) laden, öffnen und `LoxVersions.app` nach „Programme“ ziehen. Voraussetzung: macOS 14 oder neuer, Mac mit Apple Silicon.

## Windows

- Feed-Einträge `LoxoneConfigSetup_<Version>.zip`.
- Installiert über das offizielle Loxone-Setup, still und ohne Verknüpfungen, nach `C:\Program Files (x86)\Loxone\LoxoneConfig<Version>` (dasselbe Schema wie das Setup selbst). Dafür fragt Windows einmal pro Installation nach Administratorrechten.
- Prüft die Authenticode-Signatur auf „Loxone Electronics GmbH“.
- Erkennt alle Versionen unter `…\Loxone\` – auch umbenannte Ordner wie `LoxoneConfig17.3.11.10(Release)`; die Version wird aus der `LoxoneConfig.exe` gelesen.
- Deinstallieren nutzt den Uninstaller der jeweiligen Version (nur für Versionen, die LoxVersions installiert hat).
- Jede Config-Version hat unter Windows ohnehin eigene Datenordner (`%ProgramData%\Loxone\Loxone Config <Version>`, `%APPDATA%\Loxone\Loxone Config <Version>`).
- App-Daten: `%LOCALAPPDATA%\LoxVersions\` (`registry.json`, `settings.json`, `downloads\`).

**Installation:** `LoxVersions-<Version>-win-x64.exe` (bzw. `-win-arm64.exe` für ARM-Geräte) unter [Releases](../../releases) laden und starten – keine Installation nötig, .NET ist enthalten. Die exe ist nicht signiert: bei der SmartScreen-Warnung auf „Weitere Informationen“ → „Trotzdem ausführen“ klicken. Ein zweiter Start der exe öffnet das Popup der laufenden Instanz.

## Selbst bauen

```
./build.sh             # macOS → build/LoxVersions.app
./make-dmg.sh          # macOS → build/LoxVersions-<Version>.dmg
./windows/build.sh     # Windows (geht auch auf dem Mac) → build/windows/
```

Benötigt die Swift-Toolchain (Xcode) bzw. das .NET-SDK 10 oder neuer. Bei jedem Tag `v*` baut eine GitHub Action die Windows-exe und hängt sie an das Release.

## Bekannte Grenzen

- **Mac:** Alle Config-Versionen teilen sich `~/Library/Application Support/Loxone Config` (Einstellungen, Logs, Add-ons).
- **Windows:** Das Loxone-Setup führt nur einen gemeinsamen Eintrag „Loxone Config“ in der Windows-App-Liste; er zeigt auf die zuletzt installierte Version und verschwindet, wenn eine Version deinstalliert wird. Die übrigen Versionen bleiben davon unberührt.
- Der Feed enthält nur die jeweils aktuelle Version pro Level. Ältere Versionen, die die App nie im Feed gesehen hat, erscheinen als „unbekannt“.

## Lizenz

MIT, siehe [LICENSE](LICENSE).
