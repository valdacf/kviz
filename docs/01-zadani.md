# 01 – Zadání

Party kvíz pro max. 64 hráčů. Admin pustí kvíz na TV, hráči odpovídají z mobilů. Jedna instance, jedna hrací session, žádná databáze.

Tento dokument zpřesňuje původní stručné zadání vlastníka. Technické kontrakty jsou v `03-architektura.md`, vzhled v `02-design.md`.

## 1. Role

| Role | Zařízení | Co dělá |
|---|---|---|
| **Admin** | notebook / TV prohlížeč, 16:9 | Přihlásí se tokenem, vybere kvíz, založí session, startuje, může přeskočit fázi, ukončit hru, zavřít session. |
| **Velká obrazovka** | TV / projektor | Není samostatná role. Je to adminův prohlížeč (`/admin`) promítaný na TV. Všechny herní obrazovky admina jsou navržené pro čtení z dálky. Admin může mít otevřeno víc oken (TV + notebook), všechna ukazují totéž. |
| **Hráč** | mobil na výšku | Otevře `/run/{code}` (QR), zadá přezdívku, čeká v lobby, odpovídá, vidí svůj výsledek. Bez registrace. |

## 2. User flow

### Admin
1. `/admin` -> login obrazovka, zadá token. Špatný token -> chybová hláška, zůstává na loginu. Token se pamatuje v prohlížeči.
2. Dashboard: seznam kvízů z `./data/kvizy/` (název, popis, počet otázek). Rozbitý kvíz je vidět s chybou a nejde spustit.
3. Klik „Spustit“ -> vznikne session s náhodným kódem (4 písmena bez I a O) -> **lobby**: URL `https://kviz.example.org/run/MDWH`, velký QR kód, seznam připojených hráčů (živě). V lobby jde hráče vyhodit a session zrušit.
4. „START“ (aspoň 1 hráč) -> běží otázky. Server řídí časování sám, admin nemusí na nic klikat.
5. Kdykoli během hry: „Dál“ (přeskočí aktuální fázi) a „Ukončit hru“ (skočí rovnou na finále s aktuálním skóre).
6. Po poslední otázce **finále** s pódiem. Visí, dokud admin neklikne „Domů“ -> session se zavře, dashboard.

### Hráč
1. Naskenuje QR / otevře URL -> **join**: přezdívka + „Jdu do toho“.
2. **Lobby**: vidí sebe a ostatní, čeká na start.
3. Každá otázka: čtení otázky -> odpovídání (text otázky + 4 velká tlačítka 2×2, u otázky ANO/NE 2 tlačítka) -> „odesláno“ -> výsledek kola (správně/špatně, body, série) -> průběžné pořadí.
4. **Finále**: svoje umístění a body. Po zavření session adminem: „Hra skončila“.
5. **Jazyk** (jen u vícejazyčného kvízu): přepínač CZ/EN na obrazovce s přezdívkou, v lobby a v horní liště během hry. Jazyky kvízu zná klient z `PlayerPeek` (`languages`). Výchozí je jazyk prohlížeče, když ho kvíz má, jinak primární jazyk kvízu; volba se pamatuje v `localStorage["kviz.lang"]`. Ve zvoleném jazyce jsou otázky, odpovědi i ovládání mobilu (`js/play/texts.js`: cs, ostatní jazyky dostanou angličtinu).

### Vícejazyčný kvíz a otázky ANO/NE
- Kvíz může mít 1–2 jazyky (`languages` v `quiz.json`, první = primární). Server posílá všem všechny jazyky, výběr jazyka je čistě na klientovi.
- TV ukazuje otázku i odpovědi v obou jazycích: primární velký, druhý menší pod ním. Dashboard u vícejazyčného kvízu ukazuje „CZ/EN“.
- Otázka ANO/NE (`"type": "yesno"`) má 2 odpovědi: index 0 = NE (červená, křížek), index 1 = ANO (zelená, kolečko). Popisky doplní server podle jazyka. Bodování je stejné jako u otázky se 4 odpověďmi.
- Formát: `03-architektura.md` §4.

## 3. Stavový automat

