# Kvíz

Party kvíz pro až 64 hráčů. Moderátor pouští hru na televizi nebo projektoru, hráči odpovídají z mobilů. Žádná registrace, žádná databáze, jeden kontejner.

- Backend: ASP.NET Core (.NET 10, minimal API) + SignalR, stav hry v paměti, jedna hra najednou.
- Frontend: statické HTML + vanilla JS (ES moduly), bez build kroku.
- Kvízy: složky s `quiz.json` v `data/kvizy/`, přidávají se bez restartu.

## Jak se hraje

1. Moderátor otevře `/admin` na počítači připojeném k TV a přihlásí se admin tokenem.
2. Na dashboardu vybere kvíz a spustí ho. Vznikne hra se 4písmenným kódem, na TV je adresa `…/run/<KÓD>` a QR kód.
3. Hráči naskenují QR (nebo otevřou `/` a zadají kód), vyplní přezdívku a čekají v lobby. Max. 64 hráčů, další se dají připojit i během hry. U dvojjazyčného kvízu si hráč na mobilu přepne jazyk (CZ/EN).
4. Moderátor dá START. Každá otázka pak běží sama:
   - **otázka** (10 s) – jen text otázky, případně obrázek;
   - **odpovídání** (30 s) – 4 možnosti (na mobilu velká tlačítka 2×2), u otázky ANO/NE dvě (červené NE s křížkem, zelené ANO s kolečkem); končí dřív, když odpoví všichni připojení;
   - **odhalení** (3 s) – správná odpověď a rozložení hlasů;
   - **průběžné skóre** (10 s) – body za kolo a celkové pořadí, top 8 velkým písmem, zbytek malým; po poslední otázce se vynechá.
5. Po odhalení poslední odpovědi rovnou finále s pódiem. Tlačítko „Domů“ hru zavře.

Moderátor může fázi přeskočit (tlačítko „Dál“ nebo mezerník) nebo hru ukončit předčasně. `F` přepíná celou obrazovku, `M` zvuk. Když se hráči zamkne mobil nebo spadne wifi, po návratu naskočí zpátky se stejným skóre.

Časy fází jdou změnit v konfiguraci, čas na otázku a odpověď i u jednotlivé otázky.

Dvojjazyčný kvíz (třeba čeština + angličtina): TV ukazuje otázku i odpovědi v obou jazycích, mobil jen v jazyce, který si hráč vybral. Ve zvoleném jazyce jsou na mobilu i tlačítka a hlášky (texty v `js/play/texts.js`, čeština a angličtina; jiné jazyky kvízu dostanou anglické ovládání). Úvodní stránka pro zadání kódu zůstává česky.

## Rychlý start

### Lokálně (.NET 10 SDK)

```sh
dotnet run --project src/Kviz.Web
```

- Admin: `http://localhost:5080/admin`, token `dev` (prostředí Development).
- Kvízy se berou z `data/kvizy/`.
- Aby se připojily mobily ze stejné wifi, pusť server na všech rozhraních (`dotnet run --project src/Kviz.Web -- --urls http://0.0.0.0:5080`) a `/admin` otevři přes IP počítače, ne přes `localhost`. QR se skládá z adresy admin stránky.

### Docker lokálně

```sh
docker compose -f compose.local.yaml up -d --build
```

Admin na `http://localhost:9170/admin`, token `dev`, kvízy z `./data` (jen pro čtení).

### Docker produkčně

```sh
echo "KVIZ_ADMIN_TOKEN=$(openssl rand -hex 32)" > .env
chmod 600 .env
docker compose up -d --build
```

- `compose.yaml` publikuje port 9170 (v kontejneru 8080) a mountuje `./data` do `/app/data` jen pro čtení.
- Bez `KVIZ_ADMIN_TOKEN` compose odmítne start. Mimo Development aplikace nenastartuje s prázdným tokenem ani s defaultem `zmen-me`.
- Za reverzní proxy (HTTPS, WebSockety, IP klienta, health check `/healthz`) viz [docs/provoz.md](docs/provoz.md).

## Konfigurace

Standardní ASP.NET konfigurace: `appsettings.json`, env proměnné s `__` jako oddělovačem sekcí.

| Klíč / env proměnná | Default | Význam |
|---|---|---|
| `Admin:Token` / `Admin__Token` | `zmen-me` (Development: `dev`) | admin token |
| `Quiz:DataDir` / `Quiz__DataDir` | `data/kvizy` (Development: `../../data/kvizy`) | složka s kvízy, relativní cesta se počítá od content root |
| `Game:QuestionSeconds` | 10 | čtení otázky |
| `Game:AnswerSeconds` | 30 | čas na odpověď |
| `Game:RevealSeconds` | 3 | odhalení správné odpovědi |
| `Game:ScoresSeconds` | 10 | průběžné skóre |

