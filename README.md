<div align="center">

<img src="docs/icon.png" width="128" alt="LoxVersions-Icon">

# LoxVersions

**Release, Beta und Test von Loxone Config – parallel installiert, mit einem Klick gestartet.**

Für macOS (Menüleiste) und Windows (Infobereich).

<br>

[![Download für macOS](https://img.shields.io/badge/Download-macOS_(Apple_Silicon)-000000?style=for-the-badge&logo=apple&logoColor=white)](https://github.com/lucienkerl/LoxVersions/releases/latest/download/LoxVersions.dmg)
[![Download für Windows x64](https://img.shields.io/badge/Download-Windows_x64-0078D4?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/lucienkerl/LoxVersions/releases/latest/download/LoxVersions-win-x64.exe)
[![Download für Windows ARM64](https://img.shields.io/badge/Download-Windows_ARM64-0078D4?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/lucienkerl/LoxVersions/releases/latest/download/LoxVersions-win-arm64.exe)

<sub>Immer die neueste Version · [alle Releases](../../releases) · macOS 14+ · Windows 10/11 · **[Projektseite](https://lucienkerl.github.io/LoxVersions/)**</sub>

<br>

[![Release](https://img.shields.io/github/v/release/lucienkerl/LoxVersions?label=Version&color=2ea44f)](../../releases/latest)
[![Downloads](https://img.shields.io/github/downloads/lucienkerl/LoxVersions/total?label=Downloads&color=2ea44f)](../../releases)
[![Lizenz: MIT](https://img.shields.io/badge/Lizenz-MIT-blue)](LICENSE)

</div>

<table>
  <tr>
    <th>macOS</th>
    <th>Windows</th>
  </tr>
  <tr>
    <td valign="top">
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/screens/mac-desktop-dark.png">
        <img src="docs/screens/mac-desktop.png" width="520" alt="LoxVersions in der Mac-Menüleiste">
      </picture>
      <br><sub>Lebt in der Menüleiste</sub>
    </td>
    <td valign="top">
      <img src="docs/screens/windows-desktop.png" width="260" alt="LoxVersions im Windows-Infobereich">
      <br><sub>Lebt im Infobereich der Taskleiste</sub>
    </td>
  </tr>
</table>

## Was die App kann

| | |
|---|---|
| 📡 **Immer aktuell** | Zeigt, welche Version gerade **Release**, **Beta** oder **Test** ist – direkt aus Loxones Update-Feed, alle 30 Minuten. |
| 🏷️ **Gekennzeichnet** | Jede Version merkt sich, als was sie geladen wurde: `geladen als Test`. |
| ⬆️ **Aufstiege** | Wird eine Testversion zur Beta oder zum Release, zeigt die App `↑ aus Test` und meldet sich. |
| ⬇️ **Ein Klick zum Laden** | Download, Prüfung und Installation in einem Schritt – auf Wunsch automatisch. |
| 🔒 **Geprüft** | Größe und CRC32 gegen den Feed, Installation nur mit gültiger Loxone-Signatur. |
| ▶️ **Parallel starten** | Klick auf eine Version startet sie (oder lädt sie, falls noch nicht da). Jede läuft als eigene Instanz, ein grüner Punkt zeigt, was gerade läuft. |
| 🧹 **Aufräumen** | Alte Test- und/oder Beta-Versionen mit einem Klick entfernen – die neueste je Kanal, Veröffentlichtes, Laufendes und Releases bleiben. Dazu „Unbekannte Versionen“: alles, was nie im Update-Feed war (auch selbst installierte oder umbenannte Ordner). |
| 🔎 **Findet Vorhandenes** | Bereits installierte Versionen erscheinen automatisch in der Liste. |
| 🔔 **Selbst-Update** | Erscheint eine neue LoxVersions-Version auf GitHub, genügt ein Klick auf **Installieren**: laden, prüfen (Mac: Signatur + Notarisierung, Windows: SHA-256), austauschen, neu starten. |

<p align="center">
  <img src="docs/screens/mac-update-banner.png" width="380" alt="Hinweis auf eine neue LoxVersions-Version">
</p>

## So funktioniert's

```mermaid
flowchart LR
    A[📡 Loxone<br/>Update-Feed] --> B[⬇️ Download]
    B --> C[🔒 CRC32 +<br/>Signatur]
    C --> D[📦 Eigener Ordner<br/>pro Version]
    D --> E[▶️ Starten]
```

## Installieren

| | macOS | Windows |
|---|---|---|
| **Download** | [`LoxVersions.dmg`](https://github.com/lucienkerl/LoxVersions/releases/latest/download/LoxVersions.dmg) | [`LoxVersions-win-x64.exe`](https://github.com/lucienkerl/LoxVersions/releases/latest/download/LoxVersions-win-x64.exe)<br/>([`-win-arm64.exe`](https://github.com/lucienkerl/LoxVersions/releases/latest/download/LoxVersions-win-arm64.exe) für ARM-Geräte) |
| **Einrichten** | DMG öffnen, App nach „Programme“ ziehen | exe starten, im Popup **Installieren** klicken – kopiert sich nach `%LOCALAPPDATA%\Programs\LoxVersions` mit Startmenü-Eintrag. Kein Admin nötig, .NET ist enthalten |
| **Voraussetzung** | macOS 14+, Apple Silicon | Windows 10 / 11 |
| **Erster Start** | Startet direkt – signiert und von Apple notarisiert | Bei SmartScreen: *Weitere Informationen → Trotzdem ausführen* |

👉 **[Neueste Version laden](../../releases/latest)**

<details>
<summary><b>Wo landen die Versionen?</b></summary>

| | macOS | Windows |
|---|---|---|
| **Config-Versionen** | `~/Library/Application Support/LoxVersions/versions/<Version>/Loxone Config <Version>.app` | `C:\Program Files (x86)\Loxone\LoxoneConfig<Version>` (wie das Loxone-Setup selbst) |
| **Erkennt außerdem** | `/Applications`, `~/Applications` | alles unter `…\Loxone\`, auch umbenannte Ordner wie `LoxoneConfig17.3.11.10(Release)` |
| **App-Daten** | `~/Library/Application Support/LoxVersions/` | `%LOCALAPPDATA%\LoxVersions\` |
| **Entfernen** | in den Papierkorb | über den Uninstaller der Version (fragt nach Adminrechten) |

Das Level steht bewusst nicht im Ordnernamen – so muss bei einem Aufstieg nichts umbenannt werden.

</details>

<details>
<summary><b>Bekannte Grenzen</b></summary>

- **Mac:** Alle Config-Versionen teilen sich `~/Library/Application Support/Loxone Config`.
- **Windows:** Das Loxone-Setup führt nur einen Eintrag „Loxone Config“ in der App-Liste von Windows; er verschwindet, wenn eine Version deinstalliert wird. Die übrigen Versionen bleiben davon unberührt.
- Der Feed enthält nur die aktuelle Version pro Level. Ältere Versionen, die die App nie im Feed gesehen hat, erscheinen als „unbekannt“.

</details>

<details>
<summary><b>Selbst bauen</b></summary>

```bash
./build.sh             # macOS → build/LoxVersions.app
./make-dmg.sh          # macOS → build/LoxVersions-<Version>.dmg
./windows/build.sh     # Windows (auch auf dem Mac) → build/windows/
```

Benötigt Xcode bzw. die Swift-Toolchain und das .NET-SDK 10+. Lokal signiert `make-dmg.sh` mit dem ersten „Developer ID Application“-Zertifikat im Schlüsselbund und notarisiert, wenn ein `notarytool`-Profil „LoxVersions“ existiert.

</details>

<details>
<summary><b>Release veröffentlichen</b></summary>

Ein Release entsteht komplett in GitHub Actions – signiert, notarisiert, für Mac und Windows:

1. **Actions → Release → Run workflow**, Version eingeben (z. B. `1.2.0`) – oder `git tag v1.2.0 && git push origin v1.2.0`
2. Nach ca. 10 Minuten steht das Release mit DMG, beiden exe und `SHA256SUMS.txt` bereit.
3. Die installierten Apps zeigen den Hinweis auf die neue Version.

Einmalig nötige Repository-Secrets: `MACOS_CERT_P12`, `MACOS_CERT_PASSWORD`, `NOTARY_APPLE_ID`, `NOTARY_PASSWORD` (Details im Kopf von [`release.yml`](.github/workflows/release.yml)).

</details>

---

<sub>Inoffizielles Werkzeug, nicht mit der Loxone Electronics GmbH verbunden. Das Repo enthält keine Loxone-Software – die App lädt die offiziellen Dateien direkt von Loxone. · Lizenz: [MIT](LICENSE)</sub>
