# Airsoft

Multiplayerová FPS ze světa airsoftu pro až 8 hráčů. Školní projekt DPM (Denis Řezníček).
Unity 6.6 (URP), Netcode for GameObjects, Unity Relay.

- **Stáhnout hru (v0.4.0, macOS a Windows):** <https://rezdenssps.itch.io/airsoft>
- **Repozitář:** <https://github.com/rezdenSSPS/arbes>
- **Vývojový deník:** [DEVLOG.md](DEVLOG.md)
- **Build a vydání:** [docs/BUILD.md](docs/BUILD.md)
- **Návrh UI (Claude Design canvas):** <https://claude.ai/artifact/H16xM5KTXvKWrjhFWzd41d>

## O hře

Hráči se utkají na šesti low-poly mapách s replikami airsoftových zbraní (GBB pistole, AEG, pružinové pušky).
Místo okamžitého zásahu (hitscan) létají skutečné kuličky (BB) s úsťovou rychlostí, gravitací, hop-upem a odporem
vzduchu. Zásahy ověřuje server. Hra má 13 režimů: kooperaci proti AI, klasický deathmatch, airsoftový Milsim
(„jeden zásah = HIT“, dojdi zpět na základnu), objektivové režimy (vlajky, body, bomba, VIP, medik) i party režimy
(Infection, Juggernaut, One in the Chamber). Na kuličky působí vítr a jejich váha, po zápase se rozdávají ocenění.

V lobby je editor postavy (tělo, čepice, brýle/maska, barvy), hlasování o mapě, boti do volných míst a lokální
profil se statistikami, XP a odemykáním vzhledu. **Texty ve hře jsou anglicky.**

## Mapy

| Town | Warehouse |
|---|---|
| ![Mapa Town shora](Assets/Resources/MapPreviews/AirsoftArena.png) | ![Mapa Warehouse shora](Assets/Resources/MapPreviews/AirsoftWarehouse.png) |
| 80 × 80 m: křižovatka, domy, park, kontejnerový sklad. Scéna `AirsoftArena`. | 60 × 60 m, boj na krátkou vzdálenost: hala s regály, kanceláře, nakládací dvory. Scéna `AirsoftWarehouse`. |

| Outpost | Forest |
|---|---|
| ![Mapa Outpost shora](Assets/Resources/MapPreviews/AirsoftOutpost.png) | ![Mapa Forest shora](Assets/Resources/MapPreviews/AirsoftForest.png) |
| 68 × 47 m, obezděný areál podle návrhu MAP 01: dvě spawnové místnosti, otevřený střed (MID), šest chodeb (LINK, SHORT, LONG), 17 krytů. Scéna `AirsoftOutpost`. | 80 × 80 m les: tábory týmů, vyschlý potok s lávkou uprostřed, dva sruby, ~130 stromů, keře, balvany a padlé kmeny. Scéna `AirsoftForest`. |

| Harbor | Alpine |
|---|---|
| ![Mapa Harbor shora](Assets/Resources/MapPreviews/AirsoftHarbor.png) | ![Mapa Alpine shora](Assets/Resources/MapPreviews/AirsoftAlpine.png) |
| 76 × 54 m přístavní molo se třemi cestami: paluba zakotvené lodi (o 1,5 m výš, tři lávky, průchozí můstek), kontejnerový dvůr pod portálovým jeřábem se dvěma průchozími kontejnery a sklad s regály. Scéna `AirsoftHarbor`. | 76 × 76 m zasněžená horská základna: zamrzlé jezero uprostřed, dvě dvoupatrové chaty s balkony a schody, sněhové zákopy, vyhlídky na kopcích, lanovka. Sněží (`Snowfall`). Scéna `AirsoftAlpine`. |