```
            CreateSession            Start (>=1 hráč)
  none ───────────────────► lobby ───────────────────► question ◄───────────────┐
   ▲                          │                           │ questionSeconds (10) │
   │ CloseSession             │ CloseSession              ▼                      │
   │ (z libovolné fáze)       ▼                        answering                 │
   │                         none                         │ answerSeconds (30)   │
   │                                                      │ NEBO odpověděli      │
   │                                                      │ všichni připojení    │
   │                                                      ▼                      │
   │                                                    reveal  (3 s)            │
   │                                                      ▼                      │
   │                                                    scores  (10 s) ──────────┘ další otázka
   │                                                      │ po poslední otázce
   │                 CloseSession („Domů“)                ▼
   └──────────────────────────────────────────────── finished  (visí)
```

| Fáze | Trvání | Co se děje | Konec fáze |
|---|---|---|---|
| `none` | – | Neběží žádná session. | `CreateSession` |
| `lobby` | neomezeně | Hráči se připojují. | `Start` / `CloseSession` |
| `question` | `questionSeconds` otázky, jinak default **10 s** | Vidět je jen text otázky (a obrázek). Odpovědi klienti ještě **nemají**. | časovač / `Skip` |
| `answering` | `answerSeconds` otázky, jinak default **30 s** | Zobrazí se 4 odpovědi (u ANO/NE 2), běží odpočet, hráči odpovídají. | časovač / všichni připojení odpověděli / `Skip` |
| `reveal` | **3 s** | Zvýrazní se správná odpověď. V tomto okamžiku se spočítají body. | časovač / `Skip` |
| `scores` | **10 s** | Meziscreen: vlevo body za toto kolo, vpravo celkové pořadí. | časovač / `Skip` -> další `question`; po poslední otázce se `scores` vynechá |
| `finished` | neomezeně | Finále s pódiem. | `CloseSession` |

- Všechny časovače běží na serveru. Klient jen zobrazuje odpočet podle `deadline`.
- Defaulty (10 / 30 / 3 / 10 s) jsou v konfiguraci, `questionSeconds` a `answerSeconds` jdou přepsat u jednotlivé otázky.
- `Skip` se chová přesně jako vypršení časovače dané fáze.
- `FinishNow` („Ukončit hru“) z `question`/`answering`: rozehraná otázka se nezapočítá. Z `reveal`/`scores`: body kola už započítané jsou. Vždy -> `finished`.
- Po poslední otázce proběhne `reveal` a hned po něm `finished` (`scores` se vynechá).

## 4. Bodování

Čistá funkce, počítá server v okamžiku přechodu `answering` -> `reveal`.

### 4.1 Základ (rychlost)
- `limit` = délka fáze `answering` dané otázky (ms).
- `elapsed` = čas od začátku fáze `answering` do **přijetí odpovědi serverem** (ms), oříznuto do `[0, limit]`.
- Správná odpověď: `base = max(10, round(100 × (limit − elapsed) / limit))`.
- Špatná odpověď nebo žádná: `base = 0`.
- `round` = na celé číslo, polovina od nuly (`MidpointRounding.AwayFromZero`).

Tedy okamžitá odpověď = 100, v polovině času = 50, v posledních 10 % času = 10.

### 4.2 Série (streak)
- `streak` = počet správných odpovědí v řadě **včetně aktuální**. Špatná / žádná odpověď streak nuluje.
- Bonus v bodech, jednorázově za dosažení série: `bonus = 10 × streak`, když `streak == 3` nebo `streak ≥ 5` a dělitelný 5; jinak 0.

| streak | 1–2 | 3 | 4 | 5 | 6–9 | 10 | 15 | 20 | 25 | n (násobek 5) |
|---|---|---|---|---|---|---|---|---|---|---|
| `bonus` | 0 | 30 | 0 | 50 | 0 | 100 | 150 | 200 | 250 | 10 × n |

- `points = base + bonus`. Bonus nenásobí základ: dřívější procentní násobek dával rozjetému hráči náskok, který nešel dohnat; teď je růst lineární.
- Maximum za 10 otázek = 10 × 100 + 30 + 50 + 100 = **1180**.
- Hráč, který se připojil později, začíná se streakem 0 a 0 body.
- Otázka nezapočítaná kvůli `FinishNow` streak nemění.

