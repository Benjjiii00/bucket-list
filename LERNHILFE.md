# Lernhilfe: Bucket-List-Projekt

Alles hier bezieht sich auf den Code in diesem Repo. Die Links führen direkt zur jeweiligen Datei bzw. Zeile.

---

## 1. Das große Bild (lern das zuerst)

```
┌─────────────────────────┐   HTTP + JSON    ┌──────────────────────────┐   SQL    ┌──────────┐
│  FRONTEND (Browser)     │ ───────────────► │  BACKEND (ASP.NET Core)  │ ───────► │  MySQL   │
│  Vue 3 + TypeScript     │ ◄─────────────── │  C#, Port 5088           │ ◄─────── │ Datenbank│
│  Vite (Port 5173)       │   Antwort JSON   │  Controller + EF Core    │          └──────────┘
│  Leaflet (Karte)        │                  └──────────────────────────┘
│  axios (HTTP-Anfragen)  │ ──► externe APIs: Nominatim (Adresse), Open-Meteo (Wetter)
└─────────────────────────┘
```

**In einem Satz:** Das Frontend zeigt die Oberfläche an und schickt mit **axios** HTTP-Anfragen (GET/POST/PUT/PATCH/DELETE) an das Backend. Das Backend prüft dort das **JWT-Token**, speichert oder liest die Daten über **Entity Framework Core** in **MySQL** und schickt **JSON** zurück.

| Teil | Technologie | Wofür |
|---|---|---|
| Frontend | Vue 3, TypeScript, Vite | Oberfläche und Logik im Browser |
| Karte | Leaflet + OpenStreetMap-Kacheln | Weltkarte, Marker, Linien |
| HTTP | axios | Anfragen an das Backend |
| Routing | vue-router | Seiten `/`, `/login`, `/statistics`, `/places/:id` |
| Backend | ASP.NET Core Web API (.NET 9) | REST-API mit Controllern |
| ORM | Entity Framework Core + Pomelo (MySQL) | C#-Objekte ↔ Datenbanktabellen |
| Login | JWT + PasswordHasher | Authentifizierung |

---

## 2. Grundbegriffe, einfach erklärt

- **REST-API:** Das Backend bietet URLs („Endpunkte“) an. Die HTTP-Methode sagt, was passieren soll:
  - `GET /api/places` → alle Orte holen
  - `POST /api/places` → neuen Ort anlegen
  - `PUT /api/places/5` → Ort 5 komplett aktualisieren
  - `PATCH /api/trails/5/rating` → nur einen Teil ändern (die Bewertung)
  - `DELETE /api/places/5` → löschen
- **JSON:** Das Textformat, in dem die Daten hin- und hergeschickt werden, z. B. `{ "name": "Gardasee", "latitude": 45.6 }`.
- **Controller:** Eine C#-Klasse im Backend, die Anfragen entgegennimmt. Jede Methode bekommt ein Attribut wie `[HttpPost]` und ist damit für eine bestimmte URL und Methode zuständig.
- **Model:** Eine C#-Klasse wie `TravelPlace`, die beschreibt, wie ein Datensatz aussieht. Siehe [TravelPlace.cs](backend/Models/TravelPlace.cs).
- **ORM / Entity Framework Core:** Damit schreibst du kein SQL selbst. Du arbeitest mit C#-Objekten (`_dbContext.TravelPlaces.Add(place)`), und EF Core erzeugt daraus das `INSERT INTO ...`.
- **DbContext:** [BucketListDbContext.cs](backend/ORM/BucketListDbContext.cs) ist die „Verbindung“ zur Datenbank. Jedes `DbSet` steht für eine Tabelle (TravelPlaces, Users, Bikeparks, Trails). In `OnModelCreating` legst du Regeln fest, z. B. die maximale Länge eines Namens, eine eindeutige E-Mail oder dass beim Löschen eines Bikeparks auch seine Trails gelöscht werden (**Cascade Delete**).
- **Migration:** Eine versionierte Änderung am Datenbankschema (Ordner `Migrations/`). `dbContext.Database.Migrate()` in [Program.cs](backend/Program.cs) spielt sie beim Start automatisch ein.
- **Dependency Injection:** Der Controller erzeugt den DbContext nicht selbst. ASP.NET übergibt ihn über den Konstruktor (`public PlacesController(BucketListDbContext dbContext)`). Registriert wird er in `Program.cs` mit `AddDbContext`.
- **async/await:** Datenbank- und HTTP-Aufrufe brauchen Zeit. Mit `await` wartet die Methode, ohne das Programm zu blockieren. Das gilt im Frontend genauso wie im Backend.
- **Vue-Reaktivität:**
  - `ref(...)` ist eine Variable. Ändert sie sich, aktualisiert sich die Oberfläche automatisch.
  - `computed(...)` ist ein Wert, der aus anderen Werten berechnet wird, z. B. `filteredPlaces`.
  - `watch(...)` führt Code aus, wenn sich etwas ändert, z. B. bei einem Filter → Marker neu zeichnen.
  - `onMounted(...)` läuft, sobald die Komponente angezeigt wird.
  - `v-model` verbindet ein Eingabefeld in beide Richtungen mit einer Variable.

