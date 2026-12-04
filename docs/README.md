# TMS — izvorni materijali

Preuzeto iz Claude-a 1. 12. 2026.

| Fajl | Izvor | Sadržaj |
| --- | --- | --- |
| `arhitektura.md` | [TMS — .NET modularni monolit, PostgreSQL i UX arhitektura](https://claude.ai/artifact/4uMboWaLwen3iB7NBqSWsL) | backend arhitektura (Inflow modularni monolit, .NET 10, PostgreSQL, baza po firmi), UX strategija, IA, obrasci, faze, odluke |
| `design/*.dc.html` | [TMS — ključni ekrani](https://claude.ai/artifact/DrvNbtwcskpLAGpCeKpsJZ) | 11 ekrana (statički HTML, inline stilovi): Main (Radni pregled), Ponuda, NoviNalog, Nalog, Dispec, Obracun, Faktura, Naplata, Vozac, VozacTure, VozacDokument |
| `design/canvas.json` | isto | raspored ekrana na platnu |

Napomena: `arhitektura.md` se poziva na „priručnik v1.0“ (scenariji T01–T32, H1–H9, O13). Taj priručnik nije među Claude artifaktima i nije ovde.

Raspored koda:

- `../backend/` — .NET 10 rešenje (vidi `arhitektura.md` → Struktura rešenja)
- `../frontend/` — React + Vite + TS monorepo (`apps/office`, `apps/driver`, `packages/api-client`)
- ugovor između njih: `../backend/openapi.json` (generiše backend, frontend iz njega generiše tipove orval-om)
