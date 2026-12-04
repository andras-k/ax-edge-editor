# AX Edge Editor – návrh funkcí

Pracovní seznam funkcí, ze kterého vyjde návrh UI. Hlavní důraz: **skládání programů z hotových zvuků** (zvuky vznikají v Zenology), přehlednost a vizualizace místo seznamů čísel.

Značky priority: **[1]** první verze · **[2]** brzy potom · **[3]** někdy / nice to have · **[–]** nechci

## Shrnutí priorit (návrh, 2026-11-30)

| Priorita | Co |
|---|---|
| **[1]** | Mixpult partů s výběrem zvuku, Keyboard zóny, Velocity zóny, živá editace + uložení do slotu, knihovna programů a zvuků (seznam, použití, hledání), zálohy, USB |
| **[2]** | Ovladače a jejich mapování, efekty, EQ partů, arpeggio, přeskládání slotů a přesun zvuků s opravou odkazů, porovnání záloh, **import zvuku ze souboru Zenology**, Bluetooth MIDI |
| **[3]** | Vocoder, scale tune, voice reserve, systémová nastavení, setlisty, **editor zvuků** |

Zvuky vznikají v Zenology → export do souboru → flash disk → import v nástroji. Editor by měl umět tenhle soubor nahrát rovnou přes MIDI Formát exportu (`.svz`) i banky Zenology (`.bin`) je rozluštěný, viz [zenology-svz.md](zenology-svz.md).

Pojmy: **Program** = to, co se vybírá na nástroji; skládá se ze **4 partů**, každý part hraje jeden **Tone** (zvuk). Zvuky jsou User Tones (256 slotů) nebo presety.

> Adresová mapa obsahuje 5 Program Tone/Zone/EQ bloků. Pátý part je **nosný zvuk vocoderu** (CRR TONE) – ověřeno na nástroji 2026-12-01: výběr CRR TONE na panelu mění Program Tone 5 a Pan vocoderu je Pan partu 5. Editor ho upravuje na záložce Vocoder.

---

## 1. Editor programu (hlavní obrazovka)

### 1.1 Přehled partů – „mixpult“ [1]
Čtyři sloupce vedle sebe, jeden na part:
- zapnutí partu (Keyboard Switch), **jméno zvuku** (ne „Bank 87/0 PC 71“), kategorie zvuku
- Level, Pan, Chorus send, Reverb send
- Octave shift, Coarse/Fine tune
- Mono/Poly/Tone, Legato, Portamento (switch + time), Bend range, Unison
- rychlé přepnutí „sólo/mute“ partu pro poslech (jen v editoru, Temporary Program)
- výběr zvuku: hledání podle jména/kategorie v User Tones i presetech, náhled jménem