---

## 3. ⭐ Die Hauptfrage: „Was passiert, wenn ich auf die Karte klicke?“

### Phase A: Der Klick (nur Frontend)

**1. Die Karte wird beim Laden erstellt**, in `onMounted` in [WorldMap.vue:830](frontend/src/components/WorldMap.vue#L830):
```ts
map = L.map(mapElement.value, {...}).setView([20, 10], 3)
L.tileLayer('https://{s}.tile.openstreetmap.org/...').addTo(map)
```
→ Leaflet zeichnet die Karte in das `<div ref="mapElement">`. Die Kartenbilder kommen von OpenStreetMap.

**2. Ein Klick-Listener wird registriert**, in [WorldMap.vue:846](frontend/src/components/WorldMap.vue#L846):
```ts
map.on('click', (event) => {
  onMapLocationSelected(event.latlng.lat, event.latlng.lng)
})
```
→ Leaflet liefert die Koordinaten des Klicks: `event.latlng` (Breitengrad und Längengrad).

> 💡 **Detail, mit dem du punkten kannst:** Die Ländergrenzen (GeoJSON) haben ebenfalls einen Klick-Handler. Bei einem Klick auf ein Land läuft **zuerst** der Handler des Landes. Er setzt `selectedCountry`, z. B. „Austria“. Danach „blubbert“ das Event zur Karte hoch, und `onMapLocationSelected` übernimmt das Land als Vorschlag. Die Marker haben dagegen `bubblingMouseEvents: false`. Ein Klick auf einen vorhandenen Marker öffnet deshalb nur dessen Details und legt **keinen** neuen Ort an.

**3. `onMapLocationSelected(lat, lng)`** in [WorldMap.vue:537](frontend/src/components/WorldMap.vue#L537):
- speichert die Koordinaten in `draftLocation` (das ist der „Entwurf“ des neuen Orts)
- leert die Formularfelder (`draftName`, `draftNotes` …)
- `openCreatePlacePanel()` → setzt `panelMode = 'create'` und öffnet damit das Seitenpanel mit dem Formular
- `refreshDraftMarker()` → zeichnet einen orangen Kreis mit „Neuer Eintrag“ an die Klickstelle (`L.circleMarker`)

**4. Reverse Geocoding:** Aus Koordinaten wird ein Ortsname.
```ts
const geo = await geocodingService.reverseGeocode(lat, lng)
```
→ [geocodingService.ts](frontend/src/services/geocodingService.ts) fragt die **externe** API **Nominatim** (OpenStreetMap) ab: `GET nominatim.openstreetmap.org/reverse?lat=...&lon=...`
→ Aus der Antwort werden Name, Land und Region gelesen und automatisch ins Formular eingetragen.
→ Schlägt das fehl, macht das nichts („Non fatal“). Der Benutzer tippt den Namen dann einfach selbst ein.

**5. Der Benutzer füllt das Formular aus**, in [WorldMap.vue:1409](frontend/src/components/WorldMap.vue#L1409). Die Felder sind über `v-model` an `draftName`, `draftCountry`, `draftStatus` usw. gebunden. Mit der Checkbox `draftIsBikepark` entscheidet er, ob es ein normaler Ort oder ein Bikepark wird.

### Phase B: Speichern (Frontend → Backend → Datenbank)

**6. Klick auf „Ort anlegen“** → `saveDraftPlace()` in [WorldMap.vue:563](frontend/src/components/WorldMap.vue#L563)
```ts
const response = await axios.post<TravelPlace>('/api/places', {
  name, country, region, latitude, longitude, status, notes
})
```
→ axios macht aus dem Objekt **JSON** und schickt einen **HTTP POST**.
→ Im Header steht automatisch `Authorization: Bearer <JWT-Token>`. Gesetzt wird er beim Login in [authService.ts](frontend/src/services/authService.ts) über `axios.defaults.headers.common`.

**7. Der Vite-Proxy leitet weiter.** Das Frontend läuft auf Port 5173, das Backend auf 5088. In [vite.config.ts](frontend/vite.config.ts) steht: alles, was mit `/api` beginnt, geht an `http://localhost:5088`.

**8. Die Anfrage durchläuft im Backend die Middleware-Pipeline** aus [Program.cs](backend/Program.cs):
`UseCors` → `UseStaticFiles` → **`UseAuthentication`** (prüft das JWT: Ist die Signatur korrekt? Ist es abgelaufen?) → **`UseAuthorization`** (der Controller hat `[Authorize]`; ohne gültiges Token kommt sofort **401 Unauthorized**) → `MapControllers` (sucht den passenden Controller).

**9. Routing zum Controller:** `[Route("api/[controller]")]` auf dem `PlacesController` ergibt `api/places`. `[HttpPost]` ordnet die Anfrage der Methode **`CreateAsync`** zu, in [PlacesController.cs:39](backend/Controllers/PlacesController.cs#L39).

**10. Model Binding:** `[FromBody] TravelPlace place` bedeutet, dass ASP.NET das JSON automatisch in ein C#-Objekt `TravelPlace` umwandelt.

**11. Validierung:** `IsValidPlace(...)` prüft, ob ein Name vorhanden ist, der Breitengrad zwischen -90 und 90 liegt und der Längengrad zwischen -180 und 180. Bei einem Fehler kommt **400 Bad Request**.

**12. Speichern:**
```csharp
place.Id = 0;                              // Die DB vergibt die Id selbst (Auto-Increment)
place.CreatedAtUtc = DateTime.UtcNow;
_dbContext.TravelPlaces.Add(place);        // EF Core merkt sich: „neu einfügen“
await _dbContext.SaveChangesAsync();       // jetzt wird wirklich INSERT in MySQL ausgeführt
```

**13. Antwort:** `return CreatedAtRoute("GetPlaceById", new { id = place.Id }, place);`
→ HTTP-Status **201 Created**. Die Antwort enthält den gespeicherten Ort (jetzt mit echter `id`) als JSON und einen `Location`-Header mit der URL des neuen Orts.

### Phase C: Zurück im Frontend

**14.** In `saveDraftPlace`:
```ts
places.value = [...places.value, response.data].sort(...)  // neuen Ort zur Liste hinzufügen
refreshPlaceLayer()        // alle Marker neu zeichnen (grün = besucht, gelb = Bucket List)
openPlacePanel(response.data)  // Detailansicht öffnen → lädt dabei das Wetter (Open-Meteo)
showToast('Erfolgreich gespeichert!')
```
Bei einem Fehler landet man im `catch` und sieht `apiError` („Ort konnte nicht gespeichert werden“).

**Kurzversion zum Auswendiglernen:**
> Klick → Leaflet-`click`-Event → `onMapLocationSelected` → Entwurfs-Marker und Formular öffnen → `reverseGeocode` füllt Name und Land über Nominatim → „Ort anlegen“ → `saveDraftPlace` → `axios.post('/api/places')` mit JWT → Vite-Proxy → JWT-Prüfung → `PlacesController.CreateAsync` → Validierung → `Add` + `SaveChangesAsync` → INSERT in MySQL → 201 Created mit JSON → Ort in die Liste aufnehmen → `refreshPlaceLayer` zeichnet den Marker.

---

## 4. Die anderen Abläufe (kürzer)

### Registrieren / Login
1. [Login.vue](frontend/src/components/Login.vue): `handleLogin` validiert zuerst im Frontend (E-Mail-Format per Regex).
2. `authService.login()` schickt `POST /api/auth/login`.
3. [AuthController.cs](backend/Controllers/AuthController.cs): User über die E-Mail suchen → `VerifyPasswordAsync` (vergleicht Passwort und Hash) → `GenerateJwtToken` → Antwort `{ userId, email, token }`.
4. Das Frontend speichert das Token in **localStorage** und setzt es als Standard-Header für alle weiteren axios-Anfragen.
- **Passwörter** werden nie im Klartext gespeichert. Der `PasswordHasher` von ASP.NET Identity erzeugt einen **gesalzenen Hash** (PBKDF2). Alte SHA-256-Hashes werden beim nächsten Login automatisch auf das neue Verfahren umgestellt.
- **JWT** = ein signierter Ausweis. Er enthält die User-Id und die E-Mail, ist 24 Stunden gültig und mit einem geheimen Schlüssel (HMAC-SHA256) signiert. Das Backend kann ihn prüfen, ohne Sitzungen speichern zu müssen.
- `AuthController` hat `[AllowAnonymous]`, weil man vor dem Login noch kein Token hat.
- Bei der Registrierung gibt es **409 Conflict**, wenn die E-Mail schon existiert.

### Route Guard (Seitenschutz)
In [router.ts](frontend/src/router.ts) läuft `router.beforeEach` vor jedem Seitenwechsel. Hat eine Seite `requiresAuth: true` und es gibt kein Token, wird auf `/login` umgeleitet. Die Komponenten sind **lazy loaded** (`() => import(...)`), sie werden also erst geladen, wenn man die Seite aufruft.

### App-Start / Daten laden
`onMounted` in WorldMap: Karte erstellen → Ländergrenzen aus `/data/countries.geojson` laden → `Promise.all([loadPlaces(), loadBikeparks(), loadTrails()])` startet **drei GET-Anfragen parallel**.
Im Backend nutzt `GetAllAsync` `.AsNoTracking()` (schneller, weil nur gelesen wird). Bei den Bikeparks lädt `.Include(park => park.Trails)` die zugehörigen Trails gleich mit (das entspricht einem JOIN).

### Bearbeiten, Löschen, Foto
- **Bearbeiten:** `savePlace` → `PUT /api/places/{id}` → `UpdateAsync`: mit `FindAsync(id)` suchen, Felder überschreiben, `SaveChangesAsync`. Antwort **200** oder **404**, wenn der Ort nicht existiert.
- **Löschen:** `deletePlace` → `confirm()`-Dialog → `DELETE` → `Remove` + `SaveChangesAsync` → **204 No Content**.
- **Foto:** `uploadPhoto` schickt die Datei als **FormData / multipart** → `POST /api/places/{id}/photo`. Das Backend speichert sie mit einem zufälligen **GUID**-Dateinamen unter `wwwroot/uploads/`. In der DB steht nur der Pfad (`PhotoUrl`). `UseStaticFiles()` liefert das Bild dann aus. Erlaubt sind höchstens 10 MB.

### Trail bewerten
`rateTrail` → `trailService.setRating` → **`PATCH /api/trails/{id}/rating`**. PATCH statt PUT, weil nur die Bewertung geändert wird. Das Backend prüft, ob sie zwischen 1 und 5 liegt.

### Suche und Filter
- Die **lokale Suche und die Filter laufen komplett im Frontend.** `filteredPlaces`, `filteredBikeparks` und `filteredTrails` sind `computed`-Werte, die die schon geladenen Listen filtern. Ein `watch` auf die Filter ruft `refreshPlaceLayer()` usw. auf und zeichnet die Marker neu. Es gibt dabei **keine** Backend-Anfrage.
- Der „FIND“-Knopf sucht dagegen **online** über Nominatim (`searchLocation`). Ein Klick auf ein Ergebnis lässt die Karte dorthin fliegen (`map.flyTo`) und öffnet das Formular zum Anlegen.

### Wetter
[weatherService.ts](frontend/src/services/weatherService.ts) ruft die externe **Open-Meteo-API** direkt vom Browser aus auf. `getWeatherInfo` übersetzt den Wettercode (z. B. 61) in Text und Emoji („Regen 🌧️“).

### Statistik
[Statistics.vue](frontend/src/components/Statistics.vue) lädt alle drei Listen mit `Promise.all` und berechnet alles **im Frontend** über `computed`: Prozent besuchter Orte, Länder (über ein `Set`, damit nichts doppelt gezählt wird), Gesamt-km mit `reduce`, Durchschnittsbewertung. Export: aus den Daten wird ein JSON-`Blob` gebaut und heruntergeladen.

### Geheimnisse
Der MySQL-Connection-String und das JWT-Secret stehen **nicht** in `appsettings.json`, sondern in den **.NET User Secrets** (`UserSecretsId` in der .csproj). So landen sie nicht auf GitHub. Fehlen sie, bricht `Program.cs` mit einer Fehlermeldung ab.

---

## 5. Wahrscheinliche Prüfungsfragen mit Kurzantwort

| Frage | Antwort |
|---|---|
| Wie reden Frontend und Backend miteinander? | Über HTTP-Anfragen mit axios, die Daten als JSON. Das Backend ist eine REST-API. |
| Was ist der Unterschied zwischen PUT und PATCH? | PUT ersetzt den ganzen Datensatz, PATCH ändert nur einen Teil (bei dir die Bewertung). |
| Welche Statuscodes verwendest du? | 200 OK, 201 Created, 204 No Content, 400 Bad Request, 401 Unauthorized, 404 Not Found, 409 Conflict |
| Woher weiß das Backend, wer eingeloggt ist? | Über das JWT im `Authorization: Bearer`-Header. `[Authorize]` lehnt Anfragen ohne gültiges Token ab. |
| Was macht `SaveChangesAsync`? | Erst damit schreibt EF Core die Änderungen wirklich in die Datenbank. |
| Was ist ein ORM / wozu EF Core? | Damit arbeitest du mit C#-Objekten statt SQL. EF Core übersetzt das in SQL. |
| Warum `async/await`? | Damit Server und Browser nicht blockieren, während sie auf DB oder Netzwerk warten. |
| Was ist CORS? | Der Browser blockiert Anfragen an andere Origins. Das Backend erlaubt `localhost:5173` ausdrücklich. (Wegen des Vite-Proxys läuft eigentlich alles über denselben Origin; CORS ist eine zusätzliche Absicherung.) |
| Wo werden Fotos gespeichert? | Als Datei in `wwwroot/uploads`. In der Datenbank steht nur der Pfad. |
| Was passiert mit den Trails, wenn ich einen Bikepark lösche? | Sie werden mitgelöscht (Cascade Delete, festgelegt im DbContext). |
| Wie bekommst du Land und Name beim Klick? | Durch Reverse Geocoding mit der Nominatim-API von OpenStreetMap. |
| Was ist `ref` und was ist `computed`? | `ref` ist ein reaktiver Wert. `computed` wird automatisch neu berechnet, wenn sich die Werte ändern, von denen es abhängt. |
| Wie werden Trails auf der Karte gezeichnet? | `Polyline` speichert eine Liste von Koordinaten als JSON-Text. `JSON.parse` liest sie, `L.polyline` zeichnet die Linie, die Farbe hängt von der Schwierigkeit ab. |
| Wie sind Passwörter gesichert? | Als gesalzener Hash mit dem ASP.NET-Identity-`PasswordHasher`, nie im Klartext. |

---

## 6. Schwachstellen, die du kennen solltest

Falls der Lehrer fragt „Was würdest du verbessern?“, wirkt es stark, wenn du die Schwächen selbst nennst:

1. **Orte gehören keinem bestimmten User.** `TravelPlace` hat keine `UserId`. Jeder eingeloggte User sieht und bearbeitet also **dieselben** Orte. Verbesserung: eine `UserId` als Fremdschlüssel und im Controller nach dem eingeloggten User filtern (die Id steht schon im Token).
2. **Abgelaufenes Token:** Das Frontend prüft nur, *ob* ein Token existiert, nicht ob es noch gültig ist. Nach 24 Stunden kommen 401-Fehler, aber man wird nicht zum Login geschickt. Verbesserung: ein axios-Interceptor, der bei 401 ausloggt.
3. **Inkonsistenz:** `WorldMap.vue` ruft axios direkt auf, Statistik und Detailseite verwenden die Services (`placesService`). Besser wäre es, überall die Services zu verwenden.
4. **Foto-Upload:** Der Dateityp wird nicht geprüft. Man könnte also auch eine Nicht-Bilddatei hochladen.
5. Pinia ist installiert, wird aber nicht verwendet.

---

**Tipp zur Vorbereitung:** Öffne [WorldMap.vue](frontend/src/components/WorldMap.vue) und [PlacesController.cs](backend/Controllers/PlacesController.cs) nebeneinander und erkläre dir den Ablauf aus Abschnitt 3 laut, mit dem Finger auf dem Code. Wenn du das flüssig kannst, hast du den wichtigsten Teil.
