# 03 – Architektura a kontrakty

Technický popis aplikace: názvy, cesty, tvary JSON a signatury odpovídají kódu. Při změně kontraktu uprav i tento dokument.

## 1. Stack a principy

- **Backend**: ASP.NET Core (.NET 10, minimal API) + SignalR, jeden proces, jedna instance. Stav hry v paměti v singletonu `GameEngine`. Žádná DB, žádná ASP.NET autentizační schémata, žádné cookies.
- **Frontend**: statické soubory ve `wwwroot`, vanilla JS (ES moduly), **bez build kroku**, bez frameworku. Vendorované knihovny: SignalR klient, generátor QR, písmo.
- **Protokol hry = snapshoty.** Server po každé změně pošle každému klientovi kompletní stav (`state`) přizpůsobený jeho roli. Klient je čistá funkce `stav -> obrazovka`. Reconnect je stejná cesta jako běžný update. Snapshot se staví pro každého hráče zvlášť, takže při max. 64 hráčích jde o 64 snapshotů po ≤ 64 řádcích na změnu – pořád levné.
- **Čas a pravda jsou na serveru.** Klient dostává `deadline` + `serverNow` a jen kreslí odpočet.
- **Admin auth**: jeden fixní token z konfigurace. Posílá se v těle loginu, v hlavičce `Authorization: Bearer` u REST a jako argument `AdminAttach` u hubu.
- Testy: xUnit, engine přes `FakeTimeProvider`, server přes `WebApplicationFactory` + SignalR klient.

## 2. Struktura repa

```
Kviz.slnx
.gitignore
Dockerfile
.dockerignore
compose.yaml                    (produkční, token z .env)
compose.local.yaml              (lokální, token dev)
docs/
  01-zadani.md  02-design.md  03-architektura.md
  provoz.md
data/
  kvizy/
    <slug>/quiz.json
    <slug>/sources.md
    <slug>/*.jpg|png|webp|gif   (volitelně)
src/Kviz.Web/
  Kviz.Web.csproj
  Program.cs
  appsettings.json
  appsettings.Development.json
  Properties/launchSettings.json
  Contracts/                    (sdílené kontrakty)
    Phases.cs  ErrorCodes.cs  GameState.cs  Results.cs
    Quiz.cs  IQuizStore.cs  IGamePublisher.cs  Options.cs
  Game/
    GameEngine.cs  Scoring.cs  Session.cs
  Quizzes/
    FileQuizStore.cs
  Hubs/
    GameHub.cs  SignalRGamePublisher.cs
  Api/
    Endpoints.cs  AdminAuth.cs
  wwwroot/
    index.html
    play.html
    admin.html
    css/tokens.css  css/base.css  css/lang.css
    css/admin.css
    css/play.css
    js/shared/hub.js clock.js ui.js qr.js confetti.js lang.js
    js/admin/**
    js/play/**
    vendor/signalr.min.js  vendor/qrcode.js
    fonts/*.woff2
tests/Kviz.Tests/
  Kviz.Tests.csproj
  SmokeTests.cs
  Game/**
  Server/**
tools/bots/                     (Node skript: simulovaný host a hráči)
  package.json  bots.mjs
tests/e2e/
  package.json  run.mjs  data/kvizy/e2e-mini/…
```

- Namespace kořen `Kviz.Web`, podsložky = podnamespace (`Kviz.Web.Contracts`, `Kviz.Web.Game`, …).
- Jeden webový projekt, jeden testovací. Engine (`Game/`) nesmí referencovat nic z ASP.NET (jen `Contracts`, `TimeProvider`, `IOptions`).
- `Program.cs` končí `public partial class Program;` (kvůli `WebApplicationFactory<Program>`).

## 3. Konfigurace

`appsettings.json`:
```json
{
  "Admin": { "Token": "zmen-me" },
  "Game": { "QuestionSeconds": 10, "AnswerSeconds": 30, "RevealSeconds": 3, "ScoresSeconds": 10 },
  "Quiz": { "DataDir": "data/kvizy" }
}
```
`appsettings.Development.json`: `Admin:Token = "dev"`, `Quiz:DataDir = "../../data/kvizy"`.

- Env přepis standardně: `Admin__Token`, `Game__RevealSeconds`, `Quiz__DataDir` …
- `Quiz:DataDir` relativní se vztahuje ke `ContentRootPath`.
- `Contracts/Options.cs`: `AdminOptions { string Token }`, `GameOptions { int QuestionSeconds, AnswerSeconds, RevealSeconds, ScoresSeconds }`, `QuizOptions { string DataDir }` (třídy s `get; set;` a výše uvedenými defaulty). Limit hráčů **není konfigurovatelný**: `public const int MaxPlayers = 64;` v `GameOptions` (lobby na TV zvětšuje mřížku po krocích 8 -> 16 -> 32 -> 64 slotů).
- `launchSettings.json`: jeden profil `Kviz.Web`, `ASPNETCORE_ENVIRONMENT=Development`, `applicationUrl=http://localhost:5080`, `launchBrowser=false`.
- Produkce (Docker): port **8080** v kontejneru.
- Kontrola při startu: mimo prostředí `Development` aplikace **odmítne nastartovat**, když je `Admin:Token` prázdný nebo veřejný default `zmen-me` (`AdminAuth.EnsureConfigured`, výjimka zmiňuje `Admin__Token`). V kontejneru to znamená, že bez nastaveného `Admin__Token` neběží.

### Program.cs (kostra, finální)

Pořadí: options (`Configure<…>` pro 3 sekce) -> `AddSingleton(TimeProvider.System)` -> `AddSingleton<IGamePublisher, SignalRGamePublisher>()` -> `AddSingleton<GameEngine>()` -> `AddSingleton<IQuizStore, FileQuizStore>()` -> `AddKvizRateLimiter()` (politiky `login` a `quizzes`, §5.3) -> `AddSignalR(o => { o.KeepAliveInterval = 5 s; o.ClientTimeoutInterval = 15 s; })` -> build -> `AdminAuth.EnsureConfigured` (kontrola tokenu, §3) -> middleware s bezpečnostními hlavičkami (§5.3) -> `UseStaticFiles` (s `Cache-Control: no-cache` na všechno z `wwwroot`) -> stránky (§5.1, `GET` i `HEAD`, taky s `Cache-Control: no-cache`) -> `/healthz` (`GET` i `HEAD`) -> `UseRateLimiter()` -> `app.MapKvizApi()` (extension v `Api/Endpoints.cs`) -> `app.MapHub<GameHub>("/hub")`.

## 4. Formát kvízu

Kvíz = složka `<DataDir>/<slug>/` se souborem `quiz.json` (UTF-8) a volitelnými obrázky ve stejné složce. `slug` = název složky, musí odpovídat `^[a-z0-9][a-z0-9-]*$`; jiné složky (např. začínající `_` nebo `.`) se ignorují.