Limit 64 hráčů je napevno. Lobby na TV začíná s 8 sloty a podle počtu hráčů zvětší mřížku na 16, 32 nebo 64.

## Formát kvízu

Kvíz = složka `data/kvizy/<slug>/` se souborem `quiz.json` (UTF-8) a volitelně obrázky. Slug musí odpovídat `^[a-z0-9][a-z0-9-]*$`, jiné složky se ignorují.

```json
{
  "title": "Na zdraví!",
  "description": "Otázky o pivu, víně a kocovině.",
  "questions": [
    {
      "text": "Z jaké rostliny se pálí pravá tequila?",
      "answers": ["Z kaktusu", "Z modré agáve", "Z aloe vera", "Z kukuřice"],
      "correctIndex": 1
    },
    {
      "text": "Delší otázka s obrázkem a vlastními časy",
      "image": "obrazek.jpg",
      "answers": ["A", "B", "C", "D"],
      "correctIndex": 0,
      "questionSeconds": 15,
      "answerSeconds": 45
    }
  ]
}
```

| Pole | Povinné | Pravidla |
|---|---|---|
| `title` | ano | max. 60 znaků |
| `description` | ne | max. 200 znaků |
| `questions` | ano | 1–50 otázek |
| `languages` | ne | 1–2 dvoupísmenné kódy malými písmeny, bez opakování, třeba `["cs", "en"]`; první je primární. Bez něj je kvíz jen `cs` |
| `type` | ne | `choice` (default, 4 odpovědi) nebo `yesno` (ANO/NE) |
| `text` | ano | max. 200 znaků; u vícejazyčného kvízu string (stejný ve všech jazycích) nebo objekt `{ "cs": "…", "en": "…" }` se všemi jazyky, limit platí pro každý jazyk |
| `answers` | jen `choice` | přesně 4, každá 1–60 znaků; položka je string nebo objekt s jazyky jako u `text`; pořadí se nemíchá |
| `correctIndex` | jen `choice` | 0–3, index do `answers` (0 = křížek, 1 = kolečko, 2 = čtvereček, 3 = trojúhelník) |
| `correct` | jen `yesno` | `true` = správně je ANO, `false` = NE; `answers` ani `correctIndex` otázka `yesno` nemá |
| `image` | ne | soubor ve složce kvízu, `.jpg .jpeg .png .webp .gif` |
| `questionSeconds`, `answerSeconds` | ne | 1–600, jinak default z konfigurace |

Dvojjazyčný kvíz s otázkou ANO/NE (celý příklad v `data/kvizy/test-cz-en/quiz.json`):

```json
{
  "title": "TEST CZ/EN",
  "languages": ["cs", "en"],
  "questions": [
    {
      "text": { "cs": "Jaké je hlavní město Česka?", "en": "What is the capital of Czechia?" },
      "answers": ["Brno", { "cs": "Praha", "en": "Prague" }, "Ostrava", { "cs": "Plzeň", "en": "Pilsen" }],
      "correctIndex": 1
    },
    {
      "type": "yesno",
      "text": { "cs": "Má pavouk osm nohou?", "en": "Does a spider have eight legs?" },
      "correct": true
    }
  ]
}
```

- `title` a `description` jsou vždy jen string (zobrazují se v primárním jazyce).
- Objekty s jazyky jsou povolené jen s `languages`. Bez něj je kvíz jednojazyčný a `text` i `answers` jsou obyčejné stringy.
- ANO/NE popisky doplní server podle jazyka: `cs` ANO/NE, `en` YES/NO, `sk` ÁNO/NIE, `de` JA/NEIN, `fr` OUI/NON, ostatní YES/NO.
- JSON smí obsahovat komentáře a trailing čárky, názvy polí nerozlišují velikost písmen.
- Kvíz, který neprojde validací, je na dashboardu vidět s chybou a nejde spustit.
- Změny na disku se projeví po obnovení dashboardu, restart není potřeba.
- `sources.md` vedle `quiz.json` aplikace nečte, je to dokumentace zdrojů pro fact-check.

Podrobnosti: [docs/03-architektura.md](docs/03-architektura.md) §4.

## Bodování

Počítá server ([src/Kviz.Web/Game/Scoring.cs](src/Kviz.Web/Game/Scoring.cs)):

- **Základ za správnou odpověď** = `max(10, round(100 × zbývající čas / limit))`. Okamžitá odpověď 100 bodů, v polovině času 50, minimum 10. Čas měří server od začátku odpovídání do přijetí odpovědi.
- **Špatná nebo žádná odpověď** = 0 bodů a série se nuluje.
- **Bonus za sérii** správných odpovědí v řadě: jednorázově 10 bodů × délka série, a to při sérii 3 a pak při každé pětce.

