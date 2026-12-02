# Editor tónů – referenční přehled (Zenology ↔ AX-Edge)

Podklad pro editor tónů v AX-Edge Editoru (features.md, kap. 4): co přesně umí editor tónu v Zenology, jak to vypadá,
které parametry AX-Edge k tomu patří a kde leží v MIDI i v souboru Zenology. Cíl: nemuset kvůli návrhu ani
implementaci znovu otevírat Zenology.

Sestaveno 2026-12-02. Kapitoly 4 a 5 jsou vygenerované skriptem z podkladů níže, zbytek je psaný ručně.

## 1. Zdroje (lokálně, necommitovat)

Nic z toho není v repozitáři (Roland, autorská práva). Když bude potřeba něco dohledat:

| Co | Kde | Obsah |
|---|---|---|
| Popis obrazovek Zenology | `/Library/Audio/Plug-Ins/Components/ZENOLOGY.component/Contents/Resources/Script/` | XML, ze kterých Zenology staví UI. `ScriptZeTnN.xml` = VISUAL EDIT tónu, `ScriptZeTnPS.xml` = PRO EDIT tónu (generovaný z `TonePro.inc`), `ScriptZe.xml` = BASIC, `ScriptMfx.xml` / `ScriptMfxCtrl.xml` = MFX a jeho CTRL, `ScriptResource.xml` = tabulky textů hodnot (`stringTable`). Každý ovládací prvek má `valueRef` = interní jméno parametru (`fm.tt.pt[0].CUTOFF` …). |
| Manuál Zenology | `…/ZENOLOGY.component/Contents/Resources/Manual/ZENOLOGY_Manual_E.pdf` | Popis každého parametru PRO EDIT a obrazovek. Tón: str. 4–12 (VISUAL/PRO, KEYBOARD a MATRIX CONTROL str. 5, COMMON 7, OSC 8, LFO a STEP LFO 9, PITCH 10, FILTER 11, AMP/EQ/OUTPUT 12), MFX panel 27, seznam MFX od 52. |
| MIDI Implementation | `~/Downloads/AX-Edge_MIDI_Imple_eng02_W.pdf` | Adresy a rozsahy (33 bloků tónu, Temporary Tone 01 01 00 00 …). |
| Parameter Guide | `~/Downloads/AX-Edge_ParameterGuide_eng03_W.pdf` | U tónu jen obecný popis („editovatelné jen v AX-Edge Editoru“); MFX typy a jejich parametry (už převzato do `docs/effects.json`). |
| Mapa záznamu | `src/AxEdgeEditor.Core/Files/ZenCoreToneMap.json` | MIDI parametr ↔ offset v 1624B záznamu Zenology, rozsah, střed, `confirmed`. Formát viz `docs/zenology-svz.md`. |

Interní skupiny jmen Zenology: `pc` Tone Common, `sc` Synth Common, `pm` PMT (Partial Mix Table), `sm` Synth PMT
(struktury), `pt[n]` Tone Partial, `sp[n]` Synth Partial, `pp[n]` Pitch Env, `pf[n]` Filter Env, `pa[n]` Amp Env,
`pl[n].LFO[0|1]` Partial LFO 1/2, `pq[n]` Partial EQ, `mc` / `ms` MFX, `rv` reverb tónu, `fp` knoby obrazovky BASIC.

## 2. Obrazovky Zenology (ZEN-Core tón)

Hlavní okno má režimy **BASIC** (kompaktní), **EDIT** (jen edice Pro; uvnitř **VISUAL EDIT** a **PRO EDIT**),
**FX** (MFX a REVERB) a **BROWSE** (knihovna). Velikost okna EDIT je 1460 × 1188 px.

- **BASIC**: tlačítka MONO, UNISON, LEGATO, PORTAMENTO a knoby CUTOFF, RESO, ATTACK, RELEASE, VIBRATO (`fm.tt.fp.*`).
  Tyto knoby jsou ofsety Zenology, v tónu AX-Edge nemají vlastní parametr (na AX-Edge odpovídají spíš „Modify“
  v programu). Pro editor tónu je nepotřebujeme.
- **FX**: MFX (typ, přepínač, parametry podle typu, CTRL 1–4) a REVERB tónu. Reverb tónu (`rv.SV_*`) v tónu AX-Edge
  není – AX-Edge má jen Reverb Send partialu/MFX a systémový reverb.
- **Modely** (JUPITER-8, JUNO-106, JX-8P, SH-101, JD-800) mají vlastní obrazovky a vlastní formát; AX-Edge je
  nepoužívá, týká se nás jen ZEN-Core tón.

## 3. VISUAL EDIT (podle `ScriptZeTnN.xml` a manuálu str. 5–12)

Rozložení okna EDIT ve VISUAL EDIT:

1. **Horní lišta** (vždy vidět), posuvníky: Portamento Time, Analog Feel, Tone Coarse Tune, Tone Fine Tune,
   Unison Detune, Unison Size, Pan, Octave Shift; vpravo čtyři přepínače **ADSR** pro partialy 1–4
   (Synth Partial ADSREnv Switch – zjednodušená obálka).
2. **Pravý horní panel** s přepínačem **STRUCTURE / ROUTING / OUTPUT**:
   - **STRUCTURE**: graf – blokové schéma 4 partialů (OSC → FILTER → AMP s PITCH/LFO/EQ) se dvěma výběry
     struktur 1-2 a 3-4 (OFF, SYNC, RING, XMOD, XMOD2), vypínači PARTIAL 1–4 a malými sloupci úrovní. Kliknutím na
     modul ve schématu se vybere, co ukazuje velká plocha dole (rámeček = „Visual Edit Navigation“). Tlačítko
     **RANGE/CTRL** otevře stránku rozsahů a matrix control.
   - **ROUTING**: pro každý partial vypínač, knob Level, Reverb Send, přepínač Output Assign (DRY/MFX); pak MFX
     (vypínač, typ, výstupní úroveň), Tone Level, MFX Reverb Send, reverb tónu.
   - **OUTPUT**: osciloskop skutečného výstupního zvuku (vertikální/horizontální zoom). Z dat tónu ho nenakreslíme.
3. **Velká plocha** (1410 × 700) – 2 × 2 panely. Buď stejný modul pro všechny 4 partialy (8 stránek: PITCH, OSC,
   LFO1, LFO2, FILTER, FILTER ENV, AMP, EQ), nebo 3 stránky na jeden partial (OSC + PITCH + LFO1 + LFO2;
   LFO1 + LFO2 + FILTER + FILTER ENV; FILTER + FILTER ENV + AMP + EQ), nebo RANGE/CTRL. Celkem 21 stránek
   (`vm.vs.tnEdDisp` 0–20). Pod schématem jsou čtyři tlačítka [L] pro rychlé zapnutí/vypnutí partialů.

Panely (každý 698 × 332 px: graf nahoře, pod ním dva řádky posuvníků):

| Panel | Graf | Ovládání pod grafem |
|---|---|---|
| **OSC** | výběr typu ikonami PCM / VA / PCM SYNC / SUPER SAW / NOISE; obsah podle typu (níže) | Gain (−18…+12 dB) |
| OSC – PCM | jméno banky (Wave Group), jméno vlny L a R s tlačítky −/+, tlačítka SET STEREO / SET MONO | – |
| OSC – VA | ikony 9 tvarů (SAW, SQR, TRI, SIN, RAMP, JUNO, TRI2, TRI3, SIN2); **graf tvaru vlny** (bere v úvahu Fat, Pulse Width, Invert) | INVERT, Pulse Width, PWM Depth, Fat |
| OSC – PCM SYNC | seznam 48 vln ikonami (White Nz … JX-8P Pulse, viz kap. 7) | – |
| OSC – SUPER SAW | **graf** rozladěných pil | SuperSAW Detune |
| OSC – NOISE | jen popisek | – |
| **PITCH** | **graf pitch obálky** T1–T4, L0–L4, tažitelné body | Coarse Tune, Fine Tune, Random Pitch Depth; Pitch Env Depth, LFO1 Pitch Depth, LFO2 Pitch Depth |
| **FILTER** | 11 tlačítek typu: LPF, BPF, HPF, PKG, LPF2, LPF3 (TVF) a VCF1, JP, MG, P5 (VCF Type 1–4), OFF; **křivka filtru** (cutoff, rezonance, typ, sklon, HPF) | Cutoff, Resonance; Cutoff Velocity Sens, Cutoff Keyfollow; u TVF sklon −12/−24, u VCF sklon −12/−18/−24 a HPF Cutoff |
| **FILTER ENV** | **graf filter obálky** T1–T4, L0–L4 | Depth, Filter Env Time Keyfollow, LFO1 Filter Depth; Filter Env Velocity Sens, LFO2 Filter Depth |
| **AMP** | **graf amp obálky** T1–T4, L1–L3 (začíná a končí na 0) | Level, Pan, Level Velocity Sens; LFO1 Amp Depth, LFO2 Amp Depth |
| **LFO 1 / LFO 2** | ikony 11 tvarů; **graf LFO** (tvar, rate, delay, fade, offset, sync) | TEMPO SYNC, KEY TRIGGER; Rate (číslo, nebo nota při Tempo Sync); Delay, Fade, Offset |
| LFO – STEP (tvar STEP) | **step editor**: horní lišta = délka (1–16), 16 sloupců tažením nahoru/dolů (−72…+72), kliknutím na číslo kroku výběr křivky kroku (0–36, ikonami) | stejné jako LFO |
| **EQ** | **křivka 3pásmového EQ** (gain a frekvence low/mid/high, mid Q), vypínač EQ | Mid Q |
| **RANGE/CTRL** | **graf rozsahů** – key range a velocity range všech 4 partialů s fade; P1–P4 vybírá partial | matrix control CTRL 1–4: Source, Destination 1–4, Sens 1–4 |