### 4.3 Příklad (limit 30 s)

| Otázka | Odpověď | elapsed | base | streak | bonus | body | celkem |
|---|---|---|---|---|---|---|---|
| 1 | správně | 3,0 s | round(90,0) = 90 | 1 | 0 | 90 | 90 |
| 2 | správně | 15,0 s | 50 | 2 | 0 | 50 | 140 |
| 3 | správně | 28,5 s | round(5,0) = 5 -> min **10** | 3 | +30 | 40 | 180 |
| 4 | správně | 6,0 s | 80 | 4 | 0 | 80 | 260 |
| 5 | správně | 12,4 s | round(58,67) = 59 | 5 | +50 | **109** | 369 |
| 6 | špatně | 2,0 s | 0 | 0 | – | 0 | 369 |
| 7 | správně | 0,9 s | round(97,0) = 97 | 1 | 0 | 97 | 466 |
| 8 | nic | – | 0 | 0 | – | 0 | 466 |

### 4.4 Pořadí
- Řadí se podle `total` sestupně, při shodě podle pořadí připojení (dřív připojený výš).
- `rank` = 1 + počet hráčů s ostře vyšším `total` (shodné body = sdílené místo).

## 5. Edge cases

| Situace | Chování |
|---|---|
| **Reconnect hráče** (zamčený mobil, výpadek wifi, reload stránky) | Hráč má `playerId` + `secret` v `localStorage`. Po obnovení spojení / návratu stránky do popředí se klient sám znovu přihlásí a dostane aktuální snapshot stavu. Skóre, streak i už odeslaná odpověď zůstávají. Pokud mezitím běží `answering` a neodpověděl, může odpovědět (čas mu běžel dál). |
| **Hráč je odpojený během otázky** | Nečeká se na něj: „odpověděli všichni“ se počítá jen z **připojených** hráčů. Odpojený bez odpovědi dostane 0 a nuluje se mu streak. Odpověď odeslaná před odpojením platí. |
| **Všichni připojení odpověděli** | Okamžitě `reveal`, nečeká se na časovač. Když není připojený nikdo, čeká se na časovač. |
| **Duplicitní přezdívka** | Porovnává se bez ohledu na velikost písmen, po ořezu mezer. Pokud hráč s tou přezdívkou je **připojený** -> chyba „přezdívka je zabraná“. Pokud je **odpojený** -> nový klient ho převezme (zůstane skóre, vydá se nový secret). Řeší to ztracený `localStorage` (jiný prohlížeč po naskenování QR). |
| **Přezdívka** | 1–16 znaků po ořezu, vícenásobné mezery se sloučí. Prázdná / delší -> chyba. |
| **Připojení po startu** | Povolené v kterékoli fázi kromě `finished`. Nový hráč má 0 bodů, streak 0, hraje od aktuální otázky (běží-li `answering`, může hned odpovědět). Ve `finished` -> chyba „hra už skončila“. |
| **Max. 64 hráčů** | 65. dostane chybu „je plno“. Převzetí odpojeného hráče se do limitu nepočítá. |
| **Vyhození hráče** | Jen v lobby. Hráč dostane zprávu a vrátí se na join s hláškou. |
| **Odpojení admina** | Hra běží dál (časovače jsou na serveru). Po návratu admin dostane snapshot a pokračuje. Lobby a finále čekají neomezeně. |
| **Jediná session** | Dokud session existuje (i ve `finished`), nejde založit další. Dashboard se zobrazuje jen ve fázi `none`; existuje-li session, admin po přihlášení skočí rovnou do ní. |
| **Předčasné ukončení** | `FinishNow` -> finále s aktuálním skóre. `CloseSession` -> session zmizí, hráči vidí „Hra skončila“. V lobby je jen „Zrušit“ (= `CloseSession`). |
| **Špatný / starý kód v URL** | Hráč vidí „Tahle hra neběží“. |
| **Restart serveru** | Session je pryč (stav je jen v paměti). Hráči i admin uvidí stav `none`. Akceptovaná ztráta. |
| **Dvojí odpověď** | Platí první. Další se odmítne. Odpověď nejde změnit. |
| **Odpověď po limitu / na jinou otázku** | Odmítne se (fáze už není `answering`, nebo nesedí index otázky). |
| **Anti-cheat** | Index správné odpovědi neopustí server před fází `reveal` (ani k adminovi). Texty odpovědí neodejdou před fází `answering`. `quiz.json` není dostupný přes HTTP. Čas měří jen server. Hráč během `answering` nevidí, co zvolili ostatní. |
| **Kvíz upravený na disku během hry** | Běžící session má vlastní kopii kvízu v paměti, změna se projeví až u další session. |

