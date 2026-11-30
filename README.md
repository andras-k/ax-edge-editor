# AX Edge Editor

Desktopová aplikace (C#, .NET 10, Avalonia) pro správu knihovny a úpravu programů v AX Edge.
Primárně Windows; Avalonia nechává otevřenou cestu na macOS.

## Struktura

- `src/AxEdgeEditor.App` – UI (Avalonia, MVVM přes CommunityToolkit.Mvvm)
- `src/AxEdgeEditor.Core` – doménová logika: protokol, model programu (`ProgramData`), knihovna, zálohy, virtuální AX-Edge (bez závislosti na UI)
- `src/AxEdgeEditor.Midi` – USB MIDI přes DryWetMIDI
- `tools/AxEdgeEditor.Screenshots` – headless vykreslení obrazovek do PNG
- `tests/AxEdgeEditor.Core.Tests` – xUnit testy pro Core
- `tools/AxEdgeEditor.Probe` – konzolový prototyp komunikace s AX-Edge (jen čtení)
- `docs/` – Roland AX-Edge MIDI Implementation (PDF + textová verze)

## Probe (jen čtení)

Vše odchozí jde přes `ReadOnlyTransport`, který pustí pouze Identity Request a RQ1 (žádost o data).
Zápis (DT1), Program Change ani jiné zprávy odejít nemůžou.

```bash
dotnet run --project tools/AxEdgeEditor.Probe -- ports
dotnet run --project tools/AxEdgeEditor.Probe -- identity
dotnet run --project tools/AxEdgeEditor.Probe -- current
dotnet run --project tools/AxEdgeEditor.Probe -- programs 1 10
dotnet run --project tools/AxEdgeEditor.Probe -- tones 1 10
dotnet run --project tools/AxEdgeEditor.Probe -- read "10 00 00 00" 37
dotnet run --project tools/AxEdgeEditor.Probe -- dump
dotnet run --project tools/AxEdgeEditor.Probe -- check 1 1
dotnet run --project tools/AxEdgeEditor.Probe -- backup
```

`backup` uloží do `backups/AX-Edge <datum>/`:
- `system.syx` – systémová nastavení
- `programs/P001 <jméno>.syx` – všech 25 bloků programu (Common, Tone 1–5, EQ, MFX, Zones, IFX, Chorus, Reverb, Arpeggio, Vocoder)
- `tones/T0001 <jméno>.syx` – všech 33 bloků zvuku (Common, MFX, PMT, 4× Partial, obálky, LFO, EQ, Synth)
- `manifest.json` – jména, kategorie, které zvuky program používá, chyby

Každý blok je jedna DT1 zpráva se svou adresou, takže `.syx` přečte i jiný SysEx nástroj.

## Odchylky od PDF (ověřeno na nástroji)

- Model ID je `00 00 00 52` (PDF jednou uvádí `00 00 77`).
- Program MFX (04) je na `00 36 00`, ne `00 37 00`.
- Partial Pitch Env má velikost `2D` a Filter Env `2C` (text PDF je má prohozené).
- Identity Reply vrací device ID `7F`; skutečné device ID je `10`.

## Spuštění

```bash
dotnet run --project src/AxEdgeEditor.App
```

**Připojení** se vybírá v horní liště (tlačítko se stavem připojení → menu *Připojení*):
- **USB** – AX-Edge připojený kabelem,
- **Bluetooth** – zapni Bluetooth na AX-Edge a dej *Hledat znovu*. Ve Windows ho **ručně nepáruj**: AX-Edge spustí MIDI jen na spojení, na kterém se spároval, a Windows po vlastním párování nečinné spojení za ~3 s zavře („MIDI Offline“). Editor proto při připojení odebere staré párování, připojí se, spáruje **na tom samém spojení** a hned se přihlásí k MIDI (vlastní BLE-MIDI přes GATT, ne Windows MIDI ovladač). Připravené za ~6 s, celý program se načte za ~2,3 s,
- **Virtuální AX-Edge** – offline nad nejnovější zálohou ve `backups/` (nebo `AXEDGE_BACKUP`, případně první argument). Zápisy jdou jen do paměti, soubory zálohy se nikdy nemění.

Skutečný nástroj je zatím **jen pro čtení** (zápis vypnutý, dokud ho neověříme). Při startu má připojený AX-Edge přednost; poslední volba (USB/Bluetooth/virtuální) se pamatuje v `%APPDATA%\AxEdgeEditor\settings.json`.

Probe umí totéž z příkazové řádky: `devices` vypíše zařízení, `--device <jméno>` / `--bt` vybere, přes co komunikovat.

Hotové obrazovky: **Program → Party a zóny** (karty partů, klaviatura se zónami a velocity – tažení myší, inspektor partu), **Program → Ovladače** (funkce ovladačů, matice ovladač × part), **Program → Efekty** (signálová cesta part → MFX → DRY/IFX, editor MFX 1–4, IFX, Chorus, Reverb), **Program → EQ** (3pásmový EQ každého partu s křivkou), **Knihovna** (programy s použitými zvuky, zvuky s „použito v“, filtry nepoužité / duplicity / prázdné). Arpeggio, Vocoder, Zálohy a Systém zatím chybí.

Názvy typů efektů a jejich parametrů MIDI Implementation neobsahuje. Jsou v `docs/effects.json`, vytaženém z Roland AX-Edge Parameter Guide (`docs/AX-Edge_ParameterGuide_eng03_W.pdf`, MFX/IFX s. 40–77, Chorus s. 32–33, Reverb s. 34–35); aplikace ho má zkopírovaný vedle sebe. U 1091 z 1195 parametrů obsahuje i formát hodnoty (seznamy, noty 1/64T…2/1, dB, %, Hz, pan, balance); 326 z nich je ověřeno proti reálným datům z nástroje. Generují ho skripty v `tools/catalog/` (pdfplumber):

```bash
python tools/catalog/extract_values.py docs/AX-Edge_ParameterGuide_eng03_W.pdf 41 77 "^(\d\d) (.+)$" <scratch>/mfx_vals.json
python tools/catalog/build_catalog.py <scratch> "backups/<záloha>" docs/effects.json
```

Formát (zjednodušeně):

```json
{ "mfx": { "1": { "name": "Equalizer", "parameters": ["Low Freq", "Low Gain"] } },
  "chorus": { "1": { "name": "Chorus" } }, "reverb": { "1": { "name": "Room" } } }
```

Screenshoty bez otevírání okna (headless, virtuální nástroj):

```bash
dotnet run --project tools/AxEdgeEditor.Screenshots -- screenshots
```

```bash
dotnet test
```