Grafy, které Zenology má a my je potřebujeme nakreslit: VA tvar vlny, SuperSAW, pitch obálka, filter obálka, amp
obálka (3 varianty bodů), křivka filtru, LFO, step LFO, EQ, schéma struktury, rozsahy key/velocity. Osciloskop
(OUTPUT) a jména PCM vln (kap. 8) z dat tónu nepůjdou.

Co ve VISUAL EDIT není a je jen v PRO EDIT: např. Bias, Pan Keyfollow, Random/Alternate Pan, Stereo Width/Detune,
velocity křivky, T1/T4 velocity sens obálek, rozšířené LFO (Rate Detune, Delay KF, Fade Mode, Phase Position, Pan
Depth), FXM, Delay Mode, ring/xmod úrovně, Control (Env Mode, Damper, Receive …). Úplný seznam je kap. 4.



## 4. PRO EDIT – všechny parametry v pořadí Zenology

Generováno z `ScriptZeTnPS.xml` + MIDI Implementation + `ZenCoreToneMap.json`. Sloupec *MIDI* je blok a offset (u partialů blok Partial 1, ostatní partialy mají stejné offsety ve svém bloku; LFO 2 = LFO 1 + 79). *Záznam* je offset v 1624B záznamu Zenology (pro Partial 1 / LFO 1), *Ověřeno* je `confirmed` z mapy.


### COMMON

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| CATEGORY | category | Category | Tone Common +16 | 0 - 49 | 0x010 | ano |
| LEVEL | barSlider | Level | Tone Common +21 | 0 - 127 | 0x014 | ano |
| PAN | barSlider | Pan | Tone Common +22 | L64 - 63R | 0x015 | ano |
| PRIORITY | latchButton | Priority | Tone Common +23 | LAST, LOUDEST | 0x018 | ano |
| COARSE TUNE | barSlider | Tone Coarse Tune | Tone Common +24 | -48 - +48 [semitone] | 0x019 | ano |
| FINE TUNE | barSlider | Tone Fine Tune | Tone Common +25 | -50 - +50 [cent] | 0x01A | ano |
| OCTAVE SHIFT | barSlider | Octave Shift | Tone Common +26 | -3 - +3 | 0x01B | ano |
| STRETCH DEPTH | barSlider | Stretch Tune Depth | Tone Common +27 | OFF, 1, 2, 3 | 0x01C | ano |
| ANALOG FEEL | barSlider | Analog Feel | Tone Common +28 | 0 - 127 | 0x01D | ano |
| MONO/POLY | latchButton | Mono/Poly | Tone Common +29 | MONO, POLY | 0x01E | ano |
| UNISON SW | latchButton | Unison Switch | Synth Common +0 | OFF, ON | 0x598 | ano |
| UNISON SIZE | barSlider | Unison Size | Synth Common +1 | 2 - 8 | 0x599 | ano |
| UNISON DETUNE | barSlider | Unison Detune | Synth Common +2 | 0 - 100 | 0x59A | ano |
| LEGATO SW | latchButton | Legato Switch | Tone Common +30 | OFF, ON | 0x01F | ano |
| LEGATO RETRIGGER INTERVAL | combo | Legato Retrigger Interval | Tone Common +31 | 0,1,2,3,4,5,6,7,8,9,10,11,12,OFF | 0x020 | ano |
| PORTAMENTO SW | latchButton | Portamento Switch | Tone Common +32 | OFF, ON | 0x021 | ano |
| PORTAMENTO MODE | latchButton | Portamento Mode | Tone Common +33 | NORMAL, LEGATO | 0x022 | ano |
| PORTAMENTO TYPE | latchButton | Portamento Type | Tone Common +34 | RATE, TIME | 0x023 | ano |
| PORTAMENTO START | latchButton | Portamento Start | Tone Common +35 | PITCH, NOTE | 0x025 | ano |
| PORTAMENTO TIME | barSlider | Portamento Time | Tone Common +36 | 0 - 1023 | 0x026 | ano |
| BEND RANGE UP | barSlider | Bend Range Up | Tone Common +40 | 0 - 48 | 0x028 | ano |
| BEND RANGE DOWN | barSlider | Bend Range Down | Tone Common +41 | 0 - 48 | 0x029 | ano |
| BEND FINE UP | barSlider | Bend Range Fine Up | Synth Common +3 | 0 - 100 | 0x59C | ano |
| BEND FINE DOWN | barSlider | Bend Range Fine Down | Synth Common +4 | 0 - 100 | 0x59D | ano |
| BEND MODE | latchButton | Bend Mode | Tone Common +42 | NORMAL, CATCH+LAST | 0x02A | ano |
| SOFT LEVEL SENS | barSlider | Soft Level Sens | Tone Common +43 | 0 - 100 | 0x02B | ano |
| PARTIAL 1 ADSR SW | latchButton | ADSREnv Switch | Synth Partial 1 +16 | OFF, ON | 0x5DC | ano |
| PARTIAL 2 ADSR SW | latchButton | ADSREnv Switch | Synth Partial 2 +16 | OFF, ON | 0x600 | ano |
| PARTIAL 3 ADSR SW | latchButton | ADSREnv Switch | Synth Partial 3 +16 | OFF, ON | 0x624 | ano |
| PARTIAL 4 ADSR SW | latchButton | ADSREnv Switch | Synth Partial 4 +16 | OFF, ON | 0x648 | ano |
| PARTIAL 1 SW | latchButton | Partial Switch | Tone PMT +2 | OFF, ON | 0x098 | ano |
| PARTIAL 2 SW | latchButton | Partial Switch | Tone PMT +11 | OFF, ON | 0x0A4 | ano |
| PARTIAL 3 SW | latchButton | Partial Switch | Tone PMT +20 | OFF, ON | 0x0B0 | ano |
| PARTIAL 4 SW | latchButton | Partial Switch | Tone PMT +29 | OFF, ON | 0x0BC | ano |