```json
{
  "title": "Na zdraví!",
  "description": "Deset otázek o pití. Střízlivost není podmínkou.",
  "questions": [
    {
      "text": "Která země vypije nejvíc piva na hlavu?",
      "image": "pivo.jpg",
      "answers": ["Německo", "Česko", "Irsko", "Rakousko"],
      "correctIndex": 1,
      "questionSeconds": 8,
      "answerSeconds": 45
    },
    {
      "text": "Otázka bez obrázku a s defaultními časy?",
      "answers": ["A", "B", "C", "D"],
      "correctIndex": 0
    }
  ]
}
```

Vícejazyčný kvíz s otázkou ANO/NE:
```json
{
  "title": "TEST CZ/EN",
  "languages": ["cs", "en"],
  "questions": [
    {
      "text": { "cs": "Kolik je 7 × 8?", "en": "What is 7 × 8?" },
      "answers": ["54", "56", "58", "64"],
      "correctIndex": 1
    },
    {
      "type": "yesno",
      "text": { "cs": "Leží Vídeň na Vltavě?", "en": "Does Vienna lie on the Vltava river?" },
      "correct": false
    }
  ]
}
```

| Pole | Typ | Povinné | Pravidla |
|---|---|---|---|
| `title` | string | ano | 1–60 znaků |
| `description` | string | ne (default `""`) | ≤ 200 znaků |
| `languages` | string[] | ne (default `["cs"]`) | 1–2 kódy `^[a-z]{2}$`, bez opakování; první = primární |
| `questions` | pole | ano | 1–50 položek |
| `questions[].type` | string | ne (default `choice`) | `choice` (4 odpovědi) nebo `yesno` (ANO/NE) |
| `questions[].text` | string \| objekt | ano | 1–200 znaků v každém jazyce; objekt `{ "<jazyk>": "…" }` jen s `languages` a se všemi jeho jazyky |
| `questions[].image` | string | ne | název souboru ve stejné složce, `^[A-Za-z0-9._-]+$`, přípona `.jpg .jpeg .png .webp .gif`, soubor musí existovat |
| `questions[].answers` | (string \| objekt)[4] | `choice` ano, `yesno` zakázané | přesně 4, každá 1–60 znaků v každém jazyce; položka string nebo objekt s jazyky jako u `text` |
| `questions[].correctIndex` | int | `choice` ano, `yesno` zakázané | **0–3, index do `answers` (0 = první = tlačítko „1“)** |
| `questions[].correct` | bool | `yesno` ano, `choice` zakázané | `true` = správně ANO, `false` = NE |
| `questions[].questionSeconds` | int | ne | 1–600; default `Game:QuestionSeconds` |
| `questions[].answerSeconds` | int | ne | 1–600; default `Game:AnswerSeconds` |

- Parsování: `System.Text.Json`, case-insensitive názvy, povolené komentáře a trailing čárky. Hodnoty `type` a kódy jazyků jsou case-sensitive.
- Nevalidní kvíz se v seznamu objeví s `valid: false` a česky psanou chybou (`"Otázka 3: musí mít přesně 4 odpovědi."`). Nejde spustit.
- **Jazyky**: string v `text` / `answers` platí pro všechny jazyky kvízu. `title` a `description` jsou vždy string. Bez `languages` je kvíz `["cs"]` a objekty s jazyky jsou chyba (`"Otázka 2: text má jazyk „cs“, ale kvíz nemá languages."`). Další chyby: `"Kvíz může mít nejvýš 2 jazyky (languages)."`, `"Jazyky (languages) se nesmí opakovat."`, `"Jazyk „Czech“ musí být dvoupísmenný kód, třeba cs nebo en."`, `"Seznam jazyků (languages) je prázdný."`, `"Otázka 1: text nemá překlad „en“."`, `"Otázka 1: text má jazyk „de“, který kvíz nemá v languages."`, `"Otázka 1: text (en) musí mít 1 až 200 znaků."`.
- **ANO/NE**: server vygeneruje 2 odpovědi, index 0 = NE (červená, křížek), index 1 = ANO (zelená, kolečko); `correct: true` -> `CorrectIndex = 1`. Popisky podle jazyka: `cs` ANO/NE, `en` YES/NO, `sk` ÁNO/NIE, `de` JA/NEIN, `fr` OUI/NON, ostatní YES/NO. Chyby: `"Otázka 1: otázka typu yesno nemá answers ani correctIndex."`, `"Otázka 1: chybí správná odpověď (correct: true nebo false)."`, `"Otázka 1: correct patří jen k otázce typu yesno."`, `"Otázka 1: neznámý typ „slider“ (povolené choice, yesno)."`.
- Kvízy se čtou z disku při každém volání (žádná cache) – úprava souboru se projeví po obnovení dashboardu.

`Contracts/Quiz.cs`:
```csharp
// Text a Answers jsou v Languages[0]; Translations drží ostatní jazyky kvízu.
public sealed record Quiz(string Slug, string Title, string Description, IReadOnlyList<Question> Questions)
{
    public IReadOnlyList<string> Languages { get; init; } = [DefaultLanguage];
    public const string DefaultLanguage = "cs";
}
public sealed record Question(string Text, string? Image, IReadOnlyList<string> Answers,
                              int CorrectIndex, int? QuestionSeconds, int? AnswerSeconds)
{
    public IReadOnlyDictionary<string, LocalizedQuestion>? Translations { get; init; }   // null u jednojazyčného kvízu
    public string Kind { get; init; } = QuestionKinds.Choice;
}
public static class QuestionKinds { public const string Choice = "choice", YesNo = "yesno"; }
public sealed record LocalizedQuestion(string Text, IReadOnlyList<string> Answers);
public sealed record QuizSummary(string Slug, string Title, string Description,
                                 int QuestionCount, IReadOnlyList<string> Languages, bool Valid, string? Error);
```
`Contracts/IQuizStore.cs`:
```csharp
public interface IQuizStore
{
    IReadOnlyList<QuizSummary> List();                    // seřazeno podle Title; nevalidní mají Title = slug, pokud title nejde přečíst
    Quiz? Load(string slug);                              // null = neexistuje nebo nevalidní
    string? ResolveMediaPath(string slug, string file);   // absolutní cesta k obrázku, nebo null
}
```

## 5. HTTP

### 5.1 Stránky

| Cesta | Soubor | Pozn. |
|---|---|---|
| `GET /` | `wwwroot/index.html` | landing se zadáním kódu |
| `GET /admin` | `wwwroot/admin.html` | celý admin (login, dashboard, hra) |
| `GET /run/{code}` | `wwwroot/play.html` | hráč; `code` server nevaliduje, řeší klient přes hub |
| `GET`/`HEAD /healthz` | text `ok` | 200 |
| (všechny tři stránky výše) | | hlavička `Cache-Control: no-cache` stejně jako statické soubory; odpovídají i na `HEAD` |
| `/css/*`, `/js/*`, `/vendor/*`, `/fonts/*` | statické | `Cache-Control: no-cache` |