## 6. Akceptační kritéria

1. Admin se špatným tokenem neprojde, se správným vidí dashboard se všemi validními kvízy z `./data/kvizy/`.
2. Spuštění kvízu ukáže lobby s URL `…/run/<4 písmena>` a QR kódem, který na mobilu otevře stejnou URL.
3. Hráč po zadání přezdívky naskočí v lobby na TV do 1 s.
4. Po STARTu proběhne pro každou otázku `question` -> `answering` -> `reveal` -> `scores` (po poslední otázce bez `scores`) s časy podle kap. 3, bez zásahu admina.
5. Odpoví-li všichni připojení, `reveal` nastane okamžitě.
6. Body přesně odpovídají kap. 4 (unit testy včetně tabulky 4.3).
7. Score meziscreen má dva sloupce (kolo / celkem), top 8 velkým písmem, zbytek až do 64 hráčů malým; vše se vejde na 16:9 bez scrollu.
8. Na mobilu na výšku je při odpovídání text otázky nahoře a mřížka 2×2 tlačítek v dolních cca 2/3, s barvami a číslicemi 1–4 v kroužku.
9. Reload stránky hráče uprostřed hry ho vrátí do hry se stejným skóre, bez nového zadávání přezdívky.
10. V žádné zprávě hráči ani adminovi není `correctIndex` před fází `reveal` (ověřeno v E2E odposlechem WebSocketu).
11. Finále visí, „Domů“ vrátí admina na dashboard a jde spustit další kvíz.
12. Druhou session nejde založit, dokud první existuje.
13. Běží v Dockeru, kvízy se berou z volume `./data`, token jde přepsat env proměnnou.
14. `dotnet test` projde, E2E scénář (admin + 3 hráči, celá hra) projde.

## 7. Rozhodnutí a interpretace

Kde původní zadání mlčí nebo je nejednoznačné:

1. **„Percentuální rychlost“** = podíl zbývajícího času (100 × zbývá / limit), ne pořadí mezi hráči.
2. **Bonus za sérii** byl původně procentní („každá další +100 %“) a násobil základ. Nahrazen jednorázovým bonusem v bodech (3 -> 30, 5 -> 50, 10 -> 100, 15 -> 150 …), aby šel náskok rozjetého hráče dohnat.
3. **Po poslední otázce** proběhne i score meziscreen, pak finále.
4. **„Odpoví všichni přihlášení“** = všichni aktuálně připojení (odpojený mobil hru nebrzdí).
5. **Pozdní připojení povoleno** (někdo dorazí na párty později), až do finále.
6. **Přezdívka odpojeného hráče jde převzít** – pragmatická obrana proti ztracenému `localStorage`. Mezi kamarády zneužití neřeším.
7. **Navíc proti zadání**: tlačítka „Dál“ a „Ukončit hru“, vyhození hráče v lobby, zvuky na TV, rozložení odpovědí při revealu. Vše levné a pro párty praktické.
8. **Obrázek** se ukazuje na TV ve fázích `question` až `reveal`, na mobilu jen ve fázi `question` (při odpovídání má přednost velikost tlačítek).
9. **Odpovědi se nemíchají**, pořadí je jako v `quiz.json`.
10. **Ukázkové kvízy** jsou bez povinných obrázků (licence), formát obrázky podporuje.
11. **Session nemá timeout** – žije do `CloseSession` nebo restartu serveru.