### STRUCTURE

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| STRUCTURE 1-2 | combo | Structure1-2 | Synth PMT +0 | OFF, SYNC, RING, XMOD, XMOD2 | 0x5AC | ano |
| STRUCTURE 3-4 | combo | Structure3-4 | Synth PMT +1 | OFF, SYNC, RING, XMOD, XMOD2 | 0x5AD | ano |
| RING 1-2 LEVEL | barSlider | RING1-2 Level | Synth PMT +2 | 0 - 127 | 0x5B0 | ano |
| RING 3-4 LEVEL | barSlider | RING3-4 Level | Synth PMT +3 | 0 - 127 | 0x5B1 | ano |
| RING OSC 1 LEVEL | barSlider | RING OSC1 Level | Synth PMT +4 | 0 - 127 | 0x5B2 | ano |
| RING OSC 2 LEVEL | barSlider | RING OSC2 Level | Synth PMT +5 | 0 - 127 | 0x5B3 | ano |
| RING OSC 3 LEVEL | barSlider | RING OSC3 Level | Synth PMT +6 | 0 - 127 | 0x5B4 | ano |
| RING OSC 4 LEVEL | barSlider | RING OSC4 Level | Synth PMT +7 | 0 - 127 | 0x5B5 | ano |
| XMOD 1-2 DEPTH | barSlider | CrossMod1-2 Depth | Synth PMT +8 | 0 - 10800 | 0x5B8 | ano |
| XMOD 3-4 DEPTH | barSlider | CrossMod3-4 Depth | Synth PMT +12 | 0 - 10800 | 0x5BA | ano |
| XMOD 2 1-2 DEPTH | barSlider | CrossMod2 1-2 Depth | Synth PMT +21 | 0 - 127 | 0x5C1 | ano |
| XMOD 2 3-4 DEPTH | barSlider | CrossMod2 3-4 Depth | Synth PMT +22 | 0 - 127 | 0x5C2 | ano |
| XMOD OSC 1 LEVEL | barSlider | CrossMod OSC1 Level | Synth PMT +16 | 0 - 127 | 0x5BC | ano |
| XMOD OSC 2 LEVEL | barSlider | CrossMod OSC2 Level | Synth PMT +17 | 0 - 127 | 0x5BD | ano |
| XMOD OSC 3 LEVEL | barSlider | CrossMod OSC3 Level | Synth PMT +18 | 0 - 127 | 0x5BE | ano |
| XMOD OSC 4 LEVEL | barSlider | CrossMod OSC4 Level | Synth PMT +19 | 0 - 127 | 0x5BF | ano |
| PHASE LOCK | latchButton | Partial Phase Lock | Synth PMT +20 | OFF, ON | 0x5C0 | ano |

### KEYBOARD

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| VELOCITY CONTROL | combo | Velocity Control | Tone PMT +0 | OFF, ON, RANDOM, CYCLE | 0x094 | ano |
| PMT LEVEL CURVE | latchButton | PMT Level Curve | Tone PMT +1 | EXP, LINEAR | 0x095 | ano |
| KEY RANGE LOWER | rangeBarSlider | KeyRange Lower | Tone PMT +3 | 0 - 127 | 0x09C | ano |
| KEY RANGE UPPER | rangeBarSlider | KeyRange Upper | Tone PMT +4 | 0 - 127 | 0x09D | ano |
| KEY FADE LOWER | barSlider | KeyFade Lower | Tone PMT +5 | 0 - 127 | 0x09E | ano |
| KEY FADE UPPER | barSlider | KeyFade Upper | Tone PMT +6 | 0 - 127 | 0x09F | ano |
| VEL RANGE LOWER | rangeBarSlider | VeloRange Lower | Tone PMT +7 | 1 - 127 | 0x0A0 | ano |
| VEL RANGE UPPER | rangeBarSlider | VeloRange Upper | Tone PMT +8 | 1 - 127 | 0x0A1 | ano |
| VEL FADE LOWER | barSlider | VeloFade Lower | Tone PMT +9 | 0 - 127 | 0x0A2 | ano |
| VEL FADE UPPER | barSlider | VeloFade Upper | Tone PMT +10 | 0 - 127 | 0x0A3 | ano |

### OSC

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| OSC TYPE | combo | OSC Type | Synth Partial 1 +0 | PCM, VA, PCM-Sync, SuperSAW, Noise | 0x5D0 | ano |
| WAVE BANK | waveBankInfo | Wave Group Type + Wave Group ID | Tone Partial 1 +27 | INT, EXP, SAMP, MSAMP + ID | 0x0DF | ano |
| WAVE L | waveInfo | Wave Number L | Tone Partial 1 +32 | 0 - 16383 | 0x0E2 | ano |
| WAVE R | waveInfo | Wave Number R | Tone Partial 1 +36 | 0 - 16383 | 0x0E4 | ano |
| VA WAVEFORM | combo | VA Waveform | Synth Partial 1 +1 | SAW, SQR, TRI, SIN, RAMP, JUNO, TRI2, TRI3, SIN2 | 0x5D1 | ano |
| VA INVERT SW | latchButton | VA Waveform Invert Switch | Synth Partial 1 +22 | OFF, ON | 0x5E1 | ano |
| PCM SYNC WAVE NAME | combo | PCM-Sync Wave Number | Synth Partial 1 +2 | 0 - 16383 | 0x5D2 | ano |
| GAIN | barSlider | Gain | Tone Partial 1 +40 | -18, -12, -6, 0, +6, +12 [dB] | 0x0E6 | ano |
| PULSE WIDTH | barSlider | Pulse Width | Synth Partial 1 +6 | 0 - 127 | 0x5D4 | ano |
| PWM DEPTH | barSlider | PWM Depth | Synth Partial 1 +7 | -63 - +63 | 0x5D5 | ano |
| SUPER SAW DETUNE | barSlider | SuperSAW Detune | Synth Partial 1 +8 | 0 - 127 | 0x5D6 | ano |
| CLICK TYPE | combo | Click Type | Synth Partial 1 +9 | SOFT, HARD, NATURAL, OFF | 0x5D7 | ano |
| FAT | barSlider | Fat | Synth Partial 1 +17 | 0 - 127 | 0x5DD | ano |
| OSC ATTENUATOR | barSlider | OSC Attenuator | Synth Partial 1 +19 | 0 - 255 | 0x5DF | ano |
| FXM SW | latchButton | FXM Switch | Tone Partial 1 +41 | OFF, ON | 0x0E7 | ano |
| FXM COLOR | barSlider | FXM Color | Tone Partial 1 +42 | 1 - 4 | 0x0E8 | ano |
| FXM DEPTH | barSlider | FXM Depth | Tone Partial 1 +43 | 0 - 16 | 0x0E9 | ano |
| DELAY MODE | combo | Delay Mode | Tone Partial 1 +13 | NORMAL, HOLD, KEYOFF-NORMAL, KEYOFF_DECAY | 0x0D3 | ano |
| DELAY TIME SYNC | latchButton | DelayTime Sync | Tone Partial 1 +14 | OFF, ON | 0x0D4 | ano |
| DELAY TIME (NOTE) | barSlider | DelayTime | Tone Partial 1 +15 | 0–21: 1/64T, 1/64, 1/32T … (texty v kap. 7) | 0x0D5 | ano |
| DELAY TIME | barSlider | DelayTime | Tone Partial 1 +16 | 0 - 1023 | 0x0D6 | ano |
| WAVE TEMPO SYNC | latchButton | Wave Tempo Sync | Tone Partial 1 +127 | OFF,ON | 0x138 | ano |

### PITCH

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| COARSE TUNE | barSlider | Coarse Tune | Tone Partial 1 +1 | -48 - 48 | 0x0CA | ano |
| FINE TUNE | barSlider | Fine Tune | Tone Partial 1 +2 | -50 - 50 [cent] | 0x0CB | ano |
| RANDOM DEPTH | barSlider | Random Pitch Depth | Tone Partial 1 +3 | 0 - 1200 [cent] | 0x0CC | ano |
| PITCH KEYFOLLOW | barSlider | Pitch Keyfollow | Tone Partial 1 +44 | -200 - +200 | 0x0EA | ano |
| VIBRATO PITCH SENS | barSlider | Vibrato Pitch Sens | Tone Partial 1 +80 | -100 - +100 | 0x101 | ano |
| STEREO DETUNE | barSlider | Stereo Detune | Tone Partial 1 +124 | -50 - +50 [cent] | 0x136 | ano |