Všechny odkazy na assety v HTML jsou **absolutní** (`/css/…`, `/js/…`), protože `play.html` se servíruje z `/run/{code}`.

### 5.2 REST API

Admin auth = hlavička `Authorization: Bearer <token>`; porovnání s `Admin:Token` přes `CryptographicOperations.FixedTimeEquals` nad SHA-256 z UTF-8 bajtů (stejná délka, takže neprozradí ani délku tokenu). Chybí / nesedí -> `401` s tělem `{"ok":false,"error":"unauthorized"}`.

| Metoda a cesta | Auth | Request | Response |
|---|---|---|---|
| `POST /api/admin/login` | – | `{"token":"…"}` (max. 4 KB) | `200 {"ok":true}` / `401 {"ok":false,"error":"unauthorized"}` / `413` (tělo nad 4096 B) / `429` (limit, §5.3) |
| `GET /api/quizzes` | admin | – | `200 {"quizzes":[QuizSummary…]}` / `401` / `429` (limit, §5.3) |
| `GET /media/{slug}/{file}` | – | – | obrázek / `404` |

`GET /api/quizzes` příklad:
```json
{ "quizzes": [
  { "slug": "na-zdravi", "title": "Na zdraví!", "description": "Deset otázek o pití.", "questionCount": 10, "languages": ["cs"], "valid": true, "error": null },
  { "slug": "test-cz-en", "title": "TEST CZ/EN", "description": "…", "questionCount": 5, "languages": ["cs", "en"], "valid": true, "error": null },
  { "slug": "rozbity", "title": "rozbity", "description": "", "questionCount": 0, "languages": ["cs"], "valid": false, "error": "Otázka 3: musí mít přesně 4 odpovědi." }
] }
```

`/media/{slug}/{file}`: přes `IQuizStore.ResolveMediaPath`. Vrací jen soubory s povolenou příponou obrázku, `slug` a `file` musí projít regexy z §4 (žádné `/`, `..`). **`quiz.json` ani nic jiného než obrázek nesmí jít stáhnout.** `Content-Type` podle přípony, `Cache-Control: public, max-age=3600`.

- Obrázek ani složka kvízu **nesmí být symlink** (ani symlink uvnitř složky). Symlinkovaný obrázek vrací `404` a kvíz s ním je neplatný („obrázek … ve složce kvízu není“).
- Obrázky se cachují 1 hodinu v prohlížeči i v každé cachující proxy/CDN před aplikací. Opravený obrázek proto ulož pod **novým názvem souboru** a změň `image` v `quiz.json`; přepsání stejného souboru se k telefonům dostane až po vypršení cache.

Login je bezstavový (jen ověří token). Klient si token uloží do `localStorage["kviz.adminToken"]`.

### 5.3 Ochrana a limity

- **Bezpečnostní hlavičky** na všech odpovědích (stránky, statické soubory, API, `/media`, hub): `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY` a `Content-Security-Policy: frame-ancestors 'none'` (stránky nejdou vložit do `<iframe>`). Plnou CSP aplikace neposílá.
- **Rate limit** (`Microsoft.AspNetCore.RateLimiting`, fixní okno 1 minuta, oddíl = IP klienta, nad limit `429`):
  - `POST /api/admin/login`: 10 požadavků za minutu na IP (politika `login`).
  - `GET /api/quizzes`: 60 požadavků za minutu na IP (politika `quizzes`). Bearer token je i tady, takže bez limitu by šlo token hádat přes tuhle cestu. Dashboard se k limitu nepřiblíží.
  - Okno začíná prvním požadavkem dané IP.
- **IP klienta**: hlavička `CF-Connecting-IP`, když je vyplněná (za reverzní proxy / tunelem přichází všechno z jedné adresy), jinak adresa TCP spojení.
- **Hub**: `AdminAttach` se špatným tokenem vrací `unauthorized`; po **5 neúspěšných pokusech na jednom spojení** server spojení ukončí (`Context.Abort()`). Klient musí navázat nové spojení.
- **Co limity pokrývají a co ne** (poctivě):
  - REST limity jsou na IP, limit hubu je na spojení. Nové spojení k hubu je levné, takže hub limit hádání jen zpomalí, nezastaví.
  - IP se bere z `CF-Connecting-IP`. Klient, který se dostane přímo na port aplikace (např. z lokální sítě, mimo proxy), si tu hlavičku může podvrhnout a každý požadavek poslat pod jinou „IP“.
  - Skutečná ochrana je proto **dlouhý náhodný token** (aspoň 32 náhodných bajtů, např. `openssl rand -hex 32`). Limity jen brání tupému zkoušení a zahlcení.

## 6. SignalR hub

Jeden hub: **`/hub`**, třída `GameHub`. JSON protokol, výchozí camelCase, `null` se posílají.

### 6.1 Role spojení a skupiny

- Spojení začíná bez role. Roli získá úspěšným `AdminAttach`, `PlayerJoin` nebo `PlayerAttach`.
- Admin: `Context.Items["admin"] = true`, spojení se přidá do skupiny **`admin`**.
- Hráč: spojení se přidá do skupiny **`player:{playerId}`**. Vazbu `connectionId -> hráč` drží engine.
- `OnDisconnectedAsync` -> `engine.ConnectionClosed(Context.ConnectionId)`.
- Víc spojení na jednoho hráče i víc admin spojení je v pořádku.

### 6.2 Klient -> server

Všechny metody vracejí objekt výsledku. Herní stav nikdy nevracejí – ten přijde zprávou `state`.

| Metoda | Argumenty | Vrací | Kdo | Chyby (`error`) |
|---|---|---|---|---|
| `AdminAttach` | `token: string` | `OpResult` | kdokoli | `unauthorized` |
| `AdminCreateSession` | `slug: string` | `OpResult` | admin | `unauthorized`, `quiz_not_found`, `session_exists` |
| `AdminStart` | – | `OpResult` | admin | `unauthorized`, `no_session`, `bad_phase`, `no_players` |
| `AdminSkip` | – | `OpResult` | admin | `unauthorized`, `no_session`, `bad_phase` |
| `AdminFinishNow` | – | `OpResult` | admin | `unauthorized`, `no_session`, `bad_phase` |
| `AdminCloseSession` | – | `OpResult` | admin | `unauthorized`, `no_session` |
| `AdminKick` | `playerId: string` | `OpResult` | admin | `unauthorized`, `no_session`, `bad_phase`, `unknown_player` |
| `PlayerPeek` | `code: string` | `PeekResult` | kdokoli | `bad_code`, `game_over` |
| `PlayerJoin` | `code: string, nickname: string` | `JoinResult` | kdokoli | `bad_code`, `game_over`, `nickname_invalid`, `nickname_taken`, `game_full` |
| `PlayerAttach` | `code: string, playerId: string, secret: string` | `OpResult` | kdokoli | `bad_code`, `unknown_player` |
| `PlayerAnswer` | `questionIndex: int, choice: int` | `OpResult` | hráč | `not_attached`, `no_session`, `bad_phase`, `stale_question`, `bad_choice`, `already_answered` |