| Série | 1–2 | 3 | 4 | 5 | 6–9 | 10 | 15 | 20 | n (násobek 5) |
|---|---|---|---|---|---|---|---|---|---|
| Bonus | 0 | +30 | 0 | +50 | 0 | +100 | +150 | +200 | +10 × n |

Body = základ + bonus. Bonus je lineární a nenásobí základ, takže náskok jde dohnat. Shodné body = sdílené místo.

Celá pravidla včetně příkladu: [docs/01-zadani.md](docs/01-zadani.md) §4.

## Přiložené kvízy

Všechny jsou bez obrázků. Herní kvízy mají 25 otázek (vánoční 18) a zdroje k odpovědím v `sources.md`, testovací mají 5 krátkých otázek na rychlé vyzkoušení.

| Složka | Název | Otázek | Pozn. |
|---|---|---|---|
| `cesko-k-nevire` | Česko k nevíře | 25 | |
| `na-zdravi` | Na zdraví! | 25 | |
| `francie-1-bonjour` | Francie I: Bonjour! | 25 | |
| `francie-2-savoir-vivre` | Francie II: Savoir-vivre | 25 | |
| `francie-3-revoluce` | Francie III: Vive la révolution! | 25 | |
| `francie-4-na-ceste` | Francie IV: Tour po Francii | 25 | |
| `francie-5-k-nevire` | Francie V: Francie k nevíře | 25 | |
| `francie-6-znacky` | Francie VI: Značky a firmy | 25 | |
| `vanoce-1-ceske` | Vánoce I: České Vánoce / Czech Christmas | 18 | čeština + angličtina, 4× ANO/NE |
| `vanoce-2-slovanske` | Vánoce II: Slovanské Vánoce / Slavic Christmas | 18 | čeština + angličtina, 4× ANO/NE |
| `vanoce-3-evropa` | Vánoce III: Evropa / Christmas in Europe | 18 | čeština + angličtina, 4× ANO/NE |
| `vanoce-4-svet` | Vánoce IV: Svět a popkultura / World & Pop Culture | 18 | čeština + angličtina, 4× ANO/NE |
| `test` | TEST | 5 | testovací |
| `test-cz-en` | TEST CZ/EN | 5 | testovací, čeština + angličtina, 2× ANO/NE |

## Testy

```sh
dotnet test Kviz.slnx
```

Unit a integrační testy (xUnit): engine s `FakeTimeProvider`, bodování, REST API a SignalR hub přes `WebApplicationFactory`.

E2E (Playwright, Chromium; admin + 3 hráči odehrají celou hru):

```sh
cd tests/e2e
npm install && npx playwright install chromium
node run.mjs
```

Server si pustí sám na portu 5087. Při chybě ukládá screenshoty a log do `tests/e2e/artifacts/`. Víc v [tests/e2e/README.md](tests/e2e/README.md).

Boti pro ruční testování (Node 20+), simulovaný moderátor a hráči proti běžícímu serveru:

```sh
cd tools/bots && npm install
node bots.mjs host --url http://localhost:5080 --token dev --quiz na-zdravi --wait-players 3
node bots.mjs players --url http://localhost:5080 --code <KÓD> --count 3
node bots.mjs --help
```

## Struktura repa

```
src/Kviz.Web/           aplikace
  Api/                  REST endpointy, admin auth, rate limit
  Contracts/            sdílené typy (stav hry, kvíz, konfigurace)
  Game/                 herní engine a bodování
  Hubs/                 SignalR hub
  Quizzes/              načítání a validace kvízů z disku
  wwwroot/              admin (TV) a hráčský (mobil) frontend
data/kvizy/             kvízy
tests/Kviz.Tests/       xUnit testy
tests/e2e/              E2E test (Playwright)
tools/bots/             boti pro ruční testování
docs/                   zadání, design, architektura, provoz
Dockerfile, compose.yaml, compose.local.yaml
```

## Dokumentace

- [docs/01-zadani.md](docs/01-zadani.md) – pravidla hry, stavový automat, bodování, edge cases
- [docs/02-design.md](docs/02-design.md) – vizuální design obrazovek
- [docs/03-architektura.md](docs/03-architektura.md) – kontrakty: HTTP, SignalR, stav hry, formát kvízu
- [docs/provoz.md](docs/provoz.md) – provoz v Dockeru za reverzní proxy

## Licence

[MIT](LICENSE). Vendorované knihovny mají vlastní licence: SignalR klient (MIT), qrcode-generator (MIT), písmo Bricolage Grotesque (OFL-1.1), viz `src/Kviz.Web/wwwroot/vendor/VERSIONS.txt`.