### PITCH ENV

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| DEPTH | barSlider | Pitch Env Depth | Partial Pitch Env 1 +0 | -100 - +100 | 0x2B8 | ano |
| VELOCITY SENS | barSlider | Pitch Env Velocity Sens | Partial Pitch Env 1 +2 | -100 - +100 | 0x2B9 | ano |
| T1 VELOCITY SENS | barSlider | Pitch Env T1 Velocity Sens | Partial Pitch Env 1 +4 | -100 - +100 | 0x2BA | ano |
| T4 VELOCITY SENS | barSlider | Pitch Env T4 Velocity Sens | Partial Pitch Env 1 +6 | -100 - +100 | 0x2BB | ano |
| TIME KEYFOLLOW | barSlider | Pitch Env Time Keyfollow | Tone Partial 1 +74 | -100 - +100 | 0x0FE | ano |
| VELOCITY CURVE | barSlider | Pitch Env Velocity Curve | Partial Pitch Env 1 +44 | FIXED, 1 - 7 | 0x2CE | ano |
| LFO TRIGGER SW | latchButton | PENV LFO Trigger Switch | Synth Partial 1 +24 | OFF, ON | 0x5E3 | ano |
| T1/ATTACK | barSlider | Pitch Env Time1 | Partial Pitch Env 1 +8 | 0 - 1023 | 0x2BC | ano |
| T2 | barSlider | Pitch Env Time2 | Partial Pitch Env 1 +12 | 0 - 1023 | 0x2BE | ano |
| T3/DECAY | barSlider | Pitch Env Time3 | Partial Pitch Env 1 +16 | 0 - 1023 | 0x2C0 | ano |
| T4/RELEASE | barSlider | Pitch Env Time4 | Partial Pitch Env 1 +20 | 0 - 1023 | 0x2C2 | ano |
| L0 | barSlider | Pitch Env Level0 | Partial Pitch Env 1 +24 | -511 - +511 | 0x2C4 | ano |
| L1 | barSlider | Pitch Env Level1 | Partial Pitch Env 1 +28 | -511 - +511 | 0x2C6 | ano |
| L2 | barSlider | Pitch Env Level2 | Partial Pitch Env 1 +32 | -511 - +511 | 0x2C8 | ano |
| L3/SUSTAIN | barSlider | Pitch Env Level3 | Partial Pitch Env 1 +36 | -511 - +511 | 0x2CA | ano |
| L4 | barSlider | Pitch Env Level4 | Partial Pitch Env 1 +40 | -511 - +511 | 0x2CC | ano |

### FILTER

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| FILTER TYPE | latchButton | Filter Type | Synth Partial 1 +14 | TVF, VCF | 0x5DA | ano |
| TVF FILTER TYPE | combo | TVF Filter Type | Tone Partial 1 +49 | OFF, LPF, BPF, HPF, PKG, LPF2, LPF3 | 0x0ED | ano |
| VCF TYPE | combo | VCF Type | Synth Partial 1 +18 | 1, 2, 3, 4 | 0x5DE | ano |
| FILTER SLOPE | combo | Filter Slope | Synth Partial 1 +15 | -12, -18, -24 [dB/Oct] | 0x5DB | ano |
| HPF CUTOFF | barSlider | HPF Cutoff | Synth Partial 1 +10 | 0 - 1023 | 0x5D8 | ano |
| CUTOFF | barSlider | TVF Cutoff Frequency | Tone Partial 1 +50 | 0 - 1023 | 0x0F0 | ano |
| CUTOFF KEYFOLLOW | barSlider | TVF Cutoff Keyfollow | Tone Partial 1 +54 | -200 - +200 | 0x0F2 | ano |
| CUTOFF VEL CURVE | barSlider | TVF Cutoff Velocity Curve | Tone Partial 1 +58 | 0 - 7 | 0x0F4 | ano |
| CUTOFF VEL SENS | barSlider | TVF Cutoff Velocity Sens | Tone Partial 1 +59 | -100 - +100 | 0x0F5 | ano |
| KF BASE POINT | barSlider | Cutoff Keyfollow Base Point | Synth Partial 1 +21 | 0 - 127 | 0x5E0 | ano |
| RESONANCE | barSlider | TVF Resonance | Tone Partial 1 +61 | 0 - 1023 | 0x0F6 | ano |
| RESONANCE VEL SENS | barSlider | TVF Resonance Velocity Sens | Tone Partial 1 +65 | -100 - +100 | 0x0F8 | ano |
| VIB CUTOFF SENS | barSlider | Vibrato Cutoff Sens | Tone Partial 1 +82 | -100 - +100 | 0x102 | ano |

### FILTER ENV

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| DEPTH | barSlider | TVF Env Depth | Partial Filter Env 1 +0 | -63 - +63 | 0x318 | ano |
| FINE DEPTH | barSlider | TVF Env Fine Depth | Synth Partial 1 +23 | -63 - +63 | 0x5E2 | ano |
| VELOCITY CURVE | barSlider | TVF Env Velocity Curve | Partial Filter Env 1 +1 | 0 - 7 | 0x319 | ano |
| VELOCITY SENS | barSlider | TVF Env Velocity Sens | Partial Filter Env 1 +2 | -100 - +100 | 0x31A | ano |
| T1 VELOCITY SENS | barSlider | TVF Env T1 Velocity Sens | Partial Filter Env 1 +4 | -100 - +100 | 0x31B | ano |
| T4 VELOCITY SENS | barSlider | TVF Env T4 Velocity Sens | Partial Filter Env 1 +6 | -100 - +100 | 0x31C | ano |
| TIME KEYFOLLOW | barSlider | TVF Env Time Keyfollow | Tone Partial 1 +76 | -100 - +100 | 0x0FF | ano |
| LFO TRIGGER SW | latchButton | FENV LFO Trigger Switch | Synth Partial 1 +25 | OFF, ON | 0x5E4 | ano |
| T1/ATTACK | barSlider | TVF Env Time1 | Partial Filter Env 1 +8 | 0 - 1023 | 0x31E | ano |
| T2 | barSlider | TVF Env Time2 | Partial Filter Env 1 +12 | 0 - 1023 | 0x320 | ano |
| T3/DECAY | barSlider | TVF Env Time3 | Partial Filter Env 1 +16 | 0 - 1023 | 0x322 | ano |
| T4/RELEASE | barSlider | TVF Env Time4 | Partial Filter Env 1 +20 | 0 - 1023 | 0x324 | ano |
| L0 | barSlider | TVF Env Level0 | Partial Filter Env 1 +24 | 0 - 1023 | 0x326 | ano |
| L1 | barSlider | TVF Env Level1 | Partial Filter Env 1 +28 | 0 - 1023 | 0x328 | ano |
| L2 | barSlider | TVF Env Level2 | Partial Filter Env 1 +32 | 0 - 1023 | 0x32A | ano |
| L3/SUSTAIN | barSlider | TVF Env Level3 | Partial Filter Env 1 +36 | 0 - 1023 | 0x32C | ano |
| L4 | barSlider | TVF Env Level4 | Partial Filter Env 1 +40 | 0 - 1023 | 0x32E | ano |

### AMP

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| LEVEL | barSlider | Level | Tone Partial 1 +0 | 0 - 127 | 0x0C8 | ano |
| VELOCITY CURVE | barSlider | TVA Level Velocity Curve | Tone Partial 1 +71 | 0 - 7 | 0x0FC | ano |
| VELOCITY SENS | barSlider | TVA Level Velocity Sens | Tone Partial 1 +72 | -100 - +100 | 0x0FD | ano |
| BIAS LEVEL | barSlider | Bias Level | Tone Partial 1 +67 | -100 - +100 | 0x0F9 | ano |
| BIAS POSITION | barSlider | Bias Position | Tone Partial 1 +69 | 0 - 127 | 0x0FA | ano |
| BIAS DIRECTION | combo | Bias Direction | Tone Partial 1 +70 | LOWER, UPPER, LOWER&UPPER, ALL | 0x0FB | ano |
| PAN | barSlider | Pan | Tone Partial 1 +7 | L64 - 63R | 0x0CE | ano |
| PAN KEYFOLLOW | barSlider | Pan Keyfollow | Tone Partial 1 +8 | -100 - +100 | 0x0CF | ano |
| RANDOM PAN DEPTH | barSlider | Random Pan Depth | Tone Partial 1 +10 | 0 - 63 | 0x0D0 | ano |
| ALT PAN DEPTH | barSlider | Alternate Pan Depth | Tone Partial 1 +11 | L64 - 63R | 0x0D1 | ano |
| VIBRATO LEVEL SENS | barSlider | Vibrato Level Sens | Tone Partial 1 +84 | -100 - +100 | 0x103 | ano |
| STEREO WIDTH | barSlider | Stereo Width | Tone Partial 1 +123 | 0 - 100 | 0x135 | ano |

