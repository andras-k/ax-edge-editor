# Formát `.svz` (export zvuků ze Zenology)

Rozluštěno 2026-12-02 na vzorku `windofchange.svz` (2 zvuky) porovnáním s User Tone 67 a 68 přečtenými
z nástroje (RQ1, nic se nezapisovalo), potom ověřeno na bance `Šrouby.bin` proti User Tone 47–49 a nakonec na 30 zvucích z bank Zenology.
Mapa parametrů je v kódu: `src/AxEdgeEditor.Core/Files/ZenCoreToneMap.json`, čte ji `ZenologyToneCodec`.

## Kontejner

Všechna čísla jsou little-endian.

| Offset | Obsah |
|---|---|
| 0x00 | `SVZa` + 2 B verze (`03 03` u exportu zvuků, `01 00` u bank `.bin`) + `RC001` + `01 00 00 00 00` |
| 0x10 | tabulka bloků po 16 B: značka (4 B, např. `PATa`), typ `ZCOR`, offset (u32), délka (u32) |

Bloky v exportu zvuků:

- **`DIF`** (52 B): hlavička, význam zatím neznámý (`01 00 00 00`, `20 00 00 00`, `14 00 00 00`, …).
- **`PAT`**: zvuky. Hlavička 16 B: počet (u32), velikost záznamu (u32, 0x660 = 1632), 0x18, 0.
  Záznam = 8 B (hash/kontrolní součet?) + 1624 B parametrů.
- **`MDL`**: ke každému zvuku 2048 B (hlavička 16 B, záznam 0x800). Začíná také 8 B + jménem a zvukem;
  pravděpodobně data Model Expansion. Zatím nerozluštěno – je potřeba zjistit, jestli ho AX-Edge vůbec čte.

## Banka Zenology (`.bin`)

Uživatelské banky (`~/Library/Application Support/Roland Cloud/ZENOLOGY/*.bin`, export knihovny) mají hlavičku
`SVZa 01 00 RC001` a jediný blok `EXT`. V něm je 0x40 B hlavičky (mimo jiné `RC001` a velikost po rozbalení, u32 na
+0x28) a od `78 9C` data komprimovaná zlibem. Po rozbalení:

| Offset | Obsah |
|---|---|
| 0x00 | `SVDx`, velikost hlavičky (0x20), velikost slotu (0x5A80), počet slotů (0x80 = 128) |
| 0x20 + n × 0x5A80 | slot: 16 B hlavička, od +0x10 stejný 1624B záznam zvuku jako v `.svz` |

Prázdné sloty se jmenují `INITIAL TONE`. Zbytek slotu je kromě malého bloku na +0x5798 prázdný (nejspíš místo pro
jiné typy enginu). Ověřeno na `Šrouby.bin` proti User Tone 47–49.

## Záznam zvuku (1624 B)

Pořadí je stejné jako bloky MIDI (Tone Common, MFX, PMT, Partial 1–4, Pitch/Filter/Amp Env 1–4, LFO 1–4,
EQ 1–4, Synth Common, Synth PMT, Synth Partial 1–4). Rozdíly proti MIDI:

- hodnota se ukládá jako číslo (1, 2 nebo 4 B), ne po nibblech: MIDI `03 0C` → `3C`;
- znaménkové parametry bez posunu: MIDI 64 (Pan, Coarse Tune …), 128 (Velocity Sens …), 1024 (EQ Gain,
  Pitch Env Level …), 32768 (MFX parametry) → v souboru 0, se znaménkem;
- mezi poli jsou nulové mezery (zarovnání a rezervy), takže offsety nejdou spočítat z MIDI tabulky;
- Partial Pitch Env má v MIDI nezdokumentovaný 45. bajt (+0x2C, hodnota 1), v souboru je to také pole.

| Skupina | Offset v záznamu (od jména) |
|---|---|
| Tone Common | 0x000 |
| MFX | 0x040 |
| PMT + Partial 1–4 | 0x094 |
| Pitch Env 1–4 | 0x2B8 (po 0x18) |
| Filter Env 1–4 | 0x318 (po 0x18) |
| Amp Env 1–4 | 0x378 (po 0x10) |
| LFO 1–4 | 0x3B8 (po 0x68) |
| EQ 1–4 | 0x558 (po 0x10) |
| Synth Common, PMT, Partial 1–4 | 0x598 |

## Jistota mapy

Mapa je odvozená z 30 párů: zvuky z exportů a bank Zenology spárované podle jména se stejnými User Tones přečtenými
z nástroje (páry, které se liší i v jistých polích, byly vyřazeny – zvuk se po exportu ještě upravoval). Všech 30
se převede bajt po bajtu shodně, všech 1171 parametrů z MIDI Implementation má v záznamu místo a nezbyl žádný
nevysvětlený nenulový bajt.

- `confirmed: true` (926): poloha doložená daty – aspoň jeden vzorek má jinou hodnotu než střed, nebo totéž pole
  v jiné kopii bloku (Partial 1–4, obálky, LFO, EQ mají ve všech čtyřech kopiích stejné rozložení).
- `confirmed: false` (245): parametry, které žádný vzorek nepoužívá (např. MFX parametry 23–32, Damper Free,
  Wave Tempo Sync, rezervy). Umístěné podle pořadí a přirozené šířky; přesná pozice není ověřená.

Hodnoty mimo rozsah z MIDI Implementation čtečka odmítne. Tak se našly a opravily chyby dřívější verze mapy (EQ 3,
PCM-Sync Wave, Sens 4), která vycházela jen z 5 párů.

## Zatím nevíme

- 8 B před jménem (hash?) – musí sedět, aby Zenology / AX-Edge soubor přijaly?
- obsah `DIF` a `MDL`;
- jestli AX-Edge `.svz` importuje přímo z flash disku.
