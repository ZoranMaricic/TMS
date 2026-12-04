# TMS — .NET modularni monolit, PostgreSQL i UX arhitektura

Dec 1, 2026 · @Zoran Maricic

## Sažetak

Backend prelazi sa Laravel/MySQL na **.NET modularni monolit po šablonu [devmentors/Inflow](https://github.com/devmentors/inflow)** i **PostgreSQL**. Poslovni model, moduli, pravila integriteta i scenariji T01–T32 iz priručnika ostaju isti; menja se samo način na koji su implementirani.

UX odgovor na veličinu aplikacije: korisnik ne vidi 8 modula, već **4 radna prostora po ulozi** (Prodaja, Dispečing, Flota, Finansije) i jedan zajednički **Radni pregled** koji kaže šta danas traži akciju. Apstraktni pojmovi (lot, etapa, dodela, raspodela) se ne uče iz rečnika, već su vidljivi kao jedna slika: **traka toka posla** na svakom nalogu.

| Oblast | Priručnik (v1.0) | Ovaj predlog |
| --- | --- | --- |
| Server | Laravel API | ASP.NET Core (.NET 9), Inflow Bootstrapper + moduli |
| Baza | MySQL, baza po firmi | PostgreSQL, baza po firmi, šema po modulu |
| Pristup podacima | Eloquent | EF Core + Npgsql, DbContext po modulu |
| Komunikacija modula | direktni pozivi Action klasa | lokalni ugovori: IModuleClient (sinhrono) + eventi preko outbox-a (asinhrono) |
| Pozadinski poslovi | Redis queue + worker | outbox/inbox u Postgres-u + hosted servisi; Redis samo keš |
| Auth | Sanctum cookie sesija | ASP.NET Core cookie auth + antiforgery, host-only cookie vezan za tenant |
| Klijenti | React office + React PWA | isto, tipovi generisani iz OpenAPI |

VitaCare repozitorijum nije bio dostupan iz ove sesije (GitHub nalog nije povezan), pa je šablon preuzet direktno iz javnog Inflow repozitorijuma.

## Struktura rešenja po Inflow šablonu

Kao u Inflow-u, svaki modul je vertikalni isecak sa **sopstvenom arhitekturom prema složenosti**, bez reference na druge module. Jednostavni moduli su CRUD (Core + Api); moduli sa invarijantama (roba, kapacitet, novac) koriste Clean/DDD slojeve kao Inflow Wallets.

```text
src/
  Bootstrapper/Tms.Bootstrapper/        # Program.cs, učitava module, migracije, tenant middleware
  Shared/
    Tms.Shared.Abstractions/            # ICommand, IQuery, IEvent, IModuleClient, Money, TenantContext, Clock
    Tms.Shared.Infrastructure/          # dispatcheri, outbox/inbox, Postgres, auth, logging, tenancy
    Tms.Shared.Tests/
  Modules/
    Access/      Tms.Modules.Access.Core | .Api
    Parties/     Tms.Modules.Parties.Core | .Api
    Sales/       Tms.Modules.Sales.Core | .Api
    Transport/   Tms.Modules.Transport.Core | .Application | .Infrastructure | .Api
    Fleet/       Tms.Modules.Fleet.Core | .Application | .Infrastructure | .Api
    Finance/     Tms.Modules.Finance.Core | .Application | .Infrastructure | .Api
    Documents/   Tms.Modules.Documents.Core | .Api
    Reporting/   Tms.Modules.Reporting.Core | .Api      # samo čitanje, read modeli
  Saga/          Tms.Saga                                 # OrderToCash tok (opciono, faza 5+)
frontend/apps/office | apps/driver | packages/api-client
```

| Modul | Arhitektura | Zašto | Ključne akcije (komande) |
| --- | --- | --- | --- |
| Transport | Clean + DDD agregati | lot, etapa, dodela, kapacitet po segmentu | SplitCargoLot, ConfirmTripPlan, HandoverOrder |
| Finance | Clean + DDD agregati | novac se ne sme udvostručiti | RecordCost, IssueFinalInvoice, AllocatePayment |
| Fleet | Clean | registar rezervacija bez preklapanja | ReserveResources, ScheduleService |
| Sales | CRUD + verzije | ponude su verzionisani snapshot | AcceptQuote, CreateOrderFromQuote |
| Access, Parties, Documents | CRUD | malo pravila, mnogo forme | InviteUser, CreateParty, UploadDocument |
| Reporting | Query-only | čita read modele drugih modula preko eventa | — |

Svaki modul implementira Inflow `IModule` (`Name`, `Policies`, `Register`, `Use`), ima svoj `.rest` fajl i svoj DbContext. Bootstrapper ih otkriva skeniranjem assembly-ja i učitava samo omogućene (`module.{name}.json`).

## Komunikacija modula

Moduli se ne referenciraju međusobno. Kao u Inflow-u, svaki modul drži **lokalnu kopiju ugovora** koji mu treba (DTO ili event klasa sa istim imenom), a poziv ide kroz `IModuleClient` ili `IMessageBroker`. Pravilo priručnika „kritična ispravnost ne čeka listener“ određuje šta je sinhrono.

| Situacija | Mehanizam | Primer |
| --- | --- | --- |
| Mora uspeti zajedno, u istoj transakciji | `IModuleClient` + deljena Npgsql transakcija tenant baze | ConfirmTripPlan (Transport) poziva `fleet/reservations/reserve` (Fleet) |
| Treba podatak drugog modula za proveru | `IModuleClient` query | Transport pita Parties da li klijent postoji i nije blokiran |
| Posledica koja može kasnije | integracioni event preko **outbox**-a | `TripCompleted` → Finance otvara nacrt obračuna; `InvoiceIssued` → Documents generiše PDF |
| Read modeli za preglede | eventi → Reporting projekcije | `CargoLotPlanned`, `PaymentAllocated` → „Neplanirana roba“, „Dospele fakture“ |
| Proces kroz više modula sa kompenzacijom | Saga (Inflow Saga modul) | otkazivanje započetog posla (O13), kada pravilo bude potvrđeno |

**Važna razlika u odnosu na Inflow:** Inflow modul ima sopstvenu šemu i DbContext, a atomičnost između modula rešava eventima. TMS traži da potvrda plana, dodele robe i rezervacije uspeju zajedno (T12, T13). Pošto su svi moduli jedne firme u istoj Postgres bazi, `IUnitOfWork` u Shared.Infrastructure otvara jednu konekciju i transakciju, a DbContext-i Transport i Fleet se na nju upisuju (`Database.UseTransaction`). Granica koda ostaje, granica transakcije je zajednička samo za ovih nekoliko komandi.

Outbox i inbox se čuvaju po modulu (`transport.outbox_messages`, `finance.inbox_messages`) u istoj transakciji kao poslovna promena, kao Inflow `OutboxMessage`. Hosted servis čita neobrađene poruke svake tenant baze, postavlja `TenantContext`, obrađuje i briše kontekst pre sledeće firme (T25, T26). Inbox čini obradu idempotentnom (najmanje jednom, bez duplog efekta).

## PostgreSQL: izolacija, šeme i integritet

Zadržava se dogovor „baza po firmi“; unutar baze svaki modul ima svoju šemu (`transport`, `fleet`, `finance`…), kao Inflow. Centralna baza `tms_platform` drži registar firmi, domene, pretplate i provisioning.

| Zahtev iz priručnika | Rešenje u PostgreSQL / .NET |
| --- | --- |
| Tenant iz hosta, ne iz zahteva (T01–T03) | middleware mapira host → `tenant_domains` → connection string; `TenantContext` je scoped; nepoznat host = 404 |
| Ograničen runtime DB korisnik | po firmi rola `tms_app_<tenant>` sa pravima samo na svoju bazu; migracije i provisioning koriste odvojenu rolu |
| Bez preklapanja rezervacija (T12, T13) | `tstzrange` + `EXCLUDE USING gist (resource_id WITH =, period WITH &&) WHERE (status='confirmed')` — baza sama odbija preklapanje, interval `[)` kao u priručniku |
| Najviše jedna aktuelna dodela etape (T11) | parcijalni unique indeks `ON trip_loads(leg_id) WHERE is_current` |
| Jedna konačna faktura po nalogu (T19) | unique `order_finalizations(order_id)` |
| Broj dokumenta bez MAX+1 (T20) | tabela brojača po seriji, `SELECT … FOR UPDATE`, u istoj transakciji |
| Paralelna raspodela uplate (T21) | `SELECT … FOR UPDATE` na uplati + provera zbira pre commit-a |
| Optimistička verzija (T15 → 409) | `xmin` kao concurrency token u EF Core, ili eksplicitna `version` kolona |
| Novac | `numeric(18,2)`, količine `numeric(18,3)`; u API-ju decimalni string + valuta |
| Vreme | `timestamptz` (UTC), IANA zona stajanja u koloni |
| ID | ULID kao `text` ili UUIDv7 kao `uuid` (preporuka: UUIDv7, nativni tip, sortira se po vremenu) |
| Idempotentnost | `idempotency_requests(key, request_hash, response)` unique po ključu i akteru |

Row Level Security nije potrebna kao primarna zaštita jer je baza po firmi, ali može biti drugi sloj nad `tenant_id` ako se kasnije pređe na deljenu bazu. Backup po firmi: `pg_dump` dnevno + WAL arhiviranje (pgBackRest) za RPO 15 min; restore jedne firme ostaje kako je opisan u priručniku, uz povećanje data epoch-a.

## UX strategija: kako ogromna i apstraktna aplikacija postaje razumljiva

Aplikacija deluje ogromno jer je priručnik organizovan po **modulima koda**, a korisnik razmišlja po **poslu koji danas mora da završi** (Mental Model, Jakob's Law). Zato ekran nikad ne pokazuje „modul“, već pitanje na koje odgovara.

| Korisnik | Postura (Cooper) | Šta mu treba | Posledica za dizajn |
| --- | --- | --- | --- |
| Dispečer | suverena, 8h dnevno | gusta tabla, tastatura, konflikti odmah | 3 kolone (roba → ture → resursi), prečice, prevlačenje |
| Komercijalista | suverena, kraće sesije | brz unos upita i ponude | jedna forma sa progresivnim otkrivanjem, ne čarobnjak od 6 koraka |
| Računovođa | suverena, periodično | zbirovi koji se slažu i objašnjavaju | svaki iznos ima valutu, osnovu i „zbog čega“ |
| Flota | prelazna, više puta dnevno | ko je slobodan, šta ističe | kalendar resursa + lista rokova |
| Menadžer | prelazna | šta je rizik, kolika je marža | read-only pregledi, bez dugmadi za izmenu |
| Vozač | prelazna, u pokretu | sledeće stajanje i jedno veliko dugme | posebna PWA, jedan zadatak po ekranu |

**Pet principa koji rešavaju apstraktnost:**

1. **Pitanje umesto modula.** Navigacija koristi glagole i pitanja („Za planiranje“, „Za naplatu“), ne entitete („Lotovi“, „Raspodele“). Lot, etapa i raspodela postoje u UI-ju samo unutar konteksta naloga ili ture.
2. **Jedna slika posla.** Svaki nalog ima traku toka: Ugovoreno → Planirano → Na putu → Dokumenti → Fakturisano → Naplaćeno. Četiri nezavisna statusa iz priručnika (plan, izvršenje, dokumenti, naplata) prikazuju se kao 4 odvojena segmenta, nikad kao jedan status (H1, H2).
3. **Inbox rada.** Početni ekran je lista izuzetaka (neplanirana roba, konflikt, nedostaje CMR, dospela faktura), svaka sa jednim dugmetom koje vodi do rešenja (Tesler's Law: sistem nosi složenost).
4. **Rečnik u kontekstu.** Svaki stručni pojam (LDM, doprinos, profaktura) ima podvučeni tooltip sa definicijom iz priručnika; nema posebne stranice „Pomoć“ koju niko ne čita (Paradox of the Active User).
5. **Server je istina, vidljivo.** Nacrt plana je šrafiran i označen „Nije rezervisano“; tek posle potvrde servera postaje pun. Konflikt (409) čuva korisnikov unos i pokazuje tačno koji segment ili resurs je problem (H5, H9).

## Informaciona arhitektura i navigacija

Osam backend modula se mapira na **5 stavki levog menija** (Hick's Law, 5–7 na vrhu). Partneri, Dokumenti i Izveštavanje nemaju svoju stavku: partner se otvara iz naloga ili pretrage, dokumenti žive na nalogu/turi, a izveštaji su pregledi unutar svakog prostora.

&#91;embedded content: informaciona arhitektura · 5 radnih prostora + pretraga + podešavanja\]

Meni vidi samo ono za šta korisnik ima pravo; vozač nikad ne vidi office aplikaciju. Dubina je najviše 2 nivoa: lista → detalj objekta. Sve ostalo je panel ili tab na detalju.

| Pravilo | Primena |
| --- | --- |
| Objekt-centrična navigacija | svaki nalog, tura, vozilo, partner i faktura ima svoj URL i istu šemu detalja: zaglavlje + traka toka + tabovi + bočni panel istorije |
| Prelinkovanje (polihijerarhija) | nalog pokazuje svoje ture; tura pokazuje sve naloge na njoj (u opsegu prava); faktura pokazuje naloge i uplate |
| Pretraga kao prva navigacija | Ctrl+K traži po broju naloga, registraciji, partneru, broju fakture; rezultat grupisan po tipu objekta |
| Filteri u URL-u | svaka lista čuva filtere i izabrani detalj u URL-u; sačuvani pogledi po korisniku („Moji nalozi ove nedelje“) |
| Breadcrumb | Dispečing / Ture / T-2026-0412 — uvek put nazad |

## Ključni UX obrasci

Ovih sedam obrazaca se ponavlja svuda; kad ih korisnik nauči jednom, zna ceo sistem (H4, Law of Similarity). Svaki je prikazan u dizajnu ekrana koji ide uz ovaj dokument.

| Obrazac | Gde | Šta rešava | Princip |
| --- | --- | --- | --- |
| **Traka toka posla** (4 segmenta: Plan · Izvršenje · Dokumenti · Naplata) | zaglavlje naloga, red u listi naloga | apstraktne nezavisne statuse pretvara u jednu sliku; svaki segment je klikabilan | H1, H2, Goal-Gradient |
| **Inbox izuzetaka** | Radni pregled | korisnik ne traži problem, problem dolazi njemu; jedno dugme „Reši“ | Tesler, Zeigarnik |
| **Planer u 3 kolone** (Roba za planiranje → Ture → Resursi) | Dispečing | lot i etapa postaju kartica koja se prevlači na turu; kapacitet po segmentu kao mini grafikon | Direct manipulation, Fitts |
| **Nacrt vs potvrđeno** | plan, obračun, faktura | šrafiran nacrt „Nije rezervisano“, pun potvrđen; dugme „Potvrdi plan“ uvek pokazuje broj problema | H1, H5 |
| **Konflikt bez gubitka** (409/422) | sve forme | unos ostaje; banner imenuje segment/resurs i nudi „Učitaj novu verziju i uporedi“ | H3, H9 |
| **Iznos sa poreklom** | finansije, obračun | svaki iznos: valuta + oznaka Procena/Ugovoreno/Stvarno; klik otvara raspodelu „300 + 900 + 40 = 1.240“ | H2, Recognition |
| **Bočni panel istorije** | svaki detalj | ko, kada, zašto; operativni događaji i audit na istom mestu | H1, poverenje |

**Stanja koja moraju biti dizajnirana za svaki ekran:** prazno (sa jednom akcijom, npr. „Nema neplanirane robe — sve je raspoređeno“), učitavanje (skeleton, ne spinner preko celog ekrana), greška sa request ID, bez prava (objašnjava koje pravo nedostaje i ko ga dodeljuje), sakrivena finansija (polje se ne prikazuje uopšte, ne „\*\*\*“).

**Efikasnost za suverene korisnike:** prečice prikazane pored akcija (N = novi nalog, P = potvrdi plan, / = pretraga), inline izmena u tabelama, gusta tabela sa podesivim kolonama, sačuvani pogledi. Dispeč tabla se osvežava na 30 s dok je vidljiva, uz oznaku „Ažurirano pre 12 s“.

## Vozačka PWA

Vozač ima jedan ekran po zadatku i jedno veliko dugme za sledeću radnju; sve ostalo je sekundarno. Ciljne površine najmanje 48×48 px, kontrast AA, rad jednom rukom (dugme u donjoj trećini).

1. **Moje ture** — aktuelna tura na vrhu kao velika kartica (sledeće stajanje, vremenski prozor, broj stajanja), ispod naredne i 7 dana istorije.
2. **Tura** — vertikalna lista stajanja kao vremenska linija; trenutno stajanje istaknuto; dugme „Potvrdi pregled ture“ kada postoji nova verzija plana (crveni baner „Plan je izmenjen“).
3. **Stajanje** — adresa (otvara spoljnu navigaciju), kontakt (poziv), roba, instrukcije; dno ekrana: jedno dugme sa sledećim logičnim događajem (Prijavi dolazak → Prijavi završen utovar → Prijavi polazak).
4. **Dokument / problem / račun** — kamera → pregled fotografije → vrsta (CMR, POD, račun, oštećenje) → Pošalji. Stanje slanja: Šalje se… → Primljeno (tek posle potvrde servera) ili „Nije poslato — nema veze. Pokušaj ponovo“.

Bez veze: siva traka na vrhu „Nema interneta — radnje se ne šalju“, dugmad za upis onemogućena sa objašnjenjem. Nema skrivenog reda; ponovni pokušaj koristi isti Idempotency-Key (T17, T28). Vozač nikad ne vidi cene, maržu ni fakture.

## Stanja plana ture

Plan ture je najapstraktniji objekat u sistemu, pa ga UI modeluje kao eksplicitnu mašinu stanja (statechart): svako stanje ima svoj izgled, a nemoguća stanja se ne mogu prikazati. Samo potvrđen plan blokira robu i resurse.

&#91;embedded content: stanja plana ture · 7 stanja, 1 povratna petlja\]

Svaki prelaz ima okidač, pravilo i povratnu informaciju (Saffer). Potvrda je jedina akcija koja čeka server: dugme prelazi u „Proveravam…“ posle 300 ms, a posle 10 s nudi „Proveri rezultat“ sa istim Idempotency-Key. Izmena već viđenog plana pravi novu verziju i briše vozačevu potvrdu, pa se nalog vraća u Radni pregled kao „Vozač nije potvrdio izmenjen plan“.

| Prelaz | Okidač | Povratna informacija u UI |
| --- | --- | --- |
| Nacrt → Validiran | automatski posle svake izmene, ili „Proveri“ | broj problema na dugmetu, problem označen na segmentu/resursu |
| Validiran → Potvrđen | „Proveri i potvrdi plan“ (P) | šrafura nestaje, toast „Plan potvrđen · verzija 4“, istorija |
| Validiran → Konflikt | server vrati 409/422 | baner sa uzrokom, lokalni unos ostaje, „Učitaj novu verziju i uporedi“ |
| Potvrđen → Vozač video | vozač tapne „Potvrdi pregled ture“ | kvačica pored vozača na dispeč tabli |
| Vozač video → U izvršenju | prvi operativni događaj | traka toka: Izvršenje u toku; etape se više ne premeštaju tiho |

## Service blueprint: od upita do uplate

Blueprint povezuje šta korisnik radi na ekranu sa onim što moduli rade iza linije vidljivosti. Tri faze su trenuci istine: ako potvrda plana, prijem dokumenta ili izdavanje fakture zakaže, korisnik gubi poverenje u ceo sistem.

&#91;embedded content: service blueprint · 6 faza × 4 trake, 3 trenutka istine\]

Vreme teče odozgo nadole da bi tekst bio čitljiv u koloni dokumenta. Dijagram je napravljen iz priručnika, ne iz istraživanja, pa je hipoteza koju treba potvrditi.

| Trenutak istine | Šta može da pukne | Dizajnerski odgovor |
| --- | --- | --- |
| Potvrda plana | dispečer ne zna zašto je plan odbijen; vozač vozi po staroj verziji | uzrok na segmentu/resursu, unos ostaje; nova verzija vraća stavku u Radni pregled |
| Dokumenti | fotografija CMR-a stigne, ali je nečitljiva; isporuka se ne može fakturisati | pregled fotografije pre slanja; „Primljeno“ tek posle servera; odbijen dokument vraća zadatak vozaču sa razlogom |
| Faktura i naplata | avans se oduzme dvaput, broj fakture se ponovi | „iznos sa poreklom“, potvrda servera pre uspeha, raspodela uplate pokazuje isti novac na oba dokumenta |

Sledeći korak (journey-mapping, faza Align): radionica od 2 sata sa jednim dispečerom, vozačem i računovođom pilot firme, uz ovaj blueprint i 4 ekrana kao materijal.

## Revizija pristupačnosti i teksta

Statička revizija 4 ekrana (WCAG 2.2 AA + UX writing) našla je 10 problema; svih 10 je ispravljeno u dizajnu. Tekst prolazi kontrast svuda (najniži 5,5:1), ali su statusne trake nosile značenje samo bojom. Provera tastaturom i čitačem ekrana ostaje za prototip u kodu.

| Nalaz | WCAG / princip | Težina | Ispravka u dizajnu |
| --- | --- | --- | --- |
| Segmenti trake toka razlikuju se samo bojom; „u toku“ 2,7:1 i „problem“ 2,9:1 prema beloj | 1.4.1, 1.4.11 | Visoka | boje #4D72DB (4,4:1) i #D06A00 (3,7:1) + oznake ✓ ● ! ◐ uz tekst stanja |
| Legenda trake bez boja (samo ■) | 1.4.1 | Visoka | legenda sa bojama i rečima: završeno, u toku, problem, nije počelo |
| Hitnost stavki u inboxu samo bojom trake | 1.4.1 | Visoka | tekstualna oznaka HITNO / DANAS / PRAĆENJE ispred naslova |
| Planer radi samo prevlačenjem | 2.5.7 Dragging | Visoka | dugme „Dodeli turi ▾“ na svakom lotu |
| Onemogućeno „Izdaj konačnu fakturu“ nije dostupno tastaturom, razlog se ne čita | 4.1.2, 3.3.2 | Srednja | `aria-disabled` + `aria-describedby` na „Nedostaje POD za etapu 2“ |
| Ikona ⓘ za doprinos nije fokusabilna | 2.1.1, 1.4.13 | Srednja | pravo dugme sa `aria-describedby` na tooltip |
| Nema linka za preskakanje menija ni vidljivog fokusa | 2.4.1, 2.4.7 | Srednja | „Preskoči na sadržaj“ + `:focus-visible` okvir 3 px |
| „Stigao na istovar“ pretpostavlja muški rod (i „Video sam turu“ u priručniku) | inkluzivan jezik | Srednja | „Prijavi dolazak“, „Potvrdi pregled ture“ |
| „Prvo: POD za etapu 2“ ne kaže šta nedostaje | jasnoća (H9) | Niska | „Nedostaje POD za etapu 2“ |
| „2 problema“ bez glagola; konflikt nudi nemoguć redosled | jasnoća, H9 | Niska | „2 problema za rešavanje“; „…ili promeni redosled stajanja“ |

**Pravila teksta za ceo proizvod:** dugmad su glagol + objekat („Evidentiraj uplatu“, ne „Potvrdi“); greška = šta nije uspelo + zašto + šta da uradiš; status u prošlom vremenu („Plan potvrđen“); vozačka aplikacija koristi rodno neutralne glagole u imperativu; iznos uvek sa valutom i osnovom (Procena / Ugovoreno / Stvarno).

## Plan isporuke i otvorena pitanja

Faze iz priručnika ostaju; uz svaku ide backend rad u .NET-u i UX rad koji je može testirati sa stvarnim korisnicima.

| Faza | Backend (.NET + Postgres) | UX isporuka |
| --- | --- | --- |
| 0–1 | Inflow skeleton: Bootstrapper, Shared, tenancy middleware, provisioning baze po firmi, Access modul, outbox/inbox | dizajn sistem (tokeni, tabela, traka toka, banneri), prijava, Radni pregled prazan |
| 2 | Parties, Sales (nalog), Transport osnovno, Fleet rezervacije sa `EXCLUDE` | detalj naloga, lista naloga, jednostavan planer za 1 turu |
| 3 | deljenje lota, etape, zbirna tura, kapacitet po segmentu, angaž. prevoz | planer u 3 kolone, prikaz konflikta po segmentu |
| 4 | Documents, vozački API, idempotentni događaji | vozačka PWA, test na 2 telefona |
| 5 | Finance: troškovi, obračuni, fakture, avansi, raspodela uplata | obračun ture, faktura, naplata sa „iznos sa poreklom“ |
| 6–7 | Reporting projekcije, upiti/ponude, servis, restore probe | pregledi, sačuvani pogledi, usability test sa dispečerom i vozačem |

**Doneto 1. decembra:**

| Odluka | Izbor | Napomena |
| --- | --- | --- |
| Backend | .NET 10 (LTS) | Inflow kod sa .NET 6 se podiže pri kopiranju |
| ID-jevi | UUIDv7 | `Guid.CreateVersion7()` u .NET-u, kolona `uuid` u Postgres-u; sortira se po vremenu |
| Frontend | React + Vite + TypeScript, shadcn/ui (Radix + Tailwind), TanStack Query i Table, React Hook Form + Zod | isti stack za office i vozačku PWA (`vite-plugin-pwa`); shadcn komponente su pristupačne i kod je naš, pa se lako usklađuju sa dizajnom |
| API dokumentacija | OpenAPI iz .NET 10 (`Microsoft.AspNetCore.OpenApi`) + Swagger UI i ReDoc | Swagger UI za isprobavanje, ReDoc za čitanje |
| TypeScript tipovi | orval generiše tipove i TanStack Query hookove iz istog OpenAPI fajla | frontend se ne kompajlira ako backend promeni ugovor |
| Hosting (pilot) | Hetzner Cloud, EU lokacija | jedan server: Docker Compose sa API, worker, Postgres; backup (pgBackRest) na Hetzner Object Storage ili Storage Box u drugoj lokaciji |

**Otvoreno:**

- [ ] Pristup VitaCare repozitorijumu (povezati GitHub u Claude podešavanjima) da se uskladi sa njihovim varijantama Inflow šablona.
- [ ] Da li čuvati Saga modul od početka ili tek uz O13 (otkazivanje započetog posla).
- [ ] Usability test planera (card sort za nazive menija: „Za planiranje“ vs „Neplanirana roba“).
- [ ] Veličina Hetzner servera za pilot (posle procene broja vozača i dokumenata).