### AMP ENV

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| T1 VELOCITY SENS | barSlider | TVA Env Time1 Velocity Sens | Partial Amp Env 1 +0 | -100 - +100 | 0x378 | ano |
| T4 VELOCITY SENS | barSlider | TVA Env Time4 Velocity Sens | Partial Amp Env 1 +2 | -100 - +100 | 0x379 | ano |
| LFO TRIGGER SW | latchButton | AENV LFO Trigger Switch | Synth Partial 1 +26 | OFF, ON | 0x5E5 | ano |
| T1/ATTACK | barSlider | TVA Env Time1 | Partial Amp Env 1 +4 | 0 - 1023 | 0x37A | ano |
| T2 | barSlider | TVA Env Time2 | Partial Amp Env 1 +8 | 0 - 1023 | 0x37C | ano |
| T3/DECAY | barSlider | TVA Env Time3 | Partial Amp Env 1 +12 | 0 - 1023 | 0x37E | ano |
| T4/RELEASE | barSlider | TVA Env Time4 | Partial Amp Env 1 +16 | 0 - 1023 | 0x380 | ano |
| L1 | barSlider | TVA Env Level1 | Partial Amp Env 1 +20 | 0 - 1023 | 0x382 | ano |
| L2 | barSlider | TVA Env Level2 | Partial Amp Env 1 +24 | 0 - 1023 | 0x384 | ano |
| L3/SUSTAIN | barSlider | TVA Env Level3 | Partial Amp Env 1 +28 | 0 - 1023 | 0x386 | ano |
| TIME KEYFOLLOW | barSlider | TVA Env Time Keyfollow | Tone Partial 1 +78 | -100 - +100 | 0x100 | ano |

### LFO

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| LFO 1 WAVEFORM | combo | Waveform | Partial LFO 1 +0 | SIN,TRI,SAW-UP,SAW-DW,SQR,RND,TRP,S&H,CHS,VSIN,STEP | 0x3B8 | ano |
| LFO 1 TEMP SYNC SW | latchButton | Rate Sync | Partial LFO 1 +1 | OFF, ON | 0x3B9 | ano |
| LFO 1 RATE NOTE | barSlider | Rate | Partial LFO 1 +2 | 0–22: 1/64T, 1/64, 1/32T … (texty v kap. 7) | 0x3BA | ano |
| LFO 1 RATE | barSlider | Rate | Partial LFO 1 +4 | 0 - 1023 | 0x3BC | ano |
| LFO 1 OFFSET | barSlider | Offset | Partial LFO 1 +8 | -100 - +100 | 0x3BE | ano |
| LFO 1 RATE DETUNE | barSlider | Rate Detune | Partial LFO 1 +10 | 0 - 127 | 0x3BF | ano |
| LFO 1 DELAY TIME | barSlider | Delay Time | Partial LFO 1 +11 | 0 - 1023 | 0x3C0 | ano |
| LFO 1 DELAY TIME KF | barSlider | Delay Time Keyfolow | Partial LFO 1 +15 | -100 - +100 | 0x3C2 | ano |
| LFO 1 FADE MODE | combo | Fade Mode | Partial LFO 1 +17 | ON-IN, ON-OUT, OFF-IN, OFF-OUT | 0x3C3 | ano |
| LFO 1 FADE TIME | barSlider | Fade Time | Partial LFO 1 +18 | 0 - 1023 | 0x3C4 | ano |
| LFO 1 KEY TRIGGER SW | latchButton | Key Trigger | Partial LFO 1 +22 | OFF, ON | 0x3C6 | ano |
| LFO 1 PITCH DEPTH | barSlider | Pitch Depth | Partial LFO 1 +23 | -100 - +100 | 0x3C7 | ano |
| LFO 1 FILTER DEPTH | barSlider | TVF Depth | Partial LFO 1 +25 | -100 - +100 | 0x3C8 | ano |
| LFO 1 AMP DEPTH | barSlider | TVA Depth | Partial LFO 1 +27 | -100 - +100 | 0x3C9 | ano |
| LFO 1 PAN DEPTH | barSlider | PAN Depth | Partial LFO 1 +29 | -63 - +63 | 0x3CA | ano |
| LFO 1 PHASE POSITION | barSlider | Phase Position | Partial LFO 1 +30 | 0 - 3 | 0x3CB | ano |
| LFO 2 WAVEFORM | combo | Waveform | Partial LFO 1 +79 | SIN,TRI,SAW-UP,SAW-DW,SQR,RND,TRP,S&H,CHS,VSIN,STEP | 0x3EC | ano |
| LFO 2 TEMPO SYNC SW | latchButton | Rate Sync | Partial LFO 1 +80 | OFF, ON | 0x3ED | ano |
| LFO 2 RATE NOTE | barSlider | Rate | Partial LFO 1 +81 | 0–22: 1/64T, 1/64, 1/32T … (texty v kap. 7) | 0x3EE | ano |
| LFO 2 RATE | barSlider | Rate | Partial LFO 1 +83 | 0 - 1023 | 0x3F0 | ano |
| LFO 2 OFFSET | barSlider | Offset | Partial LFO 1 +87 | -100 - +100 | 0x3F2 | ano |
| LFO 2 RATE DETUNE | barSlider | Rate Detune | Partial LFO 1 +89 | 0 - 127 | 0x3F3 | ano |
| LFO 2 DELAY TIME | barSlider | Delay Time | Partial LFO 1 +90 | 0 - 1023 | 0x3F4 | ano |
| LFO 2 DELAY TIME KF | barSlider | Delay Time Keyfolow | Partial LFO 1 +94 | -100 - +100 | 0x3F6 | ano |
| LFO 2 FADE MODE | combo | Fade Mode | Partial LFO 1 +96 | ON-IN, ON-OUT, OFF-IN, OFF-OUT | 0x3F7 | ano |
| LFO 2 FADE TIME | barSlider | Fade Time | Partial LFO 1 +97 | 0 - 1023 | 0x3F8 | ano |
| LFO 2 KEY TRIGGER SW | latchButton | Key Trigger | Partial LFO 1 +101 | OFF, ON | 0x3FA | ano |
| LFO 2 PITCH DEPTH | barSlider | Pitch Depth | Partial LFO 1 +102 | -100 - +100 | 0x3FB | ano |
| LFO 2 FITER DEPTH | barSlider | TVF Depth | Partial LFO 1 +104 | -100 - +100 | 0x3FC | ano |
| LFO 2 AMP DEPTH | barSlider | TVA Depth | Partial LFO 1 +106 | -100 - +100 | 0x3FD | ano |
| LFO 2 PAN DEPTH | barSlider | PAN Depth | Partial LFO 1 +108 | -63 - +63 | 0x3FE | ano |
| LFO 2 PHASE POSITION | barSlider | Phase Position | Partial LFO 1 +109 | 0 - 3 | 0x3FF | ano |

### STEP LFO

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| LFO 1 STEP LENGTH | barSlider | Step Size | Partial LFO 1 +3 | 1 - 16 | 0x3BB | ano |
| LFO 1 STEP 1 | barSlider | Step | Partial LFO 1 +31 | -72 - +72 | 0x3CC | ano |
| LFO 1 STEP 2 | barSlider | Step | Partial LFO 1 +33 | -72 - +72 | 0x3CD | ano |
| LFO 1 STEP 3 | barSlider | Step | Partial LFO 1 +35 | -72 - +72 | 0x3CE | ano |
| LFO 1 STEP 4 | barSlider | Step | Partial LFO 1 +37 | -72 - +72 | 0x3CF | ano |
| LFO 1 STEP 5 | barSlider | Step | Partial LFO 1 +39 | -72 - +72 | 0x3D0 | ano |
| LFO 1 STEP 6 | barSlider | Step | Partial LFO 1 +41 | -72 - +72 | 0x3D1 | ano |
| LFO 1 STEP 7 | barSlider | Step | Partial LFO 1 +43 | -72 - +72 | 0x3D2 | ano |
| LFO 1 STEP 8 | barSlider | Step | Partial LFO 1 +45 | -72 - +72 | 0x3D3 | ano |
| LFO 1 STEP 9 | barSlider | Step | Partial LFO 1 +47 | -72 - +72 | 0x3D4 | ano |
| LFO 1 STEP 10 | barSlider | Step | Partial LFO 1 +49 | -72 - +72 | 0x3D5 | ano |
| LFO 1 STEP 11 | barSlider | Step | Partial LFO 1 +51 | -72 - +72 | 0x3D6 | ano |
| LFO 1 STEP 12 | barSlider | Step | Partial LFO 1 +53 | -72 - +72 | 0x3D7 | ano |
| LFO 1 STEP 13 | barSlider | Step | Partial LFO 1 +55 | -72 - +72 | 0x3D8 | ano |
| LFO 1 STEP 14 | barSlider | Step | Partial LFO 1 +57 | -72 - +72 | 0x3D9 | ano |
| LFO 1 STEP 15 | barSlider | Step | Partial LFO 1 +59 | -72 - +72 | 0x3DA | ano |
| LFO 1 STEP 16 | barSlider | Step | Partial LFO 1 +61 | -72 - +72 | 0x3DB | ano |
| LFO 2 STEP LENGTH | barSlider | Step Size | Partial LFO 1 +82 | 1 - 16 | 0x3EF | ano |
| LFO 2 STEP 1 | barSlider | Step | Partial LFO 1 +110 | -72 - +72 | 0x400 | ano |
| LFO 2 STEP 2 | barSlider | Step | Partial LFO 1 +112 | -72 - +72 | 0x401 | ano |
| LFO 2 STEP 3 | barSlider | Step | Partial LFO 1 +114 | -72 - +72 | 0x402 | ano |
| LFO 2 STEP 4 | barSlider | Step | Partial LFO 1 +116 | -72 - +72 | 0x403 | ano |
| LFO 2 STEP 5 | barSlider | Step | Partial LFO 1 +118 | -72 - +72 | 0x404 | ano |
| LFO 2 STEP 6 | barSlider | Step | Partial LFO 1 +120 | -72 - +72 | 0x405 | ano |
| LFO 2 STEP 7 | barSlider | Step | Partial LFO 1 +122 | -72 - +72 | 0x406 | ano |
| LFO 2 STEP 8 | barSlider | Step | Partial LFO 1 +124 | -72 - +72 | 0x407 | ano |
| LFO 2 STEP 9 | barSlider | Step | Partial LFO 1 +126 | -72 - +72 | 0x408 | ano |
| LFO 2 STEP 10 | barSlider | Step | Partial LFO 1 +128 | -72 - +72 | 0x409 | ano |
| LFO 2 STEP 11 | barSlider | Step | Partial LFO 1 +130 | -72 - +72 | 0x40A | ano |
| LFO 2 STEP 12 | barSlider | Step | Partial LFO 1 +132 | -72 - +72 | 0x40B | ano |
| LFO 2 STEP 13 | barSlider | Step | Partial LFO 1 +134 | -72 - +72 | 0x40C | ano |
| LFO 2 STEP 14 | barSlider | Step | Partial LFO 1 +136 | -72 - +72 | 0x40D | ano |
| LFO 2 STEP 15 | barSlider | Step | Partial LFO 1 +138 | -72 - +72 | 0x40E | ano |
| LFO 2 STEP 16 | barSlider | Step | Partial LFO 1 +140 | -72 - +72 | 0x40F | ano |
| LFO 1/2 STEP 1–16 CURVE | ikony | Step Curve | Partial LFO 1 +63…+78 / +142…+157 | 0 - 36 | 0x3DC… / 0x410… | ano |

