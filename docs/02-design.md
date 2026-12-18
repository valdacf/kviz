# 02 – Design

## 1. Směr: „Tištěný plakát z hospody“

Vizuál vychází z risografického / sítotiskového plakátu a hospodské tabule, ne z aplikace.

- **Krémový papír + černá tuš + 4 syté plné barvy.** Žádné gradienty, žádný glassmorphism, žádná fialová, žádné jemné šedé stíny, žádný dark mode.
- **Tlustý černý obrys a tvrdý posunutý stín** na všem, na co se dá sáhnout (vypadá to jako samolepka / razítko).
- **Samolepky nakřivo**: štítky, odznaky a body jsou pootočené o −4° až +4°.
- **Polotónový rastr** (tečky) jako jemná textura pozadí.
- **Jedno tlusté písmo** ve velkých velikostech. Text je hlavní grafický prvek.
- Pohyb je pružný a „bouchavý“ (overshoot), ne plynulý fade.

Drž to důsledně: když si nejsi jistý, přidej obrys a tvrdý stín, uber efekty.

## 2. Tokeny

Definované v `wwwroot/css/tokens.css`. Ostatní styly tokeny jen používají, hodnoty nepřepisují.

### 2.1 Barvy

| Token | Hodnota | Použití |
|---|---|---|
| `--paper` | `#FFF3D6` | pozadí všeho |
| `--paper-2` | `#FBE2AC` | panely, řádky tabulky, neaktivní plochy |
| `--ink` | `#1A1814` | text, obrysy, stíny, „špatně“ pozadí |
| `--ink-soft` | `#5E574B` | sekundární text |
| `--white` | `#FFFFFF` | kroužek s číslem, text na barvě |
| `--pink` | `#FF5FA2` | akcent: série, zvýraznění, odznaky |
| `--a1` / `--a1-fg` | `#F0432B` / `#FFFFFF` | odpověď 1 – rajčatová |
| `--a2` / `--a2-fg` | `#2456E6` / `#FFFFFF` | odpověď 2 – kobaltová |
| `--a3` / `--a3-fg` | `#8B3DE0` / `#FFFFFF` | odpověď 3 – fialová |
| `--gold` | `#FFB400` | zlatá: 1. místo na pódiu, pruh „hledám signál“. Nikdy jako barva odpovědi (na krémovém papíru není vidět). |
| `--a4` / `--a4-fg` | `#0E9F6E` / `#FFFFFF` | odpověď 4 – lahvově zelená |

Avatary (pozadí kolečka, index 0–7): `#FFC9D9`, `#C6E2FF`, `#FFE59A`, `#BFEFD8`, `#E2D0FF`, `#FFD3AE`, `#CFEFF5`, `#E4EBB8` -> tokeny `--av0` … `--av7`.

Emoji avatarů (index 0–7, podle pořadí připojení): 🍺 🍷 🍸 🍹 🥃 🍾 ☕ 🧃. Definované v `js/shared/ui.js` jako `AVATARS`.

Pravidla:
- Odpověď se vždy pozná **barvou + číslicí + pozicí** (1 vlevo nahoře, 2 vpravo nahoře, 3 vlevo dole, 4 vpravo dole). Stejné pořadí na TV i mobilu.
- Číslice je vždy v **bílém kroužku s černým obrysem**, černou číslicí.
- „Správně“ se nesignalizuje zelenou a „špatně“ červenou (kolidovalo by s barvami odpovědí). Správně = papír + růžová samolepka + konfety. Špatně = inverze (tušové pozadí, krémový text).

### 2.2 Typografie

- Písmo: **Bricolage Grotesque** (variabilní, 400–800), self-hosted woff2 (latin + latin-ext) ve `wwwroot/fonts/`. Fallback `system-ui, sans-serif`.
- `--font: "Bricolage Grotesque", system-ui, sans-serif;`
- Nadpisy a čísla: váha 800, `letter-spacing: -0.02em`, `line-height: 1.0–1.1`.
- Běžný text: váha 500–600. Nic pod 500.
- Čísla (odpočet, body): `font-variant-numeric: tabular-nums`.
- VERZÁLKY jen pro krátké štítky (`START`, `SPRÁVNĚ`, `VEDLE`), s `letter-spacing: 0.04em`.