```csharp
// Contracts/Results.cs
public sealed record OpResult(bool Ok, string? Error = null)
{
    public static readonly OpResult Success = new(true);
    public static OpResult Fail(string error) => new(false, error);
}
public sealed record JoinResult(bool Ok, string? Error, string? PlayerId, string? Secret);
public sealed record PeekResult(bool Ok, string? Error, string? QuizTitle, IReadOnlyList<string>? Languages = null);
```
JSON: `{"ok":true,"error":null}`, `{"ok":false,"error":"nickname_taken"}`, `{"ok":true,"error":null,"playerId":"K7M2QX9A","secret":"9f2c…32 hex"}`, `{"ok":true,"error":null,"quizTitle":"Na zdraví!"}`, `{"ok":false,"error":"bad_code","quizTitle":null}`.

`Contracts/ErrorCodes.cs`: `public static class ErrorCodes` s `const string` pro každý kód výše (`Unauthorized = "unauthorized"`, …).

Chování hubu:
- `AdminAttach`: ověří token (jako REST), nastaví roli, přidá do skupiny, pošle volajícímu `state` (`engine.GetAdminState()`), vrátí `Success`. Špatný token -> `unauthorized`; 5. neúspěšný pokus na stejném spojení spojení ukončí (§5.3).
- Ostatní `Admin*`: bez role admin -> `unauthorized`. Jinak deleguje na engine. `AdminCreateSession` načte kvíz přes `IQuizStore.Load(slug)` (null -> `quiz_not_found`).
- `PlayerJoin` / `PlayerAttach`: zavolá engine (ten sváže `connectionId` s hráčem a rozešle stav ostatním); při úspěchu přidá spojení do `player:{id}` a pošle volajícímu `state` (`engine.GetPlayerState(id)`). `code` se před předáním převede na velká písmena a ořízne.
- `PlayerPeek`: `engine.Peek(code)` (kód stejně normalizovaný). Nemění roli spojení, nic nerozesílá, žádný `state`. Slouží join obrazovce: ověří kód a vrátí název kvízu dřív, než hráč zadá přezdívku.
- `PlayerAnswer`: `engine.Answer(Context.ConnectionId, questionIndex, choice)`.
- Hub neobsahuje herní logiku ani zámky.

### 6.3 Server -> klient

| Zpráva | Payload | Komu | Kdy |
|---|---|---|---|
| `state` | `GameState` (§7) | skupina `admin` (adminská varianta), každá skupina `player:{id}` (hráčská varianta) | po **každé** změně stavu; a volajícímu po attach/join |
| `kicked` | žádný | skupina `player:{id}` | admin hráče vyhodil |

```csharp
// Contracts/IGamePublisher.cs
public sealed record Broadcast(GameState Admin, IReadOnlyDictionary<string, GameState> Players); // klíč = playerId
public interface IGamePublisher
{
    void Publish(Broadcast broadcast);   // nesmí blokovat; SendAsync fire-and-forget
    void Kicked(string playerId);
}
```
`SignalRGamePublisher` (přes `IHubContext<GameHub>`): `Publish` pošle `state` do `admin` a do každé `player:{id}`; `Kicked` pošle `kicked`. Výjimky z odesílání jen zaloguje.

### 6.4 Reconnect a identita hráče

- Po `PlayerJoin` si klient uloží `localStorage["kviz.player"] = {"code","playerId","secret","nickname"}` a `localStorage["kviz.nickname"]` (předvyplnění příště).
- Start stránky `/run/{code}`: pokud uložený `code` == kód z URL (case-insensitive) -> po připojení volá `PlayerAttach`. Při `unknown_player` smaže `kviz.player` a pokračuje jako bez identity. Při `bad_code` ukáže obrazovku **„konec“** (`data-screen=ended`) a smaže `kviz.player`: uložená identita pro tenhle kód znamená, že hráč tu hrál a session mezitím skončila (typicky telefon spal, když admin hru zavřel, a pak se stránka znovu načetla). Další načtení už identitu nemá, takže skončí na „hra neběží“.
- Bez uložené identity (nebo s identitou pro jiný kód) klient v `attach` volá **`PlayerPeek(code)`**: `ok` -> join obrazovka s `quizTitle`; `bad_code` -> „hra neběží“ (`data-screen=invalid`); `game_over` -> join obrazovka rovnou s chybou „Tahle hra už skončila.“ a vypnutým tlačítkem.
- Znovu-přihlášení (`attach`) se volá: po každém navázání spojení (první start, automatický reconnect, ruční restart) a při návratu stránky do popředí (`visibilitychange` -> `visible`).
- Klient: `withAutomaticReconnect` s nekonečnou politikou (0, 500, 1000, 2000, pak pořád 3000 ms), `serverTimeoutInMilliseconds = 15000`, `keepAliveIntervalInMilliseconds = 5000`. Když `start()` selže nebo spojení spadne natrvalo, zkouší `start()` každé 2 s.
- Návrat do popředí: je-li spojení `Connected`, zavolá attach s limitem 4 s; nedojde-li odpověď (zombie socket po uspání mobilu), spojení zahodí (`stop()`) a naváže nové.
- Admin stejně: `attach` = `AdminAttach(token)`.
- Tohle celé implementuje `js/shared/hub.js` (§10), frontendy jen dodají funkci `attach`.

### 6.5 Čas

- Všechny časy v kontraktu jsou **Unix epoch v milisekundách** (`long`).
- Každý `state` nese `serverNow` (okamžik sestavení). Klient: každý `state` dá vzorek `serverNow − Date.now()`; `offset` = **maximum z posledních 10 vzorků** (zpoždění sítě vzorek jen zmenšuje, maximum je tedy nejblíž pravdě a odpočet se neškube). Při novém spojení se vzorky zahodí. `zbývá = deadline − (Date.now() + offset)`.
- `seq` roste s každým sestaveným snapshotem. Klient zahodí `state` se `seq <= poslední přijatý`. Při každém **novém spojení** (i reconnect) klient poslední `seq` vynuluje (server mohl restartovat).

## 7. GameState

Jediný tvar pro admina i hráče. Liší se jen `me` (admin má `null`).

