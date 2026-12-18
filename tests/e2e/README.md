# E2E

`cd tests/e2e && npm install && npx playwright install chromium && node run.mjs` – starts the server on port 5087, plays a whole game with one admin and three phone browsers, prints `E2E OK` (exit 0).
Needs .NET 10 SDK and Node; nothing may listen on 5087. On failure, screenshots, `server.log` and the sniffed `states.json` land in `artifacts/`.
`E2E_SHOTS=<dir> node run.mjs` runs with longer phases and saves a screenshot of every phase (admin 1920×1080 + phone).
The test quiz is `data/kvizy/e2e-mini`; the script reads `correctIndex` from it.