### EQ

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| SW | latchButton | EQ Switch | Partial EQ 1 +26 | OFF, ON | 0x565 | ano |
| LOW GAIN | barSlider | EQ Low Gain | Partial EQ 1 +0 | -24.0 - +24.0 [EQGAIN] | 0x558 | ano |
| MID GAIN | barSlider | EQ Mid Gain | Partial EQ 1 +4 | -24.0 - +24.0 [EQGAIN] | 0x55A | ano |
| HIGH GAIN | barSlider | EQ High Gain | Partial EQ 1 +8 | -24.0 - +24.0 [EQGAIN] | 0x55C | ano |
| LOW FREQUENCY | barSlider | EQ Low Frequency | Partial EQ 1 +12 | 20 - 16000 [EQFREQ] | 0x55E | ano |
| MID FREQUENCY | barSlider | EQ Mid Frequency | Partial EQ 1 +16 | 20 - 16000 [EQFREQ] | 0x560 | ano |
| HIGH FREQUENCY | barSlider | EQ High Frequency | Partial EQ 1 +20 | 20 - 16000 [EQFREQ] | 0x562 | ano |
| MID Q | barSlider | EQ Mid Q | Partial EQ 1 +24 | 0.5 - 16.0 [EQQ] | 0x564 | ano |

### OUTPUT

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| OUTPUT ASSIGN | latchButton | Output Assign | Tone Partial 1 +26 | DRY, MFX | 0x0DE | ano |
| REVREB SEND | barSlider | Reverb Send Level | Tone Partial 1 +21 | 0 - 127 | 0x0D9 | ano |

### CONTROL

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| ENV MODE | latchButton | Envelope Mode | Tone Partial 1 +12 | NO-SUS, SUSTAIN | 0x0D2 | ano |
| DAMPER FREE NOTE | barSlider | Damper Free Note | Tone Partial 1 +122 | 0–127: OFF, 1, 2 … (texty v kap. 7) | 0x134 | ano |
| DF DECAY OFFSET | barSlider | Damper Free Decay Offset | Tone Partial 1 +125 | -100 - +100 | 0x137 | ano |
| RECEIVE BEND | latchButton | Receive Bender | Tone Partial 1 +22 | OFF, ON | 0x0DA | ano |
| RECEIVE EXPRESSION | latchButton | Receive Expression | Tone Partial 1 +23 | OFF, ON | 0x0DB | ano |
| RECEIVE HOLD-1 | latchButton | Receive Hold-1 | Tone Partial 1 +24 | OFF, ON | 0x0DC | ano |
| REDAMP SW | latchButton | Redamper Switch | Tone Partial 1 +25 | OFF, ON | 0x0DD | ano |
| SOFT EQ SENS | barSlider | Soft EQ Sens | Tone Partial 1 +48 | 0 - 100 | 0x0EC | ano |

### MATRIX CONTROL

| Zenology | Typ | MIDI parametr | MIDI | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|---|
| CTRL 1 SOURCE | combo | Source | Tone Partial 1 +86 | 0–108: OFF, CC01, CC02 … (texty v kap. 7) | 0x104 | ano |
| CTRL 1 DESTINATION 1 | combo | Destination 1 | Tone Partial 1 +87 | 0–48: PIT-LFO2, TVF-LFO1, TVF-LFO2 … (texty v kap. 7) | 0x105 | ano |
| CTRL 1 SENS 1 | barSlider | Sens 1 | Tone Partial 1 +88 | -63 - +63 | 0x106 | ano |
| CTRL 1 DESTINATION 2 | combo | Destination 2 | Tone Partial 1 +89 | 0–48: OFF, PCH, CUT … (texty v kap. 7) | 0x107 | ano |
| CTRL 1 SENS 2 | barSlider | Sens 2 | Tone Partial 1 +90 | -63 - +63 | 0x108 | ano |
| CTRL 1 DESTINATION 3 | combo | Destination 3 | Tone Partial 1 +91 | 0–48: OFF, PCH, CUT … (texty v kap. 7) | 0x109 | ano |
| CTRL 1 SENS 3 | barSlider | Sens 3 | Tone Partial 1 +92 | -63 - +63 | 0x10A | ano |
| CTRL 1 DESTINATION 4 | combo | Destination 4 | Tone Partial 1 +93 | 0–48: PIT-LFO2, TVF-LFO1, TVF-LFO2 … (texty v kap. 7) | 0x10B | ano |
| CTRL 1 SENS 4 | barSlider | Sens 4 | Tone Partial 1 +94 | -63 - +63 | 0x10C | ano |
| CTRL 2 SOURCE | combo | Source | Tone Partial 1 +95 | 0–108: OFF, CC01, CC02 … (texty v kap. 7) | 0x110 | ano |
| CTRL 2 DESTINATION 1 | combo | Destination 1 | Tone Partial 1 +96 | 0–48: OFF, PCH, CUT … (texty v kap. 7) | 0x111 | ano |
| CTRL 2 SENS 1 | barSlider | Sens 1 | Tone Partial 1 +97 | -63 - +63 | 0x112 | ano |
| CTRL 2 DESTINATION 2 | combo | Destination 2 | Tone Partial 1 +98 | 0–48: OFF, PCH, CUT … (texty v kap. 7) | 0x113 | ano |
| CTRL 2 SENS 2 | barSlider | Sens 2 | Tone Partial 1 +99 | -63 - +63 | 0x114 | ano |
| CTRL 2 DESTINATION 3 | combo | Destination 3 | Tone Partial 1 +100 | 0–48: OFF, PCH, CUT … (texty v kap. 7) | 0x115 | ano |
| CTRL 2 SENS 3 | barSlider | Sens 3 | Tone Partial 1 +101 | -63 - +63 | 0x116 | ano |
| CTRL 2 DESTINATION 4 | combo | Destination 4 | Tone Partial 1 +102 | 0–48: OFF, PCH, CUT … (texty v kap. 7) | 0x117 | ano |
| CTRL 2 SENS 4 | barSlider | Sens 4 | Tone Partial 1 +103 | -63 - +63 | 0x118 | ano |
| CTRL 3 SOURCE | combo | Source | Tone Partial 1 +104 | 0–108: OFF, CC01, CC02 … (texty v kap. 7) | 0x11C | ano |
| CTRL 3 DESTINATION 1 | combo | Destination 1 | Tone Partial 1 +105 | 0–48: OFF, PCH, CUT … (texty v kap. 7) | 0x11D | ano |
| CTRL 3 SENS 1 | barSlider | Sens 1 | Tone Partial 1 +106 | -63 - +63 | 0x11E | ano |
| CTRL 3 DESTINATION 2 | combo | Destination 2 | Tone Partial 1 +107 | 0–48: OFF, PCH, CUT … (texty v kap. 7) | 0x11F | ano |
| CTRL 3 SENS 2 | barSlider | Sens 2 | Tone Partial 1 +108 | -63 - +63 | 0x120 | ano |
| CTRL 3 DESTINATION 3 | combo | Destination 3 | Tone Partial 1 +109 | 0–48: OFF, PCH, CUT … (texty v kap. 7) | 0x121 | ano |
| CTRL 3 SENS 3 | barSlider | Sens 3 | Tone Partial 1 +110 | -63 - +63 | 0x122 | ano |
| CTRL 3 DESTINATION 4 | combo | Destination 4 | Tone Partial 1 +111 | 0–48: OFF, PCH, CUT … (texty v kap. 7) | 0x123 | ano |
| CTRL 3 SENS 4 | barSlider | Sens 4 | Tone Partial 1 +112 | -63 - +63 | 0x124 | ano |
| CTRL 4 SOURCE | combo | Source | Tone Partial 1 +113 | 0–108: OFF, CC01, CC02 … (texty v kap. 7) | 0x128 | ano |
| CTRL 4 DESTINATION 1 | combo | Destination 1 | Tone Partial 1 +114 | 0–48: OFF, PCH, CUT … (texty v kap. 7) | 0x129 | ano |
| CTRL 4 SENS 1 | barSlider | Sens 1 | Tone Partial 1 +115 | -63 - +63 | 0x12A | ano |
| CTRL 4 DESTINATION 2 | combo | Destination 2 | Tone Partial 1 +116 | 0–48: OFF, PCH, CUT … (texty v kap. 7) | 0x12B | ano |
| CTRL 4 SENS 2 | barSlider | Sens 2 | Tone Partial 1 +117 | -63 - +63 | 0x12C | ano |
| CTRL 4 DESTINATION 3 | combo | Destination 3 | Tone Partial 1 +118 | 0–48: OFF, PCH, CUT … (texty v kap. 7) | 0x12D | ano |
| CTRL 4 SENS 3 | barSlider | Sens 3 | Tone Partial 1 +119 | -63 - +63 | 0x12E | ano |
| CTRL 4 DESTINATION 4 | combo | Destination 4 | Tone Partial 1 +120 | 0–48: OFF, PCH, CUT … (texty v kap. 7) | 0x12F | ano |
| CTRL 4 SENS 4 | barSlider | Sens 4 | Tone Partial 1 +121 | -63 - +63 | 0x130 | ano |