```csharp
// Contracts/GameState.cs
public sealed record GameState(
    long Seq, long ServerNow, string Phase, string? Code, QuizInfo? Quiz,
    long? PhaseStartedAt, long? Deadline,
    IReadOnlyList<PlayerInfo> Players, QuestionView? Question,
    IReadOnlyList<RoundResult>? Round, MeView? Me);

public sealed record QuizInfo(string Slug, string Title, int QuestionCount, IReadOnlyList<string> Languages);

public sealed record PlayerInfo(string Id, string Nickname, int Avatar, bool Connected, bool Answered,
                                int Total, int Rank, int Streak, int BestStreak, int CorrectCount);

public sealed record QuestionView(int Index, string Text, string? ImageUrl,
                                  IReadOnlyList<string>? Answers, int? CorrectIndex,
                                  IReadOnlyList<int>? AnswerCounts,
                                  IReadOnlyDictionary<string, LocalizedQuestionView>? Translations, string Kind);

public sealed record LocalizedQuestionView(string Text, IReadOnlyList<string>? Answers);

public sealed record RoundResult(string PlayerId, int? Choice, bool Correct, int BasePoints, int Bonus,
                                 int Points, int Streak, int Total, int Rank, int PreviousRank);

public sealed record MeView(string Id, string Nickname, int Avatar, int? Choice);
```
`Contracts/Phases.cs`: `public static class Phases { public const string None = "none", Lobby = "lobby", Question = "question", Answering = "answering", Reveal = "reveal", Scores = "scores", Finished = "finished"; }`

### 7.1 Co je vyplněné v které fázi

| Pole | `none` | `lobby` | `question` | `answering` | `reveal` | `scores` | `finished` |
|---|---|---|---|---|---|---|---|
| `code`, `quiz`, `phaseStartedAt` | null | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| `deadline` | null | null | ✔ | ✔ | ✔ | ✔ | null |
| `players` | `[]` | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| `question` | null | null | ✔ | ✔ | ✔ | ✔ | null |
| `question.answers`, `question.translations[*].answers` | – | – | **null** | ✔ | ✔ | ✔ | – |
| `question.correctIndex`, `question.answerCounts` | – | – | **null** | **null** | ✔ | ✔ | – |
| `round` | null | null | null | null | ✔ | ✔ | null |
| `me` (jen hráč) | null | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| `me.choice` | – | null | null | vlastní volba / null | ✔ | ✔ | null |

Význam polí:
- `players`: všichni hráči v **pořadí připojení**. `avatar` 0–63 (nejnižší volný index při připojení; klient z něj bere emoji `avatar % 25` a barvu `avatar % 8`). `answered` = odpověděl na aktuální otázku (platí od `answering` do `scores`, jinde `false`). `total`, `rank` (§01 4.4), `streak` (aktuální), `bestStreak`, `correctCount`. Od `reveal` už `total`/`rank`/`streak` obsahují právě vyhodnocené kolo.
- `quiz.languages`: jazyky kvízu, první = primární (`["cs"]` u jednojazyčného).
- `question.text` / `answers` jsou v primárním jazyce. `question.translations`: slovník jazyk -> `{ text, answers }` pro ostatní jazyky kvízu, u jednojazyčného `null`. Server posílá všechny jazyky, výběr je na klientovi.
- `question.kind`: `choice` (4 odpovědi) nebo `yesno` (2 odpovědi: 0 = NE, 1 = ANO). `answerCounts` má tolik položek jako `answers`.
- `question.index` od 0. `imageUrl` = `/media/{slug}/{image}` nebo null. `answerCounts[i]` = kolik hráčů zvolilo odpověď `i`.
- `round`: jeden záznam za každého hráče, který byl ve hře při vyhodnocení kola (v pořadí připojení). `choice` null = neodpověděl. `basePoints`, `bonus` (bonus za sérii v bodech, §01 4.2), `points` (= `basePoints + bonus`), `streak` (po kole), `total` (po kole), `rank` (po kole), `previousRank` (před kolem; v 1. kole = `rank`). Hráč připojený až po vyhodnocení v `round` není.
- Hráč během `answering` **nevidí volby ostatních** (jen `players[].answered`). `round` je před `reveal` vždy null pro všechny.
- Stav `none` pro kohokoli: `{"seq":N,"serverNow":T,"phase":"none","code":null,"quiz":null,"phaseStartedAt":null,"deadline":null,"players":[],"question":null,"round":null,"me":null}`.

### 7.2 Příklad: hráč, fáze `answering`, už odpověděl

```json
{
  "seq": 57, "serverNow": 1797595200450, "phase": "answering", "code": "MDWH",
  "quiz": { "slug": "na-zdravi", "title": "Na zdraví!", "questionCount": 10, "languages": ["cs"] },
  "phaseStartedAt": 1797595190000, "deadline": 1797595220000,
  "players": [
    { "id": "K7M2QX9A", "nickname": "Pepa", "avatar": 0, "connected": true,  "answered": true,  "total": 165, "rank": 1, "streak": 2, "bestStreak": 2, "correctCount": 2 },
    { "id": "B4T8WZ3C", "nickname": "Jana", "avatar": 1, "connected": true,  "answered": false, "total": 90,  "rank": 2, "streak": 0, "bestStreak": 1, "correctCount": 1 },
    { "id": "R9D5HN2E", "nickname": "Kuba", "avatar": 2, "connected": false, "answered": false, "total": 0,   "rank": 3, "streak": 0, "bestStreak": 0, "correctCount": 0 }
  ],
  "question": { "index": 2, "text": "Která země vypije nejvíc piva na hlavu?", "imageUrl": null,
                "answers": ["Německo", "Česko", "Irsko", "Rakousko"], "correctIndex": null, "answerCounts": null,
                "translations": null, "kind": "choice" },
  "round": null,
  "me": { "id": "K7M2QX9A", "nickname": "Pepa", "avatar": 0, "choice": 1 }
}
```

### 7.3 Příklad: admin, fáze `reveal` (stejná otázka)

```json
{
  "seq": 61, "serverNow": 1797595220010, "phase": "reveal", "code": "MDWH",
  "quiz": { "slug": "na-zdravi", "title": "Na zdraví!", "questionCount": 10, "languages": ["cs"] },
  "phaseStartedAt": 1797595220000, "deadline": 1797595223000,
  "players": [
    { "id": "K7M2QX9A", "nickname": "Pepa", "avatar": 0, "connected": true,  "answered": true,  "total": 260, "rank": 1, "streak": 3, "bestStreak": 3, "correctCount": 3 },
    { "id": "B4T8WZ3C", "nickname": "Jana", "avatar": 1, "connected": true,  "answered": true,  "total": 90,  "rank": 2, "streak": 0, "bestStreak": 1, "correctCount": 1 },
    { "id": "R9D5HN2E", "nickname": "Kuba", "avatar": 2, "connected": false, "answered": false, "total": 0,   "rank": 3, "streak": 0, "bestStreak": 0, "correctCount": 0 }
  ],
  "question": { "index": 2, "text": "Která země vypije nejvíc piva na hlavu?", "imageUrl": null,
                "answers": ["Německo", "Česko", "Irsko", "Rakousko"], "correctIndex": 1, "answerCounts": [1, 1, 0, 0],
                "translations": null, "kind": "choice" },
  "round": [
    { "playerId": "K7M2QX9A", "choice": 1,    "correct": true,  "basePoints": 65, "bonus": 30, "points": 95, "streak": 3, "total": 260, "rank": 1, "previousRank": 1 },
    { "playerId": "B4T8WZ3C", "choice": 0,    "correct": false, "basePoints": 0,  "bonus": 0,  "points": 0,  "streak": 0, "total": 90,  "rank": 2, "previousRank": 2 },
    { "playerId": "R9D5HN2E", "choice": null, "correct": false, "basePoints": 0,  "bonus": 0,  "points": 0,  "streak": 0, "total": 0,   "rank": 3, "previousRank": 3 }
  ],
  "me": null
}
```
`bonus` je 0 u špatné nebo žádné odpovědi a taky u správné, když série není 3 ani násobek 5.

