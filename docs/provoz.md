# Provoz

Aplikace je jeden kontejner bez databáze. Stav hry drží v paměti, kvízy čte ze složky. Ven se typicky vystavuje přes reverzní proxy (nginx, Caddy, Traefik, Cloudflare Tunnel a podobně), která řeší HTTPS.

## Lokální běh

- `dotnet run --project src/Kviz.Web` -> `http://localhost:5080/admin`, token `dev` (Development profil, kvízy z `data/kvizy`).
- Lokální Docker: `docker compose -f compose.local.yaml up -d --build` -> `http://localhost:9170/admin`, token `dev`, kvízy z `./data` (jen pro čtení). Konec: `docker compose -f compose.local.yaml down`.

## Konfigurace

Env proměnné (dvojité podtržítko = vnořená sekce), defaulty z `appsettings.json`:

| Proměnná | Default | Význam |
|---|---|---|
| `Admin__Token` | `zmen-me` | admin token; v `compose.yaml` se bere z `KVIZ_ADMIN_TOKEN` v `.env` |
| `Game__QuestionSeconds` | 10 | čas na přečtení otázky |
| `Game__AnswerSeconds` | 30 | čas na odpověď |
| `Game__RevealSeconds` | 3 | odhalení správné odpovědi |
| `Game__ScoresSeconds` | 10 | zobrazení žebříčku |
| `Quiz__DataDir` | `data/kvizy` | složka s kvízy (relativní k content root, v kontejneru `/app`) |

- Limit hráčů (8) se nastavit nedá.
- Mimo prostředí `Development` aplikace **nenastartuje**, když je token prázdný nebo `zmen-me`.
- Token ať je dlouhý a náhodný, např. `openssl rand -hex 32`. Rate limit jen brzdí hádání, skutečná ochrana je délka tokenu.

## Nasazení v Dockeru

1. Na serveru naklonuj repo (stačí `Dockerfile`, `.dockerignore`, `compose.yaml`, `Kviz.slnx`, `src/` a `data/kvizy/`).
2. Vedle `compose.yaml` vytvoř `.env` s tokenem:
   ```sh
   install -m 600 /dev/null .env
   echo "KVIZ_ADMIN_TOKEN=$(openssl rand -hex 32)" > .env
   ```
3. `docker compose up -d --build`. Aplikace poslouchá na hostitelském portu **9170** (v kontejneru 8080). Port změníš v `compose.yaml`.
4. Ověření: `curl -fsS http://localhost:9170/healthz` -> `ok`.
5. Nastav reverzní proxy na `http://<host>:9170` (viz níže).

Kvízy jsou bind mount `./data` -> `/app/data` jen pro čtení. Kontejner neběží jako root, takže soubory kvízů musí být čitelné pro ostatní: složky 755, soubory 644.

## Reverzní proxy

- **HTTPS** řeší proxy, aplikace sama mluví jen HTTP na 8080.
- **WebSockety**: SignalR hub je na `/hub`. Proxy musí propouštět upgrade na WebSocket (`Upgrade` + `Connection` hlavičky; nginx `proxy_http_version 1.1`). Server posílá keepalive každých 5 s, takže idle timeouty proxy nevadí. Když WebSocket neprojde, SignalR spadne na SSE / long polling – funguje to, jen hůř.
- **IP klienta**: rate limit (login 10/min, seznam kvízů 60/min na IP) bere IP z hlavičky `CF-Connecting-IP`, když je vyplněná, jinak z TCP spojení. `X-Forwarded-For` aplikace **nečte**. Důsledky:
  - Za Cloudflare (proxy i Tunnel) to funguje samo.
  - Za jinou proxy nastav, ať `CF-Connecting-IP` přepisuje skutečnou IP klienta (nginx: `proxy_set_header CF-Connecting-IP $remote_addr;`). Jinak sdílí limit všichni klienti pod IP proxy.
  - Port 9170 nevystavuj mimo proxy: kdo se dostane přímo na aplikaci, může si `CF-Connecting-IP` podvrhnout.
- **Adresa pro hráče**: QR v lobby se skládá z adresy, přes kterou admin otevřel `/admin`. Admin stránku tedy otevírej přes veřejnou adresu, ne přes `localhost`.
- **Health check**: `GET` nebo `HEAD /healthz` -> `200 ok`. Hodí se pro monitoring i pro healthcheck proxy.
- **Cache**: stránky jdou s `Cache-Control: no-cache`. Server do nich při každém načtení doplní k CSS a JS `?v=<hash obsahu>` a přidá import mapu, která verzuje i importy JS modulů. Verzované adresy mají `max-age` na rok a `immutable`. Po deployi se tak změní adresy změněných souborů a mobily dostanou novou verzi bez tvrdého reloadu, i když proxy přepisuje `max-age` (Cloudflare Browser Cache TTL). Obrázky kvízů (`/media/...`) se cachují na hodinu.

## Přidání kvízu

- Kvíz = složka `<slug>/` s `quiz.json` a volitelně obrázky; formát je v `README.md` a podrobně v `docs/03-architektura.md` §4.
- Nahraj ji do `data/kvizy/<slug>/` (práva 755/644).
- Stačí obnovit dashboard, restart není potřeba. Kvízy se čtou z disku při každém načtení seznamu.
- Běžící hra má vlastní kopii kvízu, úprava se projeví až u další hry.

## Správa

- Aktualizace: `git pull && docker compose up -d --build`.
- Logy: `docker logs kviz-web` (`-f` pro sledování).
- Restart kontejneru ukončí běžící hru, stav je jen v paměti.

## Řešení potíží

- **`docker compose` skončí s `nastav KVIZ_ADMIN_TOKEN v .env`**: chybí `.env` nebo v něm proměnná.
- **Kontejner hned spadne**, v logu `Admin token is empty or the public default`: token je prázdný nebo `zmen-me`.
- **Hráči se nepřipojí**: `curl -fsS http://<host>:9170/healthz` odliší problém aplikace od problému proxy / DNS. Pak zkontroluj, že proxy propouští WebSockety na `/hub`.
- **Prázdná stránka, v konzoli `signalR is not defined`**: něco přeskládalo `<script>` tagy (typicky Cloudflare Rocket Loader nebo podobná „optimalizace“ v proxy). Vypni ji pro hostname kvízu.
- **QR vede na `localhost`**: admin otevřel `/admin` přes lokální adresu. Otevři ho přes veřejnou.
- **Odpočet nesedí**: hodiny řídí server, klient je jen dopočítává; zkontroluj síť hráče (latence, výpadky spojení).
- **Kvíz není v seznamu**: název složky musí odpovídat `^[a-z0-9][a-z0-9-]*$`. Kvíz, který neprošel validací, je v seznamu s chybou na kartě a nejde spustit. Zkontroluj i práva (755/644).
