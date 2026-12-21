# Product

<!-- impeccable:product-schema 1 -->

## Platform

web (product page); the product itself is a native macOS menu-bar app (SwiftUI) and a Windows tray app (WinForms).

## Stack

delegated: static HTML/CSS (no build step), served by GitHub Pages from `docs/`. Chosen because the repo has no web tooling and the page must stay maintainable by one person.

## Users

Mixed professional audience, both confirmed:
- Loxone partners / installers who must open customer projects in the Config version that matches the Miniserver, often several versions in one day.
- Testers and developers who download new Test and Beta builds of Loxone Config almost daily and need them next to the Release.

They arrive from a link someone sent them, decide in seconds whether it solves their version juggling, and download.

## Product Purpose

LoxVersions installs several Loxone Config versions side by side, each in its own folder, and starts any of them with one click from the menu bar (Mac) or tray (Windows). Success: a visitor understands "many Config versions, side by side, one click" and downloads the right build for their OS.

## Positioning

Reads Loxone's public update feed (`update.loxone.com/updatecheck.xml`) and knows which version is currently Release, Beta or Test; remembers the channel each version was downloaded from and marks it when it gets promoted (`↑ aus Test`). No other tool does this for Loxone Config.

## Operating Context

- Mac: lives in the menu bar; Windows: lives in the system tray, popup above the taskbar.
- Downloads are verified (size + CRC32 from the feed; Loxone code signature).
- Self-update from GitHub Releases with one click on both platforms.
- Stable download links: `https://github.com/lucienkerl/LoxVersions/releases/latest/download/LoxVersions.dmg`, `…/LoxVersions-win-x64.exe`, `…/LoxVersions-win-arm64.exe`.

## Capabilities and Constraints

- Channels are exactly Release, Beta, Test. Versions never in the feed show as "unbekannt".
- Row click starts or downloads a version; parallel instances; running indicator (green dot).
- Cleanup: old Test/Beta versions (newest per channel stays) and unknown versions.
- Requirements: macOS 14+ Apple Silicon, signed and notarized; Windows 10/11 x64 and ARM64, unsigned (SmartScreen hint), installs per user to `%LOCALAPPDATA%\Programs\LoxVersions`.
- Free, open source, MIT license. Repo: https://github.com/lucienkerl/LoxVersions
- Page languages: German and English (switch).

## Brand Commitments

- Unofficial project, not by Loxone: say so in one discreet footer line. Never use Loxone's logo or imply endorsement.
- Own icon: stacked rounded cards, front card with a three-quarter-open rounded-square ring; green `#8FFF78` on near-black `#141414` (`docs/icon.png`, `tools/make-icons.swift`).
- Voice: short, factual, German first; app UI strings are German.

## Evidence on Hand

- Real app screenshots and mockups in `docs/` (Mac light/dark, Windows popup, update banner); further states will be rendered with clearly mocked data.
- No user counts, testimonials, press or ratings exist: never invent them.

## Product Principles

1. Show the app at work instead of describing it.
2. Download in one click, right OS first.
3. Honest about being unofficial and about what is unsigned.
4. Facts from the feed, never guesses.