## 8. Herní engine

### 8.1 Veřejné API (zmrazené, stub vytvoří kostra)

```csharp
namespace Kviz.Web.Game;

public sealed class GameEngine
{
    public GameEngine(TimeProvider time, IOptions<GameOptions> options, IGamePublisher publisher);

    // admin
    public OpResult CreateSession(Quiz quiz);     // session_exists
    public OpResult Start();                      // no_session, bad_phase (jen z lobby), no_players
    public OpResult Skip();                       // no_session, bad_phase (jen question/answering/reveal/scores)
    public OpResult FinishNow();                  // no_session, bad_phase (jen question/answering/reveal/scores)
    public OpResult CloseSession();               // no_session
    public OpResult Kick(string playerId);        // no_session, bad_phase (jen lobby), unknown_player
    public GameState GetAdminState();

    // hráči
    public PeekResult Peek(string code);          // bad_code, game_over; jen čte, nic nerozesílá
    public JoinResult Join(string code, string nickname, string connectionId);
    public OpResult AttachPlayer(string code, string playerId, string secret, string connectionId);
    public void ConnectionClosed(string connectionId);
    public OpResult Answer(string connectionId, int questionIndex, int choice);
    public GameState? GetPlayerState(string playerId);   // null = hráč neexistuje
}

public static class Scoring
{
    public static int BasePoints(TimeSpan elapsed, TimeSpan limit);  // pro SPRÁVNOU odpověď; 10..100
    public static int StreakBonus(int streak);                       // 10*streak při streak == 3 nebo streak >= 5 && streak % 5 == 0, jinak 0
    public static int Points(int basePoints, int streak);            // basePoints + StreakBonus(streak)
}
```
Vzorce: `01-zadani.md` §4. `BasePoints` ořezává `elapsed` do `[0, limit]`.

### 8.2 Vnitřní model (orientačně, závazné je jen API)

- `Session`: `Code`, `Quiz`, `Phase`, `QuestionIndex`, `PhaseStartedAt`, `Deadline`, `List<Player> Players`, `PhaseToken` (int), `LastRound` (`List<RoundResult>?`), `AnswerCounts`.
- `Player`: `Id`, `Secret`, `Nickname`, `Avatar`, `JoinOrder`, `Total`, `Streak`, `BestStreak`, `CorrectCount`, `HashSet<string> Connections`, `Answer?` (`Choice`, `ReceivedAt`).
- Kód session: 4 velká písmena z abecedy **`ABCDEFGHJKLMNPQRSTUVWXYZ`** (bez `I` a `O`), `RandomNumberGenerator.GetString`. `playerId`: 8 znaků z abecedy `ABCDEFGHJKLMNPQRSTUVWXYZ23456789` (bez `I`, `O`, `0`, `1`). `secret`: 32 hex znaků (`RandomNumberGenerator.GetHexString(32, lowercase: true)`).

### 8.3 Vlákna a časovače

- Jeden `lock` (privátní objekt) kolem **každé** veřejné metody i callbacku časovače. Žádné `async` uvnitř enginu.
- Čas výhradně z `TimeProvider` (`GetUtcNow()`); časovače `time.CreateTimer(callback, state, dueTime, Timeout.InfiniteTimeSpan)`.
- V jednu chvíli běží nejvýš jeden časovač fáze. Při každém přechodu fáze: `PhaseToken++`, starý časovač `Dispose()`, nový dostane aktuální token jako `state`. Callback pod zámkem ověří, že token sedí a session existuje; jinak nic nedělá (ochrana proti doběhnutí starého časovače).
- Po každé změně stavu (ještě pod zámkem) engine sestaví `Broadcast` (jeden nový `seq` pro celý broadcast, `serverNow` = teď) a zavolá `publisher.Publish`. `Get*State` také přidělí nový `seq`. `seq` je `long` čítač po dobu života procesu, nikdy se nenuluje.

### 8.4 Přechody

| Událost | Podmínka | Akce |
|---|---|---|
| `CreateSession(quiz)` | žádná session | nová session, fáze `lobby`, nový kód; publish |
| `Peek` | – | není session nebo kód nesedí -> `bad_code`; fáze `finished` -> `game_over`; jinak `Ok` + `Quiz.Title`. Bez publish. |
| `Join` | kód sedí (case-insensitive), fáze ≠ `finished` | normalizace přezdívky (trim, sloučit bílé znaky; délka 1–16 jinak `nickname_invalid`); existuje hráč se stejnou přezdívkou (ordinal ignore case): připojený -> `nickname_taken`, odpojený -> **převzetí** (nový secret, sváže spojení); jinak plno (`Players.Count >= GameOptions.MaxPlayers`, konstanta 64) -> `game_full`; jinak nový hráč; publish |
| `AttachPlayer` | kód sedí, `playerId` existuje a `secret` sedí (jinak `unknown_player`) | sváže spojení (jedno spojení patří nejvýš jednomu hráči); publish |
| `ConnectionClosed` | spojení patří hráči | odebere spojení; publish; ve fázi `answering` znovu vyhodnotí „všichni odpověděli“ |
| `Kick` | fáze `lobby` | odebere hráče, `publisher.Kicked(id)`, publish |
| `Start` | fáze `lobby`, ≥ 1 hráč | `QuestionIndex = 0`, -> `question` |
| vstup do `question` | | vynuluje odpovědi hráčů, deadline = teď + `questionSeconds ?? default`; publish |
| časovač / `Skip` v `question` | | -> `answering`, deadline = teď + `answerSeconds ?? default`; publish |
| `Answer` | fáze `answering` (jinak `bad_phase`), `questionIndex` sedí (jinak `stale_question`), `choice` 0 až počet odpovědí − 1, tj. 0–3, u `yesno` 0–1 (jinak `bad_choice`), hráč ještě neodpověděl (jinak `already_answered`); neznámé spojení -> `not_attached` | uloží volbu a čas přijetí; pokud **existuje aspoň jeden připojený hráč a všichni připojení odpověděli** -> rovnou `reveal`; jinak publish |
| časovač / `Skip` v `answering` | | -> `reveal` |
| vstup do `reveal` | | vyhodnocení kola: pro každého hráče `previousRank`, body dle `Scoring` (`elapsed = ReceivedAt − PhaseStartedAt` fáze answering, `limit` = délka fáze answering), aktualizace `Total`/`Streak`/`BestStreak`/`CorrectCount`, přepočet `Rank`, `AnswerCounts`; uloží `LastRound`; deadline = teď + `RevealSeconds`; publish |
| časovač / `Skip` v `reveal` | | je další otázka: -> `scores`, deadline = teď + `ScoresSeconds`; publish. Po poslední otázce rovnou -> `finished` |
| časovač / `Skip` v `scores` | | je další otázka: `QuestionIndex++`, -> `question`; jinak -> `finished` |
| `FinishNow` | fáze `question`/`answering`/`reveal`/`scores` | -> `finished` bez vyhodnocení rozehrané otázky; zruší časovač; publish |
| vstup do `finished` | | deadline null, `question` null, `round` null; publish |
| `CloseSession` | session existuje | zruší časovač; `Broadcast` se stavem `none` pro admina **i pro všechny hráče zavírané session**; session = null |