## 5. Parametry AX-Edge, které Zenology v editoru tónu nemá

Jsou v MIDI Implementation a v záznamu, ale Zenology je nezobrazuje (proto je nešlo ověřit zápisem). Editor AX-Edge je může nabídnout v režimu Detail.

| Blok | Offset | Parametr | Hodnoty | Záznam | Ověřeno |
|---|---|---|---|---|---|
| Tone Common | +17 | Reserved | 0–0 | 0x013 | **ne** |
| Tone Common | +44 | Reserved | 0–0 | 0x02C | **ne** |
| Tone Common | +46 | Reserved | 0–0 | 0x02D | **ne** |
| Tone Common | +48 | Reserved | 0–0 | 0x02E | **ne** |
| Tone Common | +50 | Reserved | 0–0 | 0x02F | **ne** |
| Tone Common | +52 | Portamento Curve Type | LIN, EXP-L, EXP-H | 0x030 | **ne** |
| Tone Common | +53 | Partial LFO Phase Lock | OFF,ON | 0x031 | **ne** |
| Tone Partial | +20 | Chorus Send Level | 0 - 127 | 0x0D8 | ano |
| Synth Common | +5 | Pitch Drift | 0 - 255 | 0x59E | **ne** |
| Synth Common | +7 | Pitch Drift Cycle Number | FREE, 1, 2, 3, 4, 5, 6, 7, 8 | 0x59F | **ne** |
| Synth Common | +8 | Condition | 0 - 100 | 0x5A0 | **ne** |
| Synth Partial | +27 | Pitch Down Depth | 0 - 120 | 0x5E6 | **ne** |
| Synth Partial | +28 | VCF Gain Correction | 0 - 127 | 0x5E7 | **ne** |

Poznámky ke kap. 5:

- Všech 29 polí, která v mapě zůstala `confirmed: false`, je právě v této tabulce (a MFX parametry / CtrlAsgn
  v kap. 6). Zenology je nezobrazuje, proto je nešlo nastavit testovacím zápisem. V zenologických zvucích mají
  nejspíš vždy výchozí hodnotu.
- Chorus Send partialu (a MFX Chorus Send) Zenology nemá, protože nemá chorus tónu; v AX-Edge existují.
- `Pitch Env Velocity Curve`: MIDI Implementation ho uvádí jako Filter Env +0x2C (a velikosti bloků má prohozené:
  Pitch Env 0x2C, Filter Env 0x2D). Jednotka odpovídá 0x2D / 0x2C (ověřeno na hardwaru, viz `AxEdgeLayout`) a parametr
  je v **Pitch Env +0x2C** – dřívější „nezdokumentovaný“ 45. bajt (ve všech vzorcích 1 = křivka 1). V mapě je od
  2026-12-02 pojmenovaný a má rozsah 0–7 (0 = FIXED). Zbývá ho potvrdit jedním zápisem VELOCITY CURVE v PITCH ENV.

## 6. MFX (obrazovka FX → MFX)

- Typ (`MFX Type`, 0–90, tj. 91 typů včetně THRU; seznam v `docs/effects.json`), přepínač, MFX Reverb Send (a Chorus Send,
  který Zenology nemá).
- Parametry typu: až 32 hodnot (`MFX Parameter 1–32`, v MIDI ±20000 se středem 32768, v záznamu 2 B od 0x050).
  Názvy, rozsahy a texty hodnot pro každý typ jsou v `docs/effects.json` (z Parameter Guide; stejné typy používá IFX).
- **MFX CTRL**: 4 řádky Source (MIDI 0–100: OFF, CC01–CC95, BEND, AFTERTOUCH, SYS-CTRL1–4; texty v MIDI
  Implementation) + Sens (−63…+63) + **Assign**. Assign je v Zenology per typ efektu (`MFX_<TYP>_ctrlAsgn0–3`,
  vybírá jeden z parametrů daného typu); v MIDI je to `MFX CtrlAsgn 1–4` (0–11; předpoklad: 0 = OFF, dál pořadí
  ovladatelných parametrů typu – neověřeno). Proto se dřív nedařilo CtrlAsgn nastavit: je na obrazovce FX → MFX → CTRL, ne v PRO EDIT.
- V matrix control partialu lze cílit na MFX_CTRL1–4 (Destination), takže MFX lze modulovat i z partialu.

## 7. Texty hodnot

Většina parametrů se v Zenology zobrazuje přímo jako MIDI hodnota (0–127, 0–1023, −100…+100). Texty, které je
potřeba převzít (z MIDI Implementation, sloupec Hodnoty v kap. 4, a `ScriptResource.xml`):

- **Category** (0–49): No Assign, Ac.Piano, Pop Piano, E.Grand Piano, E.Piano1, E.Piano2, E.Organ, Pipe Organ,
  Reed Organ, Harpsichord, Clav, Celesta, Accordion, Harmonica, Bell, Mallet, Ac.Guitar, E.Guitar, Dist.Guitar,
  Ac.Bass, E.Bass, Synth Bass, Plucked/Stroke, Solo Strings, Ensemble Strings, Orchestral, Solo Brass,
  Ensemble Brass, Wind, Flute, Sax, Recorder, Vox/Choir, Scat, Synth Lead, Synth Brass, Synth Pad/Str,
  Synth Bellpad, Synth PolyKey, Synth FX, Synth Pluck, Phrase, Pulsating, Beat&Groove, Hit, Sound FX, Drums,
  Percussion, Stack, Zone. Zenology je seskupuje: Piano, E.Piano, Organ, Keyboard, Guitar, Bass, Strings, Brass,
  Wind, Choir, Synth, Synth Pad, FX, Drums.