Mobil (px): `--fs-s: 14`, `--fs-m: 18`, `--fs-l: 24`, `--fs-xl: 36`, `--fs-xxl: 64`.

TV: vše v jednotce **`--u`** = 1 % šířky 16:9 plátna (viz 4.1). Text otázky 3,6u (nad 90 znaků 2,9u, nad 150 znaků 2,3u), text odpovědi 2,3u (nad 35 znaků 1,8u), odpočet 6u, řádek skóre 2,2u, popisky 1,4u. Minimum čehokoli čitelného na TV je 1,3u.

### 2.3 Tvar

| Token | Mobil | TV |
|---|---|---|
| `--bw` obrys | `3px` | `0.3u` |
| `--r-s` | `10px` | `0.8u` |
| `--r-m` | `18px` | `1.4u` |
| `--r-l` | `28px` | `2.2u` |
| `--shadow` | `5px 5px 0 var(--ink)` | `0.5u 0.5u 0 var(--ink)` |
| `--shadow-s` | `2px 2px 0 var(--ink)` | `0.2u 0.2u 0 var(--ink)` |

- Stisk tlačítka: `transform: translate(3px,3px)` + `--shadow-s` (tlačítko „zamáčkneš do papíru“).
- Rastr: `body::before`, `background-image: radial-gradient(var(--ink) 1px, transparent 1.3px); background-size: 14px 14px; opacity: .06; pointer-events: none`.

### 2.4 Pohyb

| Token | Hodnota | Použití |
|---|---|---|
| `--ease-pop` | `cubic-bezier(.34,1.56,.64,1)` | příchod prvků, samolepky |
| `--ease-out` | `cubic-bezier(.2,.8,.2,1)` | přesuny, řazení |
| `--t-fast` | `120ms` | stisk |
| `--t-med` | `280ms` | příchod prvku |
| `--t-slow` | `600ms` | přeřazení tabulky, count-up |

- Příchod prvku: scale 0.6 -> 1 + rotace z ±8° na cílovou, `--ease-pop`. Seznamy se kaskádují po 60 ms.
- Změna fáze: stará obrazovka zmizí hned, nová „přiletí“ (žádný crossfade delší než 150 ms – nesmí zdržovat odpočet).
- Odpočet: posledních 5 s číslo pulzuje (scale 1 -> 1.15) každou sekundu a zčervená na `--a1`.
- Count-up bodů: 600 ms.
- Konfety: vlastní canvas, obdélníčky v barvách `--a1..--a4` + `--pink`, 2–3 s. Žádná knihovna.
- `prefers-reduced-motion: reduce` -> bez rotací, pulzů a konfet, jen okamžité změny.

### 2.5 Zvuk a haptika

- Jen na TV (admin). Syntetizované přes WebAudio, žádné soubory. Soubor `js/admin/sound.js`.
- Zvuky: hráč se připojil (krátké „plop“), začátek odpovídání (vzestupné dvoutóní), tik v posledních 5 s, reveal (úder + akord), finále (krátká fanfára).
- `AudioContext` se odemkne prvním klikem admina (login / START). Klávesa `M` a ikona 🔊/🔇 v rohu přepíná ztlumení, pamatuje se v `localStorage` (`kviz.muted`).
- Mobil: bez zvuku. `navigator.vibrate(30)` při odeslání odpovědi, `vibrate([40,60,40])` při správné (kde to prohlížeč umí, jinak nic).

## 3. Sdílené komponenty

Třídy v `wwwroot/css/base.css`:

| Třída | Popis |
|---|---|
| `.btn` | Tlačítko: obrys, `--r-m`, `--shadow`, váha 800. Varianty `.btn--primary` (pozadí `--pink`), `.btn--ghost` (pozadí `--paper`), `.btn--danger` (pozadí `--a1`, bílý text). Stav `:active` zamáčknutí, `:disabled` opacity .45 bez stínu. |
| `.sticker` | Pootočený štítek: obrys, `--r-s`, `--shadow-s`, pozadí `--pink` nebo `--white`. Modifikátory `.sticker--l` (−3°), `.sticker--r` (+3°). |
| `.num` | Kroužek s číslicí: bílý, obrys, černá číslice 800. |
| `.ans` + `.ans--1..4` | Dlaždice odpovědi: pozadí `--aN`, text `--aN-fg`, obrys, stín. Stavy: `.is-dim` (opacity .3, grayscale .6, bez stínu), `.is-correct` (scale 1.06, rotace −1,5°, pulzující stín), `.is-chosen` (vnitřní bílý rámeček 4 px). |
| `.avatar` + `.avatar--0..7` | Kolečko s emoji, pozadí `--avN`, obrys. `.is-off` = odpojený (grayscale, opacity .5, čárkovaný obrys). |
| `.card` | Panel: pozadí `--white`, obrys, `--r-l`, `--shadow`. |
| `.input` | Textové pole: bílé, obrys, `--r-m`, vnitřní stín žádný, focus = stín `--shadow` v `--pink`. |

## 4. Admin / TV obrazovky

### 4.1 Plátno

- Herní obrazovky (lobby až finále) se kreslí do **plátna 16:9** vycentrovaného v okně, zbytek je `--paper`.
- `--u: min(1vw, 1.7778vh)`; plátno má `width: 100u; height: 56.25u`. Všechny rozměry uvnitř v `calc(var(--u) * N)`. Výsledek: stejné proporce na jakémkoli rozlišení, nic neteče.
- Login a dashboard jsou běžné responzivní stránky (px), používají se na notebooku.
- Trvalá lišta hry (nahoře, výška 5u): vlevo název kvízu + `Otázka 3/10`, vpravo malé ovládání admina: `Dál ▸` (Space; s debounce proti dvojstisku, viz `03` §10.2), `Ukončit hru`, 🔊, ⛶ (fullscreen, klávesa `F`). Ovládání je nenápadné (ghost, 1,3u), po 3 s bez pohybu myši zprůhlední na 25 %.
- „Ukončit hru“ je dvoukrokové bez `confirm()`: po kliku se na 3 s změní na „Fakt ukončit?“ (`.btn--danger`), druhý klik provede.
- Při ztrátě spojení: pruh nahoře „Spojení se ztratilo, zkouším to znovu…“.

### 4.2 Login (`data-screen="login"`)

```
┌──────────────────────────────────────────────┐
│                                              │
│              K V Í Z   (logo, pootočené)     │
│        „Vstup jen pro kvízmastera“           │
│                                              │
│        ┌────────────────────────────┐        │
│        │ ••••••••••  (token)        │        │
│        └────────────────────────────┘        │
│        [        Pustit mě dál        ]       │
│        Špatný token. Zkus to bez piva.       │  <- jen při chybě
└──────────────────────────────────────────────┘
```
- Pole typu `password`, Enter odesílá. Chyba: pole se zatřese (shake 300 ms).

### 4.3 Dashboard (`data-screen="dashboard"`, fáze `none`)

```
┌──────────────────────────────────────────────────────────────┐
│ KVÍZ                                            [Odhlásit]   │
│ Co dneska hrajeme?                                           │
│                                                              │
│ ┌────────────────────┐ ┌────────────────────┐ ┌───────────┐  │
│ │ Na zdraví!         │ │ Česko k nevíře     │ │ Rozbitý   │  │
│ │ Kvíz o pití…       │ │ Bizarní fakta…     │ │ ⚠ chyba:  │  │
│ │ 10 otázek · ~9 min │ │ 10 otázek · ~9 min │ │ otázka 3… │  │
│ │ [   Spustit   ]    │ │ [   Spustit   ]    │ │ (disabled)│  │
│ └────────────────────┘ └────────────────────┘ └───────────┘  │
└──────────────────────────────────────────────────────────────┘
```
- Mřížka karet `repeat(auto-fill, minmax(280px, 1fr))`. Karty jsou střídavě pootočené o ±1°, hover narovná a zvedne stín.
- Odhad délky: `questionCount × 55 s`, zaokrouhleno na minuty.
- Prázdný stav: „Žádné kvízy. Nahraj nějaký do `data/kvizy/` a obnov stránku.“
- Nevalidní kvíz: karta `--paper-2`, text chyby, bez tlačítka.