**Pořadí kontrol chyb je závazné** (první nesplněná podmínka určuje `error`):
- `Answer`: `no_session` -> `not_attached` -> `bad_phase` -> `stale_question` -> `bad_choice` -> `already_answered`.
- `Kick`: `no_session` -> `bad_phase` -> `unknown_player`.
- `Join`: `bad_code` (i bez session) -> `game_over` -> `nickname_invalid` -> `nickname_taken` / převzetí -> `game_full`.
- `AttachPlayer`: `bad_code` (i bez session) -> `unknown_player`.
- `Start`, `Skip`, `FinishNow`: `no_session` -> `bad_phase` -> (`Start`) `no_players`.
- V hubu má `unauthorized` přednost před vším ostatním.

- Hráč, který se připojil během `answering`, může odpovědět; `elapsed` se mu měří od začátku fáze jako všem.
- Hráč připojený během `reveal`/`scores` v `LastRound` není; do dalšího kola jde normálně.
- Skupiny SignalR se po zavření session neuklízejí (id hráčů jsou náhodná a jednorázová).

## 9. `data-testid` a atributy pro testy

Na `<body>` obou aplikací: `data-phase="<fáze>"` (aktuální `state.phase`, před prvním stavem prázdné) a `data-screen`: admin `login|dashboard|game`, hráč `join|game|ended|invalid` (`invalid` = špatný kód).

**Admin** (`admin.html`):

| testid | Prvek |
|---|---|
| `login-token`, `login-submit`, `login-error` | pole, tlačítko, chyba |
| `logout` | odhlášení na dashboardu |
| `quiz-card` (+ `data-slug`, `data-valid`) | karta kvízu |
| `quiz-start` | tlačítko v kartě |
| `lobby-code` | text kódu (bez mezer v `textContent`) |
| `lobby-url` | text URL |
| `lobby-qr` | kontejner QR (+ `data-url` s plnou URL) |
| `lobby-player` (+ `data-player-id`) | slot hráče |
| `lobby-kick` | ✕ uvnitř slotu |
| `lobby-start`, `lobby-cancel` | tlačítka |
| `game-skip`, `game-finish` | ovládání ve hře (`game-finish` vyžaduje 2 kliky) |
| `question-text` | text otázky |
| `answer-tile` (+ `data-index`, při reveal `data-correct="true|false"`) | dlaždice odpovědi |
| `timer` | odpočet (číslo v `textContent`) |
| `scores-round-row`, `scores-total-row` (+ `data-player-id`, `data-points` / `data-total`, `data-rank`) | řádky meziscreenu |
| `final-row` (+ `data-player-id`, `data-rank`, `data-total`) | **každý** hráč ve finále (pódium i seznam) |
| `final-home` | tlačítko Domů |

**Hráč** (`play.html`):

| testid | Prvek |
|---|---|
| `join-nickname`, `join-submit`, `join-error` | join |
| `lobby-me` | moje přezdívka v lobby |
| `question-text` | text otázky |
| `answer-btn` (+ `data-index`) | 4 tlačítka (u `yesno` 2) |
| `lang-switch` | přepínač jazyka (jen u vícejazyčného kvízu, v lobby a v horní liště); volba v `localStorage["kviz.lang"]` |
| `sent` | stav odesláno |
| `result` (+ `data-correct="true|false"`), `result-points` | výsledek kola |
| `rank`, `total` | průběžné pořadí (`total` i v `data-total`) |
| `final-rank` (+ `data-rank`) | finále |

Čísla u hráče: `result-points`, `rank`, `total` a `final-rank` mají v `textContent` **formátovanou** hodnotu (`formatPoints`, tisíce oddělené úzkou mezerou, stejně jako horní lišta a admin), surové číslo je v **`data-value`**. Testy čtou `data-value`, ne `textContent`.
| `ended` | konec hry |
| `conn-banner` | pruh spojení |

## 10. Frontend

### 10.1 Sdílené moduly (admin i hráčská stránka je jen importují)

`/vendor/signalr.min.js` (globál `signalR`) a `/vendor/qrcode.js` (globál `qrcode`) se načítají klasickým `<script>` **před** modulem stránky.

```js
// /js/shared/hub.js
export function createHub({ attach, onState, onStatus, onKicked })
//  attach:   async (invoke) => void   – zavolá se po každém navázání spojení a po návratu do popředí;
//                                        uvnitř si frontend zavolá AdminAttach / PlayerAttach (nebo nic, když nemá údaje)
//  onState:  (state) => void          – už odfiltrované podle seq, hodiny synchronizované
//  onStatus: ('connecting'|'connected'|'reconnecting') => void
//  onKicked: () => void               – volitelné
// vrací { start(): Promise<void>, invoke(method, ...args): Promise<any>, reattach(): Promise<void> }

// /js/shared/clock.js
export function syncClock(serverNow)            // volá hub.js; drží max z posledních 10 vzorků (§6.5)
export function resetClock()                    // volá hub.js při novém spojení
export function serverNow()                     // ms
export function remainingMs(deadline)           // >= 0; null deadline -> 0
export function progress(phaseStartedAt, deadline)  // 0..1 uplynulá část fáze

// /js/shared/ui.js
export const AVATARS                            // 25 emoji ['🍺','🍷',…,'🎉']; lichá délka, aby páry emoji × barva (mod 8) byly unikátní
export function el(tag, props, ...children)     // props: {class, text, dataset:{}, on:{click}, attrs:{}}; text přes textContent
export function formatPoints(n)                 // 1240 -> "1 240" (úzká nedělitelná mezera)
export function avatarEl(player, sizeClass)     // <span class="avatar avatar--N [is-off]">emoji</span>

// /js/shared/lang.js
export const quizLanguages = (state) =>        // state.quiz.languages ?? ['cs']
export function localized(q, lang)              // { text, answers } v daném jazyce (fallback na primární)
export function secondaryTexts(state, q)        // texty ve všech jazycích kromě primárního (TV)
export function answerColorClass(q, index)      // 'ans--N'; u yesno 0 -> červená (ans--1), 1 -> zelená (ans--4)
export const answerCount = (q) =>                // 2 u yesno, jinak 4

// /js/shared/qr.js
export function renderQr(container, text)       // vloží SVG, černé na bílém, tichá zóna 4

// /js/shared/confetti.js
export function confetti({ durationMs = 2500 } = {})   // fullscreen canvas overlay, sám se uklidí; respektuje reduced motion
```