- **Matrix Source** (0–108): OFF, CC01–CC31, CC33–CC95 (CC32 chybí; pojmenované CC01 MODULATION, CC02 BREATH,
  CC04 FOOT, CC07 LEVEL, CC10 PAN, CC11 EXPRESSION, CC64 HOLD, CC66 SOSTENUTO, CC67 SOFT), BEND, AFTERTOUCH,
  SYS-CTRL1–4, VELOCITY, KEYFOLLOW, TEMPO, LFO1, LFO2, PIT-ENV, FLT-ENV, AMP-ENV.
- **Matrix Destination** (0–48): OFF, PCH, CUT, RES, LEV, PAN, CHO, REV, PIT-LFO1, PIT-LFO2, FLT-LFO1, FLT-LFO2,
  AMP-LFO1, AMP-LFO2, PAN-LFO1, PAN-LFO2, LFO1-RATE, LFO2-RATE, PIT-ATK, PIT-DCY, PIT-REL, FLT-ATK, FLT-DCY,
  FLT-REL, AMP-ATK, AMP-DCY, AMP-REL, PMT, FXM, MFX_CTRL1–4, PW, PWM, FAT, XMOD, LFO1_STEP, LFO2_STEP, SSAW-DETN,
  PIT_DEPTH, FLT_DEPTH, AMP_DEPTH, XMOD2, ATT, RING-OSC1-LEV, RING-OSC2-LEV, XMOD-OSC1-LEV, XMOD-OSC2-LEV.
- **PCM-Sync vlny** (0–47): White Nz, Polishing Nz, Dentist Nz, Machine Nz, Tekno Lead, Syn Strings, Saw Sync,
  DistSaw Wave, Sync Wave, FeedbackWave, SubOSC Wave, Doo, MMM Vox, Digital Vox, Spark Vox, Aah Formant, Eeh Formant,
  Iih Formant, Ooh Formant, Bell Wave, Digi Wave 1, Digi Wave 2, Cutters, Bad Axe L, Bad Axe R, Vint. EP mp,
  X-Mod Wave 1–5, Sync Saw, Sync Squ, Sync Pulse, Sync Tri, Sync Sine, Organ Wave, Lead Wave 1, Lead Wave 2,
  Engine Nz 1–4, MG Tri Saw, SH-101 SubOS, JP-8 Tri, JP-8 Sine, JX-8P Pulse.
- **Velocity Curve** (obálky, cutoff, level): FIXED, 1–7 (u TVF/TVA 0–7 bez FIXED). Křivky jsou v Zenology ikony.
- **Step Curve** 0–36 (Partial LFO +63…+78, LFO 2 +142…+157): tvar kroku step LFO podle ikon Zenology (`ilSlfo.png`,
  37 křivek × 4 stavy po 26 px): 0 „0“, 1 rovně, 2–6 obdélníkové varianty (vysoko→nízko, nízko→vysoko, zářez, puls,
  krátká špička), 7–10 rostoucí pila 1–4× za krok, 11–14 klesající pila 1–4×, 15 špička s rychlým poklesem, 16–19
  rostoucí exponenciála 1–4×, 20–23 klesající exponenciála, 24–27 rostoucí nabíjecí křivka, 28–31 klesající nabíjecí,
  32/33 S-křivka nahoru/dolů, 34 trojúhelník, 35 špička, 36 oblouk. Jak přesně se tvar násobí hodnotou kroku, Roland
  nepíše; editor (`LfoShape.CurveShape`) bere tvar 0–1 krát hodnota kroku a křivku 0 kreslí jako 1.
- **EQ**: Gain −24.0…+24.0 dB po 0.1, Frequency 20–16000 Hz, Mid Q 0.5–16.0 (tabulky `eqGain`, `eqQ`); v MIDI jsou
  to indexy – převod je v MIDI Implementation (EQGAIN, EQFREQ, EQQ).
- **Noty pro Rate / Delay Time** (Tempo Sync): 1/64T, 1/64, 1/32T, 1/32, 1/16T, 1/32., 1/16, 1/8T, 1/16., 1/8,
  1/4T, 1/8., 1/4, 1/2T, 1/4., 1/2, 1T, 1/2., 1, 2T, 1., 2, 4 (LFO Rate 0–22; Delay Time partialu 0–21, končí na 2).
- **Damper Free Note**: OFF, 1–127.
- **Key range**: noty C-1 (0) … G9 (127).

## 8. Co zatím nemáme / nevíme

- **Jména PCM vln** – vyřešeno: AX-Edge je pošle sám, stejně jako je čte Rolandova aplikace AX-Edge Editor
  (Android). Jde o DT1 na příkazové adresy v `0F 00 xx xx`; paměť se tím nemění a jednotka odpoví proudem DT1
  záznamů. Hodnoty jsou po nibblech (1 bajt = 4 bity):
  - expanze: `0F 00 60 00` data `0 0 0 0` → počet na `0F 00 60 20`; `0F 00 61 00` data `0 0` + počet (2 nibbly) →
    záznamy na `0F 00 61 28` (53 B: slot +0, ID „EXZ009“ +7, krátké jméno +13, dlouhé jméno +21).
  - vlny: `0F 00 01 00` data skupina (0 interní, 1 expanze), slot (2 nibbly), 4× 0, počet (4 nibbly; 0 = jen zjistit
    počet → odpověď `0F 00 01 20`, počet na +3). Se zadaným počtem přijdou záznamy na `0F 00 01 28` (24 B: skupina +0,
    slot +1, Wave Group ID +4, číslo vlny od 0 +8, jméno 12 znaků +12), nakonec záznam samých nul. Jednotka odpovídá
    za banku, na jejíž počet se ptal poslední dotaz – před jmény se tedy ptát na počet té banky.
  - interní sloty: 0 INT-A (ID 10, 257 vln), 1 INT-B (ID 8, 963), 2 INT-C (ID 11, 620), 3 PCM-Sync (48, totéž co
    PCM Sync Wave Name). V tónu je číslo vlny o 1 větší (0 = OFF).
  - kategorie jednotka neposílá; editor je odhaduje ze jména (`WaveCategories`). Načtení všech ~2100 jmen přes
    Bluetooth trvá ~30 s, editor je proto drží v cache (`wave-list.json`).
- **Tvary Velocity Curve 1–7**: jen ikony v Zenology (`Script/*.png`); pro grafy je případně překreslit podle ikon.
  Step Curve je překreslená (kap. 7), jen rozdíl mezi křivkou 0 a 1 neznáme.
- **Převod hodnot na čas/Hz** (Time 0–1023 → ms, Cutoff 0–1023 → Hz): Roland ho nedokumentuje. Grafy obálek a filtru
  budou v jednotkách MIDI (stejně to dělá Zenology), ne v sekundách/Hz.
- **Wave Group EXP**: AX-Edge umí expanze (EXZ, Wave Group EXP, ID 1000 + číslo expanze, např. EXZ009 = 1009), ale
  jen ty, které jsou v něm nainstalované. Tón s expanzí, která v jednotce není, nezazní – při importu ze Zenology je
  potřeba upozornit. SAMP/MSAMP (samply) AX-Edge nemá.

## 9. Co z toho plyne pro editor v AX-Edge Editoru

- **Režim Detail = PRO EDIT**: sekce a pořadí přesně podle kap. 4 (COMMON, STRUCTURE, KEYBOARD, OSC, PITCH,
  PITCH ENV, FILTER, FILTER ENV, AMP, AMP ENV, LFO, STEP LFO, EQ, OUTPUT, CONTROL, MATRIX CONTROL), 4 sloupce pro
  partialy, navigační tlačítka na sekce, plus MFX (kap. 6) a parametry navíc z kap. 5. Dá se generovat z dat
  (tabulka Zenology label → MIDI parametr).
- **Režim Visual Edit = kap. 3**: horní lišta, schéma struktury jako navigace, plocha 2 × 2 panelů se stejnými
  stránkami (modul × 4 partialy, nebo 3 stránky jednoho partialu, nebo RANGE/CTRL) a grafy podle tabulky v kap. 3.
- Popisky v UI anglicky jako v Zenology a AX-Edge (CUTOFF, RESONANCE …) v `Strings.resx`, česky v `Strings.cs.resx`.
- Živý poslech přes Temporary Tone partu (01 01 00 00, 01 03 00 00 … 01 09 00 00), uložení do User Tone se zálohou.