### 4.4 Lobby (fáze `lobby`)

```
┌────────────────────────────────────────────────────────────────────────┐
│ Na zdraví! · 10 otázek                              [Zrušit] 🔊 ⛶     │
├───────────────────────────────────┬────────────────────────────────────┤
│                                   │  Kdo hraje (3/8)                   │
│   ┌───────────────────────┐       │  ┌──────────┐ ┌──────────┐         │
│   │                       │       │  │🍺 Pepa  ✕│ │🍷 Jana  ✕│         │
│   │        QR KÓD         │       │  └──────────┘ └──────────┘         │
│   │       (30u × 30u)     │       │  ┌──────────┐ ┌ ─ ─ ─ ─ ─┐         │
│   │                       │       │  │🍸 Kuba  ✕│   volno                │
│   └───────────────────────┘       │  └──────────┘ └ ─ ─ ─ ─ ─┘         │
│   Namiř foťák, nebo běž na:       │   … 8 slotů ve 2 sloupcích          │
│   kviz.example.org/run/           │                                    │
│   M3DW HG67   (kód 5u, mezera     │  ┌──────────────────────────────┐  │
│                uprostřed jen      │  │           START              │  │
│                vizuálně)          │  └──────────────────────────────┘  │
│                                   │  Čekáme na první odvážlivce…       │
└───────────────────────────────────┴────────────────────────────────────┘
```
- Levá polovina: QR na bílé kartě s obrysem a stínem, pootočená o −2°. QR černý na bílém, tichá zóna 4 moduly. Pod ním URL bez `https://`, kód zvlášť velký (5u, 800, `letter-spacing: .08em`).
- Pravá polovina: 8 slotů (2 × 4). Obsazený slot = `.avatar` + přezdívka (2,2u), přiletí s `--ease-pop` + zvuk. Volný slot = čárkovaný obrys. Odpojený hráč = `.is-off`. `✕` (vyhodit) se ukáže na hover.
- START: `.btn--primary`, výška 7u, text 3,4u. Disabled bez hráčů.
- Text pod tlačítkem podle počtu: 0 -> „Čekáme na první odvážlivce…“, 1 -> „Jeden hráč je taky kvíz. Smutný, ale kvíz.“, 2–7 -> „Až budete všichni, mačkej START.“, 8 -> „Plno! Víc se nás nevejde.“

### 4.5 Otázka – čtení (fáze `question`)

```
┌────────────────────────────────────────────────────────────────────────┐
│ Na zdraví!  ·  Otázka 3/10                          Dál ▸  Ukončit 🔊 │
├────────────────────────────────────────────────────────────────────────┤
│  ▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓░░░░░░░░░░░░   (ubíhající „doutnák“, 1u)       │
│                                                                        │
│        Která země vypije nejvíc piva                                   │
│        na hlavu na světě?               ┌───────────────┐              │
│        (3,6u, 800, max. 60u šířka)      │   obrázek     │  <- jen když │
│                                         │  (max 34×30u) │     je       │
│                                         └───────────────┘              │
│                                                                        │
│  ┌─①──────────┐ ┌─②──────────┐ ┌─③──────────┐ ┌─④──────────┐           │
│  │    ???     │ │    ???     │ │    ???     │ │    ???     │  (nízké   │
│  └────────────┘ └────────────┘ └────────────┘ └────────────┘   4u, dim)│
└────────────────────────────────────────────────────────────────────────┘
```
- Bez obrázku je text otázky vycentrovaný přes celou šířku. S obrázkem: text vlevo (55u), obrázek vpravo v kartě s obrysem, pootočený +1,5°, `object-fit: contain`.
- Dole čtyři nízké zavřené dlaždice v barvách s čísly a „???“ – připomínají, co přijde.
- Doutnák nahoře ubíhá zleva doprava podle `deadline`.

### 4.6 Odpovídání (fáze `answering`)