### 10.2 Pravidla pro admin a hráčský frontend

- Jeden vstupní modul na stránku: `/js/admin/main.js`, `/js/play/main.js`. Další moduly dle uvážení ve vlastní složce.
- Vykreslování: funkce `render(state)` přepíná obrazovky podle `state.phase`; při změně fáze (nebo `question.index`) postaví obrazovku znovu, v rámci fáze jen aktualizuje (aby neblikaly animace a odpočet). Odpočet běží na `requestAnimationFrame` z `remainingMs(state.deadline)`.
- Uživatelský text jen přes `textContent` / `el()`.
- **Lokální volba má přednost** (hráč): po ťuknutí si klient pamatuje `pending = {questionIndex, choice}`. Dokud se nevrátí výsledek `PlayerAnswer`, platí pro tuto otázku `pending` a `state` s `me.choice: null` ho **nepřebije** (může to být starší broadcast z cizí odpovědi). Výsledek `ok` nebo `already_answered` -> zůstává „odesláno“ (dál už rozhoduje `me.choice`, a kdyby byl ještě null, drží se `pending` do konce fáze); jiná chyba -> `pending` zrušit a tlačítka odemknout. `pending` se zahodí při změně `question.index` nebo fáze.
- **Debounce `AdminSkip`** (admin): po odeslání se další `AdminSkip` (tlačítko i mezerník, včetně auto-repeatu klávesy) ignoruje, dokud nepřijde `state` s jinou fází nebo jiným `question.index`, nejdéle však 700 ms. Dvojitý stisk tak nepřeskočí dvě fáze.
- URL pro hráče skládá admin klient: `location.origin + "/run/" + state.code`.
- Admin: token v `localStorage["kviz.adminToken"]`. Start: je-li token -> `hub.start()` (attach volá `AdminAttach`; při `unauthorized` token smazat a ukázat login). Login: `POST /api/admin/login`, při 200 uložit a `hub.start()` / `hub.reattach()`. Fáze `none` -> dashboard (`GET /api/quizzes`), jinak herní obrazovka.
- Hráč: identita dle §6.4. Fáze `none` po úspěšném attach/po hře -> obrazovka „konec“ a smazat `kviz.player`.
- CSS: `tokens.css` a `base.css` se neupravují; vlastní styly do `admin.css` / `play.css`.

### 10.3 Ruční test na skutečném telefonu (5 minut)

E2E běží v desktopovém Chromiu, tohle ověří jen opravdový telefon (ideálně jeden iPhone a jeden Android) a televize/projektor s adminem:

- [ ] Zamknout telefon uprostřed otázky a po pár sekundách odemknout: pruh „Hledám signál…“ -> „Zpátky ve hře“, obrazovka odpovídá aktuální fázi, už odeslaná odpověď zůstává.
- [ ] Během hry nechat telefon ležet bez dotyku déle, než je jeho automatické zhasnutí: obrazovka nezhasne (Wake Lock).
- [ ] Vibrace po ťuknutí a u výsledku na Androidu fungují, na iOS chybí (Safari Vibration API nemá) a nic jiného se nerozbije.
- [ ] Zvuk na televizi/adminu hraje až po prvním stisku klávesy nebo kliknutí na stránce (autoplay politika prohlížeče).
- [ ] Zavřít hru v adminu, zatímco telefon spí; po odemknutí a načtení stránky telefon ukáže „konec“, ne „špatný kód“.

## 11. Docker

### 11.1 Dockerfile (multi-stage)

- Build: `mcr.microsoft.com/dotnet/sdk:10.0`, `dotnet restore src/Kviz.Web/Kviz.Web.csproj` (zvlášť vrstva kvůli cache), `dotnet publish src/Kviz.Web -c Release -o /app/publish --no-restore`. Testy se v image nestaví.
- Runtime: `mcr.microsoft.com/dotnet/aspnet:10.0`, `WORKDIR /app`, `USER $APP_UID`, `ENV ASPNETCORE_HTTP_PORTS=8080`, `EXPOSE 8080`, `ENTRYPOINT ["dotnet","Kviz.Web.dll"]`.
- Kvízy se do image **nepečou**; `/app/data` je volume.
- `.dockerignore`: `**/bin`, `**/obj`, `.git`, `docs`, `tests`, `tools`, `data`, `node_modules`, `.env` a podobně.

### 11.2 compose.yaml (produkce)

```yaml
name: kviz

services:
  web:
    build: .
    image: kviz-web:latest
    container_name: kviz-web
    restart: unless-stopped
    ports:
      - "9170:8080"
    environment:
      - Admin__Token=${KVIZ_ADMIN_TOKEN:?nastav KVIZ_ADMIN_TOKEN v .env}
    volumes:
      - ./data:/app/data:ro
```
- Token v `.env` vedle `compose.yaml` (`KVIZ_ADMIN_TOKEN=…`, `chmod 600`), není v gitu. Bez něj `docker compose` odmítne pokračovat.
- `compose.local.yaml`: totéž s tokenem natvrdo `dev`, pro lokální `docker compose -f compose.local.yaml up --build`.
- Kontejner neběží jako root a volume je `:ro`: soubory kvízů musí být čitelné pro ostatní (typicky 755 složky / 644 soubory).

### 11.3 Za reverzní proxy

Provozní postup je v `docs/provoz.md`. Technické body:

- WebSockety (`/hub`) musí proxy propouštět (`Upgrade` / `Connection` hlavičky). SignalR keepalive 5 s drží spojení i pod běžnými idle limity proxy (např. 100 s u Cloudflare). Kdyby WS neprošel, SignalR sám spadne na SSE / long polling.
- IP klienta pro rate limit se bere jen z `CF-Connecting-IP` (§5.3); `X-Forwarded-For` aplikace nečte.
- URL pro hráče skládá admin klient z `location.origin`, takže QR ukazuje na adresu, přes kterou admin stránku otevřel.
- Optimalizace, které přeskládávají `<script>` (např. Cloudflare Rocket Loader), rozbijí pořadí „vendor skripty před modulem“ (příznak: `signalR is not defined` v konzoli). Pro hostname kvízu musí být vypnuté.