### 1.2 Keyboard – zóny na klaviatuře [1]
Vizualizace místo čísel:
- nakreslená klaviatura (celý rozsah, zvýrazněný rozsah AX-Edge 49 kláves + transpozice)
- nad ní **barevné pruhy pro každý part** (barva partu konzistentní v celé aplikaci): od *Keyboard Range Lower* po *Upper*
- **fade** na koncích pruhu jako přechod do průhledna (Fade Width Lower/Upper) – plynulé crossfady jsou hned vidět
- tažením konců pruhu měnit rozsah, tažením „ocásku“ fade
- **zadání klávesou na nástroji**: klikneš na „dolní hranice“ a zahraješ notu na AX-Edge (nástroj posílá Note On – jen čtení, nic se nezapisuje)
- popisky not (C2, D#4 …), přichycení na oktávy, kopírování rozsahu mezi party
- přepínač Arpeggio Switch per zóna

### 1.3 Velocity – vrstvení podle síly úhozu [1]
- stejný princip jako klaviatura, jen osa 1–127: pruhy partů *Velocity Range Lower/Upper* + fade
- typický příklad: měkký úhoz = pad, tvrdý = lead → hned vidět, kde se překrývají

### 1.4 Ovladače a jejich přiřazení [1]
AX-Edge má: 7 Assignable buttonů, Modulation bar, Ribbon (pozice + tlak), Assignable knob, Pedal, aftertouch, volume knob.
- **obrázek nástroje (keytaru)** s klikacími ovladači → u každého funkce (CC, Octave, Arp, Vocoder…), mód tlačítka (Latch/Momentary), zdroj (Program/System)
- **matice „ovladač × part“** – zaškrtávací tabulka, který part na který ovladač reaguje (dnes 12 přepínačů v každé zóně zvlášť)
- Pedal polarity, Control Source 1–4

### 1.5 Efekty [2]
- **schéma signálu**: part → (Tone MFX / Follow Tone MFX) → Output Assign DRY/IFX → IFX → Chorus/Reverb → Master
- Program MFX 1–4, IFX, Chorus, Reverb: typ efektu + jeho parametry (parametry se liší podle typu – z PDF)
- Chorus/Reverb source: z programu nebo ze systému

### 1.6 EQ partů [2]
- 3pásmový EQ na part (Low/Mid/High, frekvence, Q, input gain) zobrazený jako **křivka**, tažení bodů

### 1.7 Arpeggio [2]
- Switch, Hold, Motif, Duration, Velocity, Octave range, Shuffle, Grid; tempo programu

### 1.8 Vocoder [3]
- Switch, Level, Envelope, Carrier level, Mic sens/mix/HPF

### 1.9 Ostatní [3]
- Scale tune (temperace, ladění jednotlivých not), Voice reserve na part, MIDI příjem (Rx switche)

---

## 2. Knihovna [1]

### 2.1 Programy
- seznam 320 slotů: číslo, jméno, **použité zvuky** (jména), počet partů, tempo
- hledání, filtr (např. „programy, které používají Tone X“)
- detail programu bez připojení k nástroji (z uložené zálohy)
- **přeskládání slotů** tažením, kopírování programu do jiného slotu, prohození dvou slotů
- export/import jednoho programu (.syx), ideálně **i se zvuky, které používá**

### 2.1b Import zvuku z Zenology [2]
- přetáhnout exportovaný soubor z Zenology do knihovny → vybrat cílový User Tone slot → nahrát přes MIDI (bez flash disku)
- formát exportu `.svz` i banky `.bin` je známý ([zenology-svz.md](zenology-svz.md)); u části parametrů s nulovou hodnotou ještě není jistá přesná pozice

### 2.2 Zvuky (User Tones)
- seznam 256 slotů: jméno, kategorie, **ve kterých programech je použitý**
- upozornění na nepoužité zvuky a na duplicity (stejné jméno / stejná data)
- přesun zvuku do jiného slotu **s automatickou úpravou odkazů v programech**

### 2.3 Zálohy a verze
- plná záloha jedním kliknutím (už funguje v prototypu)
- **porovnání dvou záloh** nebo zálohy s nástrojem: co se změnilo (program/zvuk/parametr)
- obnovení jednoho programu / zvuku / všeho ze zálohy
- historie: automatická záloha před každým zápisem do nástroje

---

## 3. Práce s nástrojem

### 3.1 Živá editace [1]
- editace jde do **Temporary Program** → hned slyšíš, nic se neukládá do paměti
- **Uložit do slotu** až na pokyn (s potvrzením a automatickou zálohou původního obsahu)
- indikace „neuloženo“ / rozdíl oproti uložené verzi
- ⚠️ zápis do User slotu zatím neověřen – otestujeme na slotu, o který nepřijdeš

### 3.2 Synchronizace
- při připojení načíst jména programů/zvuků (rychlé), detail až při otevření
- reakce na změnu programu na nástroji (aplikace přepne na stejný program)

### 3.3 Připojení
- USB MIDI [1], Bluetooth MIDI [2]
- automatické nalezení AX-Edge, stav připojení, offline režim nad zálohou

---

## 4. Editor zvuků [3] – nice to have
- partials, filtry, obálky, LFO; data už umíme číst (33 bloků na zvuk), UI zatím neřešíme
- referenční přehled všeho, co umí editor tónu v Zenology (VISUAL EDIT, PRO EDIT, MFX) a jak to odpovídá
  parametrům AX-Edge: `docs/tone-editor-reference.md`

## 5. Systémová nastavení [3]
- System Common/Control (MIDI kanály, Tx/Rx, velocity křivka, tempo…), Master EQ, Master Comp, systémový Chorus/Reverb

---

## Backlog – drobnosti na později (zapsáno 2026-12-01)

Nalezené cestou, zatím se neřeší. Ověřovat jde vždy jen čtením přes `Probe watch` / `Probe speed` (nic se nezapisuje).

- [ ] **MFX nosného zvuku vocoderu (CRR MFX).** Na adrese programu `00 38 00` je blok 144 B, který MIDI Implementation neuvádí – vrátil ho jeden velký RQ1 přes celý program (`Probe speed`, test E). Velikost odpovídá MFX bloku (MFX 1–4 jsou na `00 30/32/34/36 00`), takže je to nejspíš MFX partu 5. Ověřit: spustit `Probe watch` s tímto blokem a na panelu měnit CRR MFX (typ, Fllw Tone MFX). Pak přidat do `AxEdgeLayout.Program` (pozor: mění počet bloků programu → zálohy, cache, `.axlib`, `SaveProgramVerified`) a do záložky Vocoder.
- [ ] **Další nezmapovaná data programu.** Jeden RQ1 přes celý program vrátil 104 DT1 / 6372 B, víc než známých 25 bloků. Zjistit, co v rozsahu `00 00 00 – 00 55 08` ještě je, a jestli to záloha a uložení programu nemusí přenášet taky (dnes se zálohuje 26 známých bloků). Jeden z nich už je nalezený: MFX nosného zvuku vocoderu na `00 38 00` (Program MFX 5, podle mapy adres Roland appky; přidán do layoutu).
- [ ] **Scale tune partů.** Program Tone obsahuje ladění jednotlivých tónů C–B pro každý part (`Part Scale Tune for C … B`, offsety `00 20`–`00 2B`, 0–127 = −64…+63 centů). Editor ho nezobrazuje; přidat do inspektoru partu (předvolby stupnic: Equal, arabské, Just…). Systémový přepínač Scale tune už v editoru je.
- [ ] **Obnova systémového nastavení ze záloh.** Obrazovka Zálohy umí obnovit jen programy. Přidat obnovu systému ze souboru `System <datum>.syx` (bezpečnostní kopie před zápisem systému v `%LOCALAPPDATA%\AxEdgeEditor\slot-backups`) i ze `system.syx` v plné záloze – se stejným postupem jako zápis z obrazovky Systém (záloha → změněné bloky → ověření).
- [ ] **A/B porovnání.** Jedním tlačítkem přepínat v režimu Živě mezi původní a upravenou verzí programu (do Temporary Programu se pošle uložená / upravená verze), aby šlo slyšet, jestli je úprava k lepšímu.
- [ ] **Chytřejší filtry knihovny.** Programy s arpeggiem, s vocoderem, s daným presetem / uživatelským zvukem, podle tempa. Data máme z cache a ze souhrnu knihovny (arpeggio a vocoder by chtěly 2 bajty navíc v `LibrarySummary`).
- [ ] **Poznámky a štítky k programům** v PC knihovnách (`.axlib`): píseň, tónina, „úvod / refrén“ – hodí se k setlistům.
- [ ] **Porovnání se zálohou.** Co se v nástroji změnilo od poslední zálohy – po programech a sekcích (jména, zvuky partů, efekty …).
- [ ] **Automatická záloha** před prvním zápisem daného dne (celá záloha dnes trvá ~11 min, šla by na pozadí).
- [x] **Import ze Zenology** – editor tónu → **Import from ZENOLOGY…**: banka `.bin` nebo export `.svz`, výběr tónu, uložení přes Save (se zálohou). Zbývá upřesnit pozice nulových parametrů dalšími páry export + čtení z nástroje.
- [ ] **Distribuce:** winget manifest, podepsaný exe (SignPath Foundation).

## Otázky pro tebe

1. **Zenology → AX-Edge:** jak se teď zvuk z Zenology dostane do nástroje? (export souboru, Roland Cloud, ručně přepisuješ?) Pokud je tam soubor, mohl by ho editor rovnou importovat do User Tone slotu.
2. **Co dalšího v mobilní aplikaci nejčastěji děláš** kromě Keyboard zón? A co v ní úplně chybí?
3. **Úprava samotných zvuků** (partials, filtry, obálky) – stačí jen základ (např. Cutoff/Resonance/Attack/Release offsety partu), nebo chceš i plný editor zvuku? Když zvuky děláš v Zenology, navrhuju ho odsunout na [3].
4. **Hraješ živě s přepínáním programů?** Pak by se hodily **setlisty** (pořadí programů pro koncert → přeskládání slotů podle setlistu).
5. **Vzhled:** tmavý (studiový) nebo světlý? Spíš „hardwarový“ (knoby, displej) nebo moderní plochý?
6. Jedna velká obrazovka s panely, nebo záložky (Mixer / Keyboard / Controllers / Effects / Arp)?