```
┌────────────────────────────────────────────────────────────────────────┐
│ Na zdraví!  ·  Otázka 3/10                          Dál ▸  Ukončit 🔊 │
├────────────────────────────────────────────────────────────────────────┤
│   Která země vypije nejvíc piva na hlavu na světě?          ╭──────╮   │
│   (2,9u; s obrázkem je obrázek malý 14×12u vpravo od textu) │  17  │   │
│                                                             ╰──────╯   │
│  ┌─────────────────────────────────┐ ┌─────────────────────────────────┐
│  │ ①  Německo                      │ │ ②  Česko                        │
│  │                       (13u výška)│ │                                 │
│  └─────────────────────────────────┘ └─────────────────────────────────┘
│  ┌─────────────────────────────────┐ ┌─────────────────────────────────┐
│  │ ③  Irsko                        │ │ ④  Rakousko                     │
│  └─────────────────────────────────┘ └─────────────────────────────────┘
│                                                                        │
│  Odpovězeno 3/6    🍺✓  🍷✓  🍸…  🍹✓  🥃…  🍾…                         │
└────────────────────────────────────────────────────────────────────────┘
```
- Dlaždice se při vstupu „otočí“ (flip 280 ms, kaskáda 60 ms) + zvuk.
- Odpočet: kruh 9u vpravo nahoře, číslo 6u, obvod ubývá. Posledních 5 s pulz + tik + barva `--a1`.
- Spodní pruh: avatary všech hráčů; kdo odpověděl, povyskočí a dostane `✓` odznak; odpojený je `.is-off`. Neukazuje se, co kdo zvolil.

### 4.7 Reveal (fáze `reveal`)

- Stejné rozložení jako 4.6, odpočet zmizí.
- Správná dlaždice: `.is-correct` + růžová samolepka „SPRÁVNĚ“ v rohu. Ostatní `.is-dim`.
- V každé dlaždici vpravo dole avatary hráčů, kteří ji zvolili (1,8u, překryv), a počet.
- Spodní pruh: „Trefili se 2 ze 6.“ Speciální texty: všichni -> „Všichni správně. Podezřelé.“, nikdo -> „Nikdo. To se nestydíte?“
- Zvuk reveal.

### 4.8 Score meziscreen (fáze `scores`)

```
┌────────────────────────────────────────────────────────────────────────┐
│ Na zdraví!  ·  Po otázce 3/10                       Dál ▸  Ukončit 🔊 │ 5u
├───────────────────────────────────┬────────────────────────────────────┤
│  TOHLE KOLO                       │  CELKEM                            │ 4u
│ ┌───────────────────────────────┐ │ ┌────────────────────────────────┐ │
│ │ 🍷 Jana          🔥3   +184   │ │ │ 1. 🍷 Jana            612  ▲1 │ │ 4,6u
│ ├───────────────────────────────┤ │ ├────────────────────────────────┤ │
│ │ 🍺 Pepa          🔥2   +120   │ │ │ 2. 🍺 Pepa            540  ▼1 │ │
│ │ 🍹 Eva                 +64    │ │ │ 3. 🍹 Eva             301     │ │
│ │ 🍸 Kuba                  0    │ │ │ 4. 🍸 Kuba            180     │ │
│ │ …                             │ │ │ …                              │ │
│ └───────────────────────────────┘ │ └────────────────────────────────┘ │
│  (vždy 8 řádků po 4,6u + 0,5u mezera = 40,3u; nevyužité zůstanou prázdné)│
└────────────────────────────────────────────────────────────────────────┘
```
- **Rozpočet výšky** (plátno 56,25u): lišta 5u + nadpisy sloupců 4u + 8 × 4,6u + 7 × 0,5u = 49,3u, zbytek okraje. Řádek má pevnou výšku 4,6u bez ohledu na počet hráčů -> 8 se vejde vždy, nic se nescrolluje.
- Sloupce: každý 46u široký, mezera 4u.
- **Levý sloupec „TOHLE KOLO“**: seřazeno podle bodů za kolo sestupně. Řádek: avatar, přezdívka (2,2u, ellipsis), odznak série `🔥N` (růžová samolepka, jen když streak ≥ 2; title/menší text `+50 %`, `+100 %` …), body `+184` (2,6u, 800). Nula je `--ink-soft`. Kdo neodpověděl, má místo bodů „—“.
- **Pravý sloupec „CELKEM“**: staví se z `players` (všichni, i ten, kdo se připojil až během `reveal`/`scores`), seřazeno podle pořadí; `previousRank` se bere z `round`, kdo v `round` není, má `previousRank = rank` a v levém sloupci „—“. Řádek: pořadí `1.`, avatar, přezdívka, celkové body (count-up z předchozí hodnoty, 600 ms), změna pořadí `▲1` / `▼2` (podle `previousRank − rank`, při nule nic). První řádek má pozadí `--pink`.
- Animace: 0–0,6 s levý sloupec přiletí kaskádou; 0,8 s pravý sloupec se ukáže v **předchozím** pořadí; 1,6 s řádky se přeřadí na nové pořadí (FLIP přesun, `--t-slow`) a body dopočítají. Hráč, který kolo vyhrál, dostane krátký poskok.
- Tenký doutnák pod lištou ukazuje zbývající čas do další otázky.