Obrázky jsou náhledy map shora, které editor vykresluje pro hlasování v lobby (`Assets/Resources/MapPreviews`).
Všechny mapy mají body pro všechny režimy. Na Town, Warehouse, Forest a Alpine začínají Červení na severu a Modří na jihu,
na Outpostu (Room 1 / Room 2) a v Harboru Červení na západě a Modří na východě. Outpost, Forest a Alpine jsou středově
souměrné, Harbor zrcadlově (západ / východ), takže oba týmy mají stejné cesty. Tyto mapy jsou vymodelované v Blenderu (viz [Mapy z Blenderu](#mapy-z-blenderu)).

## Jak hrát

### Instalace
Hru stáhneš z [itch.io](https://rezdenssps.itch.io/airsoft), nejpohodlněji přes aplikaci [itch](https://itch.io/app).
Build není podepsaný: na Windows může SmartScreen hlásit neznámého vydavatele, na macOS je potřeba povolit spuštění
(postup je v [docs/BUILD.md](docs/BUILD.md), část *5. Pro hráče*).

### Online (kódem)
1. Hostitel: záložka **ONLINE** → **HOST GAME**. Hra se přihlásí ke službám Unity a založí místnost přes Unity Relay.
2. V lobby se ukáže **JOIN CODE** (kliknutím se zkopíruje). Pošli ho ostatním.
3. Ostatní: **ONLINE** → vložit kód do **JOIN CODE** → **JOIN**.

Potřebuje internet, port-forwarding není potřeba.

### LAN
1. Hostitel: záložka **LAN** → **HOST ON LAN** (UDP port 7777).
2. Ostatní: **LAN** → do **HOST IP ADDRESS** napsat IP adresu hostitele → **JOIN**. Na stejném počítači `127.0.0.1`.

Pokud se nikdo nepřipojí, může hostitele blokovat firewall (povol hru, případně UDP port 7777). Když port 7777
už používá jiná spuštěná hra na stejném počítači, hostování skončí chybou s možností to zkusit znovu.

### Lobby
- Hostitel vybírá režim (karty, nebo klávesa **M**; seznam režimů se posouvá kolečkem myši), časový limit
  (Off / 5 / 10 / 15 min), počet botů (posuvník **BOTS** 0–7, 0 = bez botů) a obtížnost botů (Easy / Normal / Hard / **Expert** – Expert reaguje skoro hned a skoro nemine). Boti se vejdou jen do
  volných míst (lobby má 8 míst), takže když se připojí další hráči, boti uvolní místo a po odchodu hráče se vrátí.
- Každý hráč si nastaví jméno (callsign), postavu (**CUSTOMIZE**), hlasuje o mapě a dá **READY UP** (klávesa **R**).
  Hlasovat jde i pro **RANDOM MAP**: mapa se vylosuje při startu z map, které zvolený režim umí, a pokud to jde,
  jiná než naposledy hraná. Host může zamknout i náhodnou mapu.
- Hostitel spustí zápas tlačítkem **START MATCH**. Karta režimu, pro který mapa nemá potřebné body, je zašedlá.
- **Random mode** – místo režimu může host zvolit kartu **RANDOM MODE** (první v seznamu, nebo klávesou **M**). Režim se
  vylosuje až po stisku START MATCH z režimů, které mapa umí, a nezopakuje se ten minulý (pokud je z čeho vybírat).
  S RANDOM MAP se vylosuje platná dvojice mapa + režim. Časový limit a boty jde nastavit dál, platí, pokud je režim používá.
- V režimech bez botů (Co-op) se řádky BOTS / BOT DIFFICULTY skryjí.
- Host může v hlasování o mapě tlačítkem **LOCK** vybrat mapu sám (hlasy se pak nepočítají, ostatní vidí „LOCKED BY HOST“);
  **UNLOCK** vrací rozhodnutí hlasování.
- **Chat:** ikona bubliny vlevo dole (vedle LEAVE) otevře chat lobby, oranžové číslo ukazuje nepřečtené zprávy. Enter zprávu
  odešle (a chat otevře), Esc nebo ikona ho zavře. Max. 120 znaků, nejvýš 3 zprávy za 2 s. Historie vydrží i po návratu
  ze zápasu, po odpojení se smaže. Když je chat otevřený, klávesy R a M nic nedělají.
- Okna Armory, Profil a Účet se zavírají tlačítkem CLOSE nebo klávesou Esc.
- **Armory** (tlačítko ARMORY v hlavním menu): všech 10 replik na kartách – model se otáčí ve 3D, pod ním název, krátký popis
  (co to je a k čemu), poškození / kadence / zásobník a cena. Startovní zbraně mají STARTER, koupené OWNED, zamčené
  podle ranku jsou vybledlé a ukazují potřebný rank. Koupená zbraň má pod modelem řadu **povrchových úprav**
  (Factory, Desert od úrovně 3, Woodland 5, Urban 7, Arctic 10, Crimson 13, Midnight 16, Gold 20): kliknutím na odemčenou
  se replika přebarví (pažba, předpažbí a plasty, u některých i kov), zamčená ukáže potřebnou úroveň. Volba se ukládá
  pro každou zbraň do profilu a platí pro tvou zbraň z pohledu první osoby; ostatní hráči vidí tovární povrch.
  Pod kartami výběr váhy kuliček.
- **Pravidla zápasu** (tlačítko **RULES** dole vedle chatu, odznak CUSTOM = něco se liší od normální hry): host nastaví
  zdraví (50–200 HP, i boti), rychlost pohybu (75–150 %), skok (normální / vysoký / „měsíc“ s nízkou gravitací),
  čas respawnu (1 / 3 / 6 / 10 s), životy (∞ / 1 / 3 / 5 – kdo je vyčerpá, už se nevrátí; vyhrává poslední hráč / tým,
  platí ve FFA, TDM, Gun Game, CTF a Domination) a nekonečnou munici. Ostatní pravidla jen vidí. Volba se hostiteli pamatuje,
  RESET TO NORMAL vrací běžnou hru. Zbývající životy ukazuje HUD nad ukazatelem zdraví.

## Ovládání

| Akce | Klávesa |
|---|---|
| Pohyb | W A S D |
| Sprint | Shift (omezený výdrží – ukazatel u zdraví); při sprintu se zorné pole mírně rozšíří |
| Náklon (lean) | Q / E (držet) |
| Přikrčení | C / Ctrl (v nastavení přepnutí nebo držení) |
| Skok | Space (skok drží rychlost z odrazu, nezrychluje; po dopadu krátké zpomalení) |
| Střelba | levé tlačítko myši |
| Míření / puškohled | pravé tlačítko myši |
| Bang (eliminace na blízko bez výstřelu) | V |
| Kouřový granát (gadget, vestoje; 2 na život, v liště zbraní dole jako slot **G** s počtem) | G |
| Otřít zamlžené brýle | F |
| Přebití | R (ruka v rukavici vymění zásobník, u brokovnice zasouvá náboje, u revolveru rychlonabíječ) |
| Prohlídka zbraně | T (zruší ji střelba, míření, přebíjení, sprint nebo přepnutí) |
| Zbraně | 1 – 0, kolečko myši |
| Scoreboard | Tab (držet) |
| Velká mapa (celá aréna, ty, spoluhráči, cíle režimu) | M (znovu M zavře) |
| Interakce | E (držet): položit / zneškodnit bombu, evakuace VIP, oživení medikem |
| Vzdát se (Medic, když jsi dole) | G (držet) |
| Další spoluhráč při sledování (Bomb) | levé tlačítko myši / Space |
| Pauza, nastavení | Esc |
| Lobby: ready / změna režimu (host) | R / M |

Barva rozhraní (*Settings → Interface*): 8 barev (Blaze – oranžová, Green, Blue, Violet, Yellow, Teal, Pink, Red) pro tlačítka, zvýraznění, šipku minimapy a akcenty v HUDu; projeví se hned. Týmové barvy (červená / modrá) zůstávají.

Nastavení (*Settings*): citlivost myši a v puškohledu, invertovaná osa Y, FOV, rozlišení, celá obrazovka, V-Sync,
kvalita, post-processing, barva a velikost zaměřovače, ukazatele zdraví nad hlavami, killcam, pohupování kamery
při chůzi, minimapa. Ukládá se do PlayerPrefs.

Pravidla zápasu volí host v lobby (platí pro všechny):
- **Vítr** OFF / LIGHT / STRONG: na začátku zápasu se losuje směr a síla (u LIGHT asi 2,5 m/s, u STRONG asi 5 m/s ± 20 %).
  Na Town a v Harboru fouká naplno, na Outpostu a Alpine 0,8×, v lese 0,6× (stromy), ve Warehouse (uvnitř) vůbec. Vítr ukazují rukávy
  u spawnů obou týmů a čip se šipkou pod minimapou. Vítr je i slyšet (`WindAmbience`): hlasitost podle síly, s nárazy,
  pod střechou tlumeně; vypíná se spolu s ambiencí v nastavení zvuku.
- **Zamlžování brýlí** ON / OFF: buď se mlží všem stejně rychle (bez ohledu na typ brýlí), nebo nikomu. Otírá se klávesou F.
- **Noc** (NIGHT) OFF / ON: zápas se hraje v noci. Slunce je slabý modrý měsíc, obloha, okolní světlo a mlha jsou tmavé,
  pouliční lampy na mapě svítí teplým světlem a každý hráč má čelovku (světlo před sebou vidí jen on). Boti a co-op
  nepřátelé vidí v noci jen na 60 % vzdálenosti. Minimapa zůstává denní, aby byla čitelná.

## Herní režimy

| Režim | Typ | Cíl | Boti |
|---|---|---|---|
| Co-op Survival | spolupráce | přežít vlny AI nepřátel (bez časového limitu) | – |
| Free-for-All | každý sám | 15 killů | ano |
| Team Deathmatch | Red vs Blue | 40 killů týmu | ano |
| Gun Game | každý sám | každý kill = další zbraň, projít všech 10 | ano |
| Milsim | Red vs Blue | zásah = HIT, zasažený dojde na základnu; 30 zásahů | ano |
| Capture the Flag | Red vs Blue | 3 doručení vlajky | ne |
| Domination | Red vs Blue | držet body A, B, C; 200 bodů | ne |
| Medic | Red vs Blue | HIT = hráč padne, medik ho oživí; 25 tiketů pro tým 4 hráčů | ne |
| Bomb | Red vs Blue, kola | položit bombu na A/B nebo ji zneškodnit, v kole bez respawnu; 4 kola | ne |
| VIP Escort | Red vs Blue, kola | dovést VIP k evakuaci, nebo ho vyřadit; 3 kola | ne |
| Infection | Survivors vs Infected | infikovaní (bez zbraně) označují přeživší na blízko (LMB / V), označený přeživší se mění v infikovaného; přeživší musí vydržet 4 min | ano |
| Juggernaut | všichni proti jednomu | juggernaut má RPK, je pomalejší a nesprintuje; ostatní se navzájem nezraní. Padne po N zásazích (roste s počtem hráčů, 8 při 8 hráčích; bang = 3 zásahy) a kdo ho sejme, stává se novým juggernautem. 15 killů | ano |
| One in the Chamber | každý sám | jen 1911, každý život 1 BB, jakýkoli zásah zabíjí, kill = +1 BB; 3 životy, vyhrává poslední, kdo přežije | ano |

**Začátek zápasu:** po načtení mapy proletí kamera jako dron nad místy, o která v režimu jde (základny, body A/B/C,
místa bomby, trasa VIP), pak se snese do očí hráče a odpočítá se 3-2-1. Do té doby se nikdo nehýbe ani nestřílí
(ani boti) a časový limit začne běžet až od startu. V Bomb a VIP Escort je to zároveň příprava prvního kola.

Časový limit z lobby platí ve všech režimech kromě Co-op, Bomb, VIP Escort a Infection (ty mají vlastní časování). Po vypršení
vyhrává lepší skóre (Juggernaut a One in the Chamber: nejvíc killů, v One in the Chamber při shodě víc zbylých životů),
při přesné shodě je remíza. V týmových režimech je vypnutý friendly fire. Po spawnu mají hráči 3 s ochranu, která
skončí prvním výstřelem.

**Trénink** (tlačítko **TRAINING** v hlavním menu): soukromá hra jen na tvém počítači (nikdo se nepřipojí) rovnou
v Town – Free-for-All jen pro tebe, bez botů a bez časového limitu, vždy ve dne. Stojíš na západním konci hlavní ulice
a podél ní je 6 sklopných terčů na 8–48 m s cedulkou vzdálenosti; zásah terč sklopí a za ~2 s se zase zvedne. Panel
vlevo tě provede ovládáním krok po kroku (pohyb, sprint, skok a přikrčení, střelba, míření, přebití, kouřový granát,
velká mapa) a každý splněný krok sám odškrtne; pak můžeš střílet dál. Odchod přes pauzu (Esc). Nastavení lobby, která
trénink dočasně změní (režim, boti, mapa, noc), se pak vrátí; nic se neukládá a trénink nedává XP.

**Velká mapa** (M): celá aréna shora (stejný snímek jako minimapa), vždy severem nahoru; tvoje šipka, spoluhráči
(jako na minimapě – ve FFA nikdo) a cíle režimu: body v Domination v barvě vlastníka, vlajky v CTF (i u nosiče),
místa A/B a bomba v Bomb (útočníci ji vidí vždy, obránci až položenou). Hra mezitím běží, můžeš se hýbat; pauza
nebo konec zápasu mapu zavře.

V zápase je vpravo nahoře **tabulka lídrů**: pořadí jako na scoreboardu (Tab), prvních pět hráčů s počtem killů
(v Milsimu a Medicu zásahů), v týmových režimech v barvách týmů; vlastní řádek je zvýrazněný a když nejsi v první
pětce, přidá se dole s tvým pořadím. Kill feed je pod ní. Lišta zbraní dole ukazuje jen zbraně, které v tomto
režimu můžeš použít (koupené a povolené, v Gun Game jen aktuální).

Po zápase výsledková obrazovka ukáže až 4 **ocenění** (Ghost, Rambo, Bang Master, Sharpshooter, Patient Zero,
Last Survivor, Giant Slayer, Clear Eyes). Každé dá držiteli +25 XP a +40 Credits.

## Zbraně

Pořadí slotů (klávesy 1–0) je zároveň pořadí v Gun Game:
1911 GBB pistole, CO2 revolver, Uzi GBB, P90 AEG, pružinová brokovnice M870 (3 kuličky na výstřel), AK AEG,
RPK podpůrná AEG, M14 DMR, pružinová opakovačka, L96 pružinová odstřelovačka.
Statistiky jsou v `Assets/Scripts/FPS/WeaponData.cs`.

V pohledu z první osoby drží zbraň obě ruce v rukavicích (`ViewmodelHands`): pravá ruka je pořád na rukojeti,
levá u pistolí a revolveru podpírá zespodu (držení obouruč), u samopalů a pušek drží předpažbí. Při přebití a
prohlídce se ruce plynule přesunou do animace a po ní zpátky na zbraň.
Ruce se skládají v kódu z hladkých tvarů: dlaň, prsty jako jedna síť ohýbaná třemi klouby, taktická rukavice
s chráničem kloubů a rukáv. Snímky všech držení udělá *Tools → Airsoft → Play Check: Hands View* (`Logs/Hands_*.png`).

**Váha kuliček** (Armory): 0,20 g a 0,25 g (výchozí) jsou zdarma, 0,28 g a 0,32 g se kupují. Těžší kulička vyletí
pomaleji, ale méně ji brzdí vzduch a méně ji unáší vítr, takže na dálku drží dráhu líp.

## Pro vývojáře

### Otevření projektu v Unity
1. Nainstaluj **Unity 6000.6.0f1** (Unity 6.6) přes Unity Hub. Pro build na druhou platformu přidej modul
   *Mac Build Support (Mono)* nebo *Windows Build Support (Mono)*.
2. Naklonuj repozitář:
   ```bash
   git clone https://github.com/rezdenSSPS/arbes.git
   ```
3. Unity Hub → **Add → Add project from disk** → složka `arbes`. První import trvá déle; skript `AirsoftAssetSetup`
   navíc jednou přeimportuje modely Quaternius s nastavením projektu.
4. **Play** spustí vždy scénu `AirsoftLobby`, ať je otevřená jakákoli scéna (nastavuje to `AirsoftSceneBuilder`).
5. Multiplayer v editoru: balíček Multiplayer Play Mode. Virtuální hráč se sám připojí na `127.0.0.1:7777`.
   Hlavní editor buď hostuje ručně (LAN → HOST ON LAN), nebo se zapnutým *Tools → Airsoft → MPPM Auto-Connect
   (loopback)* hostuje sám a rovnou načte arénu.
6. Online (Relay) používá Unity Gaming Services projekt propojený v *Edit → Project Settings → Services*.

### Přegenerování scén (menu Tools → Airsoft)
Scény a prefaby nejsou ručně skládané, staví je editorové skripty v `Assets/Editor`. Přegenerování přepíše
dotčené scény, takže ruční úpravy v nich se ztratí.

| Položka menu | Co dělá |
|---|---|
| Rebuild All Scenes | `AirsoftSceneBuilder`: materiály, prefaby `FPSPlayer` a `Enemy`, scény `AirsoftLobby` a `AirsoftArena` (Town), build settings (ostatní mapy v seznamu nechá). Spustí se samo, když lobby nebo aréna chybí. |
| Rebuild Arena Only | jen mapa Town: prostředí (`AirsoftMapBuilder`), herní objekty a body režimů (`ObjectiveMapSetup`) |
| Rebuild UI Only | vymění UI objekty v lobby a Town za UI generované za běhu, mapu nechá |
| Update Arena Spawn Points | přepíše jen spawny v Town podle tabulek v `AirsoftSceneBuilder` |
| Check Spawn Points | report: umístění spawnů, silnice, z jak velké části mapy je bod vidět |
| Update Arena Map Layout (objective points) | `ObjectiveMapSetup`: body režimů na Town (základny, A/B/C, místa bomby, VIP) |
| Build Warehouse Map | `AirsoftWarehouseBuilder`: celá scéna `AirsoftWarehouse` včetně NavMeshe, přidá ji do build settings |
| Build Outpost / Forest / Harbor / Alpine Map | `AirsoftBlenderMapBuilder`: scéna z FBX z Blenderu (kolize, materiály, světlo, NavMesh, spawny, body režimů), přidá ji do build settings |
| Render Map Previews | náhledy map pro lobby do `Assets/Resources/MapPreviews` |
| Check Map NavMesh | `MapNavCheck`: všechny spawny a body režimů na všech mapách leží na NavMeshi a dá se k nim dojít |
| Fix Network Prefab IDs | zapíše síťová ID prefabů `FPSPlayer` a `Enemy` (potom restartuj virtuální hráče MPPM) |
| Reimport Quaternius Assets | znovu importuje modely Quaternius |
| Check Objective Rules / Check Medic Rules | kontrola pravidel režimů bez sítě |
| Play Check: CTF / Domination / Bomb / VIP Escort / Medic | kontrola režimu v play módu (jen host) |
| MPPM Auto-Connect (loopback) | přepínač automatického hostování pro testy s MPPM |

`Assets/Resources/MapManifest.asset` (které režimy mapa umí) se obnoví při každém uložení scény s `MapLayout`.
Po přegenerování lobby zkontroluj, že `NetworkManager` v `AirsoftLobby` odkazuje na
`Assets/DefaultNetworkPrefabs.asset`. Bez toho host funguje, ale klienti se nespawnou (viz DEVLOG, opravy 2026-10-22).

Některé kroky jdou spustit i bez otevřeného editoru (batch mode), např.:
```bash
/Applications/Unity/Hub/Editor/6000.6.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -projectPath "$PWD" -executeMethod AirsoftFPS.Editor.AirsoftWarehouseBuilder.BuildWarehouse
```
Další metody: `AirsoftFPS.Editor.AirsoftWarehouseBuilder.RenderMapPreviews` (v batch mode jako samostatný druhý krok)
a `AirsoftFPS.Editor.ObjectiveMapSetup.UpdateArenaLayout`.

**Pozadí menu** jsou krátká videa ze skutečných zápasů (`Assets/Resources/MenuClips/m<mapa>_g<režim>_<n>.mp4`,
1280 × 720, 30 fps, 6 s, H.264 bez zvuku). Natáčí je `MenuShotsCapture` ve video módu (`MenuShotsCapture.Clips.cs`):
odehraje zápas s boty a natočí dva záběry bojujícího bota – kameru přes rameno, která ho sleduje, a pomalý oblet
kolem něj. Během natáčení běží hra na pevných 30 fps (`Time.captureFramerate`), takže je video plynulé, ať se snímek
kreslí jakkoli dlouho; kóduje se vestavěným `MediaEncoder` (ffmpeg není potřeba). Všechny zápasy najednou:
`tools/menu_clips.sh`, jen některé: `tools/menu_clips.sh 4 7` (Unity s projektem nesmí být otevřené). Menu videa
prolíná s mírným zoomem a dole ukazuje mapu a režim. Bez videí se použijí statické snímky
(`Assets/Resources/MenuShots`, `tools/menu_shots.sh`). Kontrola: `AirsoftFPS.Editor.MenuVideoCheck.RunBatch`.

Nová mapa potřebuje: scénu v build settings, záznam v `MapCatalog.Maps`, komponentu `MapLayout` s body režimů,
`SpawnPoint`y a náhled v `Resources/MapPreviews`.

### Mapy z Blenderu
Outpost, Forest, Harbor a Alpine jsou skripty pro Blender (`tools/Blender/build_<mapa>.py`, společné pomůcky
v `airsoft_bpy.py`), žádné ruční modelování. Skript postaví mapu, uloží `.blend` vedle sebe a vyexportuje
`Assets/Models/Maps/<Mapa>.fbx`; Unity z FBX postaví scénu (`Tools/Airsoft/Build <Mapa> Map`).
```bash
/Applications/Blender.app/Contents/MacOS/Blender -b --python tools/Blender/build_outpost.py -- "$PWD/Assets/Models/Maps/Outpost.fbx" "$PWD/tools/Blender/outpost.blend"
```
```bash
/Applications/Unity/Hub/Editor/6000.6.8f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -projectPath "$PWD" -executeMethod AirsoftFPS.Editor.AirsoftBlenderMapBuilder.BuildAll
```
Jen jedna mapa: přidej `-onlyMap Harbor`. Potom náhledy jako samostatný krok (`AirsoftWarehouseBuilder.RenderMapPreviews`). Co s objektem udělá Unity, říká jeho
jméno v Blenderu: `VIS_…` jen vizuál bez kolize, `MMH_…` navíc schované na minimapě (střechy, koruny stromů),
`COL_…` jen kolize, nic se nekreslí (pevná část střechy `MMH_…`, neviditelné zábrany), `GP_Light_n` světlo v místnosti,
`GP_…` prázdné objekty pro herní body (`GP_Spawn_R_n` / `GP_Spawn_B_n` / `GP_Spawn_F_n`, `GP_Enemy_n`,
`GP_RedBase`, `GP_BlueBase`, `GP_CP_A..C`, `GP_Bomb_A..B`, `GP_VipStart`, `GP_VipExtract`), `Probe_*` kontrola os,
vše ostatní dostane MeshCollider. Jméno materiálu v Blenderu určuje zvuk kroků a dopadů (`Surfaces.cs`: „Wood“,
„Sand“, „Ground“, „Metal“…).

### Build a vydání
Podrobně v [docs/BUILD.md](docs/BUILD.md). Jsou dvě cesty:
- **Lokálně** v Unity (batch mode) a nahrání na itch.io nástrojem **butler**. Takhle vznikla vydání v0.2.0, v0.2.1 a v0.4.0.
- **GitHub Actions** (`.github/workflows/build.yml`, GameCI): připravené, ale zatím nespuštěné, chybí secrety s Unity licencí.

### Struktura projektu
```
Assets/
  Scripts/FPS/               herní kód (namespace AirsoftFPS)
    MatchNet*.cs             stav zápasu a lobby, režimy, skóre, boti (MatchNet.Bots), hlasování o mapě (MatchNetMapVote)
    NetworkUI*.cs            menu, připojování, lobby (+ MapVote, Medic)
    FPSController.cs         pohyb hráče
    WeaponController.cs      střelba, přebíjení, serverové ověření zásahů
    WeaponData.cs            statistiky 10 zbraní
    BBBallistics.cs          let kuliček (sdílený klient/server), BBProjectile.cs = viditelná kulička
    Health.cs                zdraví, HIT, respawn, ochrana po spawnu
    PlayerSpawner.cs         výběr spawnu, SpawnPoint.cs, SpawnProtectionFX.cs
    EnemyAI.cs, EnemySpawner.cs   AI a vlny v Co-op
    BotBrain.cs              boti v PvP
    HUDManager.cs, KillCam.cs, MatchIntro.cs (průlet dronem a 3-2-1 na začátku), WorldHealthBar.cs
    AirsoftLook.cs, AirsoftGuns.cs, PlayerAvatar.cs, EnemyAnimator.cs, CharacterCustomizerUI.cs   postavy a zbraně
    PlayerProfile.cs         lokální profil, statistiky, XP
    MapCatalog.cs, MapLayout.cs, MilsimZone.cs, MinimapHidden.cs, AutoConnect.cs
    UI/                      UIKit (barvy, písma, prvky), UIPoly, GameSettings, SettingsScreen, Minimap, ProfileUI,
                             MenuShowcase (pozadí menu a lobby: videa / snímky ze hry)
    Objectives/              ObjectiveMode, RoundMode, CaptureTheFlag, Domination, Medic, BombMode, VipEscort,
                             ObjectiveHUD, MapManifest
  Editor/                    AirsoftSceneBuilder, AirsoftMapBuilder, AirsoftWarehouseBuilder, AirsoftBlenderMapBuilder,
                             ObjectiveMapSetup, AirsoftAssetSetup, kontroly *LogicCheck / *PlayCheck, MapNavCheck,
                             MenuShotsCapture (videa a snímky pro pozadí menu)
  Scenes/                    AirsoftLobby, AirsoftArena (Town), AirsoftWarehouse, AirsoftOutpost, AirsoftForest,
                             AirsoftHarbor, AirsoftAlpine
                             (+ složky s NavMeshem)
  Models/Maps/               Outpost.fbx, Forest.fbx, Harbor.fbx, Alpine.fbx (export z Blenderu)
  Prefabs/                   FPSPlayer, Enemy
  Resources/                 AirsoftUI/Fonts, MapPreviews, MenuClips + MenuShots (pozadí menu), MapManifest.asset
  ThirdParty/Quaternius/     low-poly modely (postavy, zbraně, budovy, ulice, příroda, rekvizity)
  DefaultNetworkPrefabs.asset   seznam síťových prefabů
tools/Blender/                skripty map pro Blender (+ .blend)
tools/menu_clips.sh          znovu natočí videa pro pozadí menu (zápasy s boty v batch módu)
tools/menu_shots.sh          znovu nafotí statické snímky (záloha bez videí)
.github/workflows/build.yml  CI build
docs/BUILD.md                návod na build a itch.io
DEVLOG.md                    vývojový deník
```

Pozůstatky ze začátku projektu, které nejsou v buildu: scény `Game`, `MainMenu`, `SampleScene`, skripty
`Assets/Scripts/MainMenu.cs`, `PauseMenu.cs`, `PlayerController.cs`, `ThirdPersonCamera.cs`, `Assets/Models/Weapons/M4A1.fbx`,
`Assets/TutorialInfo` + `Assets/Readme.asset` (ze šablony URP) a `airsoft.zip` v kořeni (starý macOS build z 2026-10-05).

## Použité assety a licence

| Co | Autor | Licence | Kde |
|---|---|---|---|
| Low-poly modely (postavy, zbraně, budovy, ulice, příroda, rekvizity) | [Quaternius](https://quaternius.com) | CC0 1.0 (public domain) | `Assets/ThirdParty/Quaternius` (`LICENSE.txt`) |
| Písma Barlow, Barlow Condensed | The Barlow Project Authors | SIL Open Font License 1.1 | `Assets/Resources/AirsoftUI/Fonts` (`Barlow-OFL.txt`, `FONTS-LICENSE.txt`) |
| Písmo JetBrains Mono | The JetBrains Mono Project Authors | SIL Open Font License 1.1 | `Assets/Resources/AirsoftUI/Fonts` (`FONTS-LICENSE.txt`) |
| TextMesh Pro (písma a ukázky) | Unity | součást Unity | `Assets/TextMesh Pro` |

Modely Quaternius jsou stažené z GitHub mirroru `beep2bleep/FreeAssetsByKenneyNLandQuaternius`. Modely AK47, Uzi
a BoltRifle byly převedené z .blend do FBX. Původ souboru `Assets/Models/Weapons/M4A1.fbx` (zástupný model z první
verze) v repu zdokumentovaný není.

Při vývoji byl použit AI asistent Claude Code (commity s `Co-Authored-By: Claude`).

## Známá omezení a co není otestované

Omezení v kódu:
- Munici a přebíjení ověřuje server autoritativně (odečet za výstřel, serverový reload). Poškození za sekundu omezuje i kadence zbraně.
- AI nepřátelé v Co-op střílejí okamžitým zásahem (raycast), ne kuličkami. Boti v PvP kuličky střílejí.
- Boti hrají ve všech PvP režimech včetně objektivových (CTF, Domination, Bomb, VIP Escort, Medic) — nesou/brání vlajku, drží body, pokládají/zneškodňují bombu, eskortují/honí VIP, oživují.
- Ekonomika a účty jsou zatím lokální (uloženo na počítači): Credits za zápas, nákup zbraní v ARMORY, přihlášení přes jméno/heslo. Gunsmith tuning statů zatím není (chce serverový sync kvůli ověřování zásahů).
- Hráč s ochranou po spawnu nedostane poškození, střelec ale i tak vidí hit marker.
- Při pádu pod mapu se hráč vrátí na spawn svého týmu.
- V Milsim se po návratu na základnu nedoplňuje munice.
- Profil a XP jsou jen lokálně v souboru na počítači (`airsoft_profile.json` v `persistentDataPath`), takže jdou ručně upravit.
  Virtuální hráči MPPM na jednom počítači sdílejí jeden profil.
- Buildy nejsou podepsané (macOS Gatekeeper, Windows SmartScreen).
- Workflow GitHub Actions ještě neběžel a v repu nejsou tagy vydání (`v0.2.0`, `v0.2.1`).
- Kosmetika: AK a RPK drží postava kousek dál vzadu (úchop se počítá podle zásobníku).

Co je a není ověřené (podle commitů a poznámek z vývoje):
- Ověřeno: kompilace, kontroly pravidel režimů v editoru (`ObjectiveLogicCheck`, `MedicLogicCheck`), kontroly
  v play módu s hostem (`ObjectivePlayCheck`, `MedicPlayCheck`), vykreslené snímky UI a postav.
- Ověřeno automatickými testy host + klient (2–3 instance v Unity batch módu na jednom počítači přes LAN, postavy
  ovládané virtuální klávesnicí a myší, viz DEVLOG 2026-10-23): všechny režimy na obou mapách, boti, hlasování
  o mapě, pozdní připojení, odchod hosta uprostřed zápasu, killcam a sledování spoluhráče, oživování v Medic se
  vzdáleným klientem, výsledková obrazovka a profil u klienta.
- Bez testu se skutečnými hráči: zápas s 8 hráči, hra přes internet (Relay) mezi více počítači a delší dobu,
  minimapa a editor postavy u klienta, výkon na slabších počítačích.
- Oprava `0d267c8` ukázala, že klienti se nějakou dobu vůbec nemohli spawnout, přestože host fungoval. Funkce
  ověřované jen s hostem je proto dobré před odevzdáním projít i s druhým počítačem.