### 4.9 Finále (fáze `finished`)

```
┌────────────────────────────────────────────────────────────────────────┐
│                         A JE TO!  (samolepka)                    🔊 ⛶ │
│                                                                        │
│                         🍷                                             │
│                        Jana                    4. 🍸 Kuba      980     │
│            🍺         ┌──────┐                 5. 🥃 Míra      720     │
│           Pepa        │      │      🍹         6. 🍾 Ivo       410     │
│         ┌──────┐      │  1.  │     Eva         7. ☕ Dan       300     │
│         │  2.  │      │ 2140 │   ┌──────┐      8. 🧃 Ota       150     │
│         │ 1870 │      │      │   │  3.  │                              │
│         │      │      │      │   │ 1320 │    Nejdelší série: Jana (6×) │
│         └──────┘      └──────┘   └──────┘    Nejvíc správně: Pepa (8)  │
│                                                                        │
│                         [     Domů     ]                               │
└────────────────────────────────────────────────────────────────────────┘
```
- Pódium vlevo (60u): bedny v barvách `--gold` (1.), `--a2` (2.), `--a1` (3.), výšky 22u / 16u / 12u. Vyjíždějí zdola v pořadí 3. -> 2. -> 1. po 700 ms, na každé avatar (6u) + přezdívka + body. Po dojetí první bedny konfety + fanfára.
- Méně než 3 hráči: chybějící bedny se nekreslí.
- Vpravo (34u): místa 4–8 jako řádky (3,6u). Pod nimi dvě „ceny“ jako samolepky: „Nejdelší série: {nick} ({bestStreak}×)“ a „Nejvíc správně: {nick} ({correctCount})“ (při shodě první podle pořadí).
- Při shodě bodů mají hráči stejné číslo pořadí, na bedny jdou podle pořadí v seznamu.
- „Domů“: `.btn--primary`, 6u vysoké. Jediný způsob, jak finále opustit.

## 5. Mobil (hráč), na výšku

Obecně:
- `100dvh`, žádný scroll v herních stavech, `user-select: none`, `touch-action: manipulation`, `viewport-fit=cover` + `env(safe-area-inset-*)`.
- Horní lišta 48 px ve hře: vlevo `.avatar` + přezdívka, vpravo celkové body (`1 240 b.`). V lobby a joinu není.
- Pruh spojení: při `reconnecting` žlutý (`--gold`) pruh pod lištou „Hledám signál…“, po obnovení na 1 s „Zpátky ve hře“.
- Na šířku: překryv „Otoč mobil na výšku“ (jen CSS media query `orientation: landscape` a výška < 500 px).
- Wake lock: během hry držet obrazovku rozsvícenou (`navigator.wakeLock`, kde je).

### 5.1 Join (`data-screen="join"`)

```
┌──────────────────────┐
│                      │
│     K V Í Z          │  logo-samolepka, −3°
│  Na zdraví!          │  název kvízu z PlayerPeek (do odpovědi nic)
│                      │
│  Jak ti máme říkat?  │
│ ┌──────────────────┐ │
│ │ Pepa             │ │  .input, maxlength 16, autofocus, předvyplněná
│ └──────────────────┘ │  poslední přezdívka
│ [   Jdu do toho    ] │  .btn--primary, výška 64 px
│                      │
│  Přezdívka je zabraná│  chyba (viz texty)
└──────────────────────┘
```

Chybové texty podle kódu chyby:

| error | text |
|---|---|
| `nickname_invalid` | „Přezdívka musí mít 1 až 16 znaků.“ |
| `nickname_taken` | „Tuhle přezdívku už někdo má. Buď originální.“ |
| `game_full` | „Je plno. Příště přijď dřív.“ |
| `game_over` | „Tahle hra už skončila.“ |
| `bad_code` | celá obrazovka: „Tahle hra neběží. Zkontroluj kód nebo naskenuj QR znovu.“ |
| vyhození (`kicked`) | „Kvízmaster tě vyhodil. Zkus slušnější přezdívku.“ |

### 5.2 Lobby (fáze `lobby`)

```
┌──────────────────────┐
│        🍺            │  můj avatar, 96 px, lehce se pohupuje
│       Pepa           │  36 px, 800
│  Jsi ve hře!         │
│  Sleduj velkou       │
│  obrazovku.          │
│                      │
│  Dál hrají:          │
│  🍷 Jana  🍸 Kuba    │  ostatní jako malé štítky, zalamují se
│  🍹 Eva              │
│                      │
│  Čeká se na start…   │  tři tečky animované
└──────────────────────┘
```

### 5.3 Čtení otázky (fáze `question`)

```
┌──────────────────────┐
│ 🍺 Pepa      1 240 b.│
├──────────────────────┤
│ Otázka 3/10          │
│ ▓▓▓▓▓▓▓▓▓░░░░░░░     │  doutnák
│                      │
│ Která země vypije    │  24–28 px, 800
│ nejvíc piva na hlavu │
│ na světě?            │
│                      │
│ ┌──────────────────┐ │  obrázek, pokud je (max 30 % výšky)
│ └──────────────────┘ │
│                      │
│ Připrav si palec…    │
└──────────────────────┘
```

### 5.4 Odpovídání (fáze `answering`, ještě neodpověděl)

```
┌──────────────────────┐
│ 🍺 Pepa      1 240 b.│  48 px
├──────────────────────┤
│ Která země vypije    │  oblast otázky: zbytek výšky (cca 1/3),
│ nejvíc piva na hlavu │  text 20 px (nad 120 znaků 16 px), vertikálně
│ na světě?            │  na střed, bez obrázku
│ ▓▓▓▓▓▓▓▓▓▓░░░░  17   │  doutnák 8 px + číslo
├──────────┬───────────┤
│    ①     │    ②      │
│ Německo  │  Česko    │  mřížka 2×2, výška přesně 62dvh,
│          │           │  mezera 10 px, okraj 10 px
├──────────┼───────────┤
│    ③     │    ④      │
│  Irsko   │ Rakousko  │
│          │           │
└──────────┴───────────┘
```
- Mřížka: `height: 62dvh; grid-template: 1fr 1fr / 1fr 1fr`. Každé tlačítko = `.ans.ans--N` přes celou buňku.
- V tlačítku: nahoře `.num` kroužek 56 px s číslicí (32 px), pod ním text odpovědi (16–18 px, 700, max 3 řádky, ellipsis). Dominantní je barva a číslice, text je pomocný.
- Dotyk: okamžitě vizuální zamáčknutí + vibrace, odpověď se odesílá na `pointerdown`/`click` bez potvrzení. Po prvním dotyku se všechna tlačítka zablokují.
- Posledních 5 s: doutnák zčervená, číslo pulzuje.

### 5.5 Odesláno (fáze `answering`, už odpověděl)

- Stejné rozložení. Zvolené tlačítko `.is-chosen` (bílý vnitřní rámeček, lehce zvětšené), ostatní `.is-dim`.
- V oblasti otázky se text vymění za samolepku „ODESLÁNO“ a náhodnou hlášku (vyber při odeslání, pak neměň):
  „Teď už jen doufat.“ / „Odvážná volba.“ / „Uvidíme, uvidíme…“ / „Rychlost není všechno. Ale skoro.“ / „Držíme palce. Ten, co mačkal.“
- Odpověď hráče, který se vrátil po reconnectu, se obnoví ze `me.choice`. Právě ťuknutá volba platí lokálně hned a starší `state` s `me.choice: null` ji nesmí vrátit zpět (`03` §10.2).

### 5.6 Výsledek kola (fáze `reveal`)

Správně:
```
┌──────────────────────┐
│ 🍺 Pepa      1 424 b.│
├──────────────────────┤
│                      │  pozadí --paper, konfety
│      SPRÁVNĚ!        │  růžová samolepka, 36 px, −4°
│                      │
│       +184           │  64 px, 800, count-up
│       bodů           │
│                      │
│   🔥 3 v řadě        │  jen při streak ≥ 2
│   bonus +100 %       │
│                      │
│  ② Česko             │  správná odpověď v její barvě
└──────────────────────┘
```
Špatně / nic:
```
┌──────────────────────┐
│                      │  pozadí --ink, text --paper
│       VEDLE          │  (nebo „NESTIHL(A) JSI“ když choice = null)
│        0 bodů        │
│  Série je v háji.    │  jen když před tím měl streak ≥ 2
│                      │
│  Správně bylo:       │
│  ② Česko             │  dlaždice v barvě odpovědi
└──────────────────────┘
```
- Hlášky pod výsledkem (náhodně): správně – „Bystrá hlava.“ / „To sis tipnul(a), přiznej se.“ / „Takhle se to dělá.“; špatně – „Stane se i lepším.“ / „Příště. Možná.“ / „Aspoň máš co pít.“
- Hráč, který se připojil až během `reveal`/`scores` a v `round` není: neutrální obrazovka „Naskakuješ v další otázce.“

### 5.7 Průběžné pořadí (fáze `scores`)

```
┌──────────────────────┐
│ 🍺 Pepa      1 424 b.│
├──────────────────────┤
│                      │
│        2.            │  96 px, 800, v kroužku-samolepce
│       místo          │
│     ▲ o 1 nahoru     │  podle previousRank − rank; při nule nic
│                      │
│   1 424 bodů         │
│   Na Janu ti chybí   │  hráč těsně nade mnou a rozdíl bodů;
│   188 bodů.          │  pro 1. místo: „Vedeš! Nezakřikni to.“
│                      │
│  Další otázka za 6…  │  po poslední otázce: „Vyhlášení za 6…“
└──────────────────────┘
```

### 5.8 Finále (fáze `finished`)

- 1. místo: 🏆 + „VYHRÁL(A) JSI!“ + konfety. 2.–3.: 🥈/🥉 + „Bedna!“. 4.+: „{N}. místo“ + „Účast se taky počítá. Prý.“
- Pod tím: body, „Správně {correctCount} z {questionCount}“, „Nejdelší série {bestStreak}×“.
- Dole malým: „Díky za hru. Sleduj velkou obrazovku.“

### 5.9 Konec (`data-screen="ended"`, fáze `none` po hře)

- „Hra skončila. Díky, že jsi hrál(a)!“ + tlačítko „Zadat jiný kód“ (-> `/`).

### 5.10 Landing `/`

- Logo, pole na 8místný kód (velká písmena, automaticky uppercase), tlačítko „Připojit“ -> `/run/{CODE}`. Dole nenápadný odkaz „Jsem kvízmaster“ -> `/admin`.

## 6. Přístupnost a robustnost

- Kontrast textu na barvách: bílá na `--a1/--a2/--a3/--a4`, tuš na `--gold`.
- Dotykové cíle na mobilu ≥ 56 px.
- Přezdívky a texty kvízu se do DOM vkládají **jen přes `textContent`** (nikdy `innerHTML`).
- Dlouhé texty: přezdívka ellipsis na 1 řádku; text odpovědi max 3 řádky; text otázky zmenšení podle délky (viz 2.2). Limity délek hlídá validace kvízu (otázka ≤ 200, odpověď ≤ 60 znaků).
- Všechny interaktivní prvky a klíčové texty mají `data-testid` podle `03-architektura.md` §9.
