# Historia zmian

Wszystkie istotne zmiany użytkowe w repozytorium `MatPomGit/unity-studio`.

## Unreleased

* Weryfikacja renderów odrzuca błędne nazwy, liczbę klatek, rozmiary i sumy przed kosztownym dekodowaniem wadliwych klatek. Zapis receipt.json używa unikalnego pliku tymczasowego bez nadpisywania zakończonych prób.

* Dodano `VerifyRenders`: lokalna kontrola integralności zdjęć i sekwencji PNG bez Unity, FFmpeg ani zapisu plików. Wynik JSON obejmuje parametry i SHA-256 dowodów źródłowych.

* Uproszczono przygotowanie i weryfikację workspace: jeden odczyt sygnatury pakietów na przeszukanie, wspólna kontrola trzech kolejek i zabezpieczenie niezapisanych scen. Launcher współdzieli ścieżkę uruchamiania generatorów; polecenia i formaty pozostają bez zmian.

* Benchmark czterech profili na identycznej zapisanej scenie: osobna kolejka, czas ścienny Recorder w dodatkowym timing.json i porównanie zweryfikowanych raportów bez modyfikacji PNG.

* Kodowanie MP4 i montaż: zgodność obliczania SHA-256 z Pythonem 3.10, bez zmiany formatu ani zasad integralności.

* Kontrola bindingów klipu i stanu Avatar z panelu Characters, bez modyfikacji źródeł. Testy natywnego transferu pozy i przewijania istniejącego Playable.

* Panel Montage: wybór, kolejność i lokalne kodowanie klipów bez opuszczania edytora. Kontrola niezmienności receipt.json przed publikacją MP4.

* Import modeli schema 2: kontrola SHA-256 niezmienności źródła, prefabu i raportu, osobna rewizja bez nadpisywania. Sloty tekstur stosują właściwą przestrzeń barwną; test zapisanych dekoracyjnych kafli obejmuje również warstwy podłoża.

* Montaż wielu zweryfikowanych klipów PNG w jednym lokalnym przebiegu FFmpeg, z manifestem kolejności i SHA-256. Dotychczasowe kodowanie pojedynczego ujęcia pozostaje dostępne; brak nadpisywania i ponownej kompresji istniejącego MP4.

* Kandydat 1.1.0: osadzono osiem pakietów UPM w Studio, zachowując API, GUID, testy i licencje. Jedna ścieżka rozwoju bez aktualizacji Git pinów.
* Pełny render Review 1080p oraz uwzględnienie źródeł osadzonych pakietów przy identyfikacji workspace i wznowieniu renderu.
* Wspólna roadmapa zachowuje pozostałe istotne kryteria pakietów; ich instrukcje prowadzą do jednego zestawu dowodów i dokumentacji Studio.

* VFX: jawna konfiguracja czasu i cullingu nowych prefabów, ostrzeżenia preflight o ryzyku synchronizacji oraz test natywnego Timeline Control Track przy przewijaniu.

## 1.0.0

* Pierwsze stabilne wydanie Unity Studio (Unity `6000.7.1f1`, URP `17.7.0`, Recorder `5.1.8`) zweryfikowane na Windows / NVIDIA GeForce RTX 4080 (`-force-d3d11`): `EditMode` 79/79 (9 assembly), `PlayMode` 2/2, `PrepareAll`, `Preview`/`1080p`/`Film 4K`/`Photo 4K`, `M2.3`, `VehicleStudy`, benchmark `M4.1` (p95 `6,900 ms`), 10 s `M4.2` oraz odbiór 3 scen referencyjnych (`GardenStudy`, `Landscape.unity`, `Showcase.unity`).
* Naprawa źródłowa bindowania `StudioClipAsset` (`AnimationPlayableOutput` w `CreatePlayable`) z testem regresyjnym `PlayMode` (#24).
* Opcjonalny przełącznik `-ForceD3D11` w `studio.ps1`, wykluczenie lokalnych katalogów Unity w testach Pythona oraz `TerrainLayerSmoothnessSource.ConstantOnly` w `StudioWorkspace` (#19).
* Podbicie pinów `lib-landscape` (`b975bb94`, matowy teren i gęstsza droga) oraz `lib-materials` (`40897a5a`, matowe drzewa) (#21).
* Czysty kadr `GardenStudy` (wykluczenie drzew blisko kamery) i usunięcie `Assets/_Recovery/` (#23).
* Integracja Vehicles i Imaging, generyczna scena pojazdu, optyka filmowa oraz zweryfikowany graf UPM z importu Unity. Usunięto uszkodzone lokalne zasoby URP; Unity odtwarza je podczas importu.

* Cztery profile URP z jawnym postprocessingiem, HDR i jakością cieni. Akcja ConfigureProfiles aktualizuje istniejące profile na żądanie bez ponownego generowania scen.

* Pierwszy start zapisuje nienazwany kontekst sceny w lokalnym obszarze roboczym przed generowaniem addytywnym. Nie nadpisuje scen użytkownika. Przy problemie aktywacji zapisuje i otwiera ponownie tymczasową scenę.

* Weryfikacja wersji Unity na podstawie ProjectVersion.txt zamiast dawnego 6000.7.0f1. Test porównuje dowód workspace między procesami, sprawdza lockfile oraz wymaga testów Studio i sześciu bibliotek.

### Dodano
* Wydzielenie modułów `.asmdef` w `Assets/Studio/` (`Runtime`, `Editor`, `Tests/EditMode`, `Tests/PlayMode`) o jednokierunkowym grafie zależności.
* Workflow GitHub Actions `.github/workflows/ci.yml` z kontrolą spójności plików `.meta` i uruchamianiem testów Unity (`editmode`/`playmode`) w granicach zasady *zero-spend*.
* Konfigurację `.github/dependabot.yml` dla cotygodniowych aktualizacji `github-actions` (limit 2 otwartych `PR`).
* Szablon `.github/pull_request_template.md`, plik `.editorconfig` oraz decyzje architektoniczne w `docs/adr/` (`0001-moduly-asmdef.md`, `0002-security-boundaries.md`).

### Zmieniono
* Uproszczono i ujednolicono `AGENTS.md`, `.github/AGENT_WORKFLOW.md`, `.github/ACTIONS_POLICY.md` oraz `ARCHITECTURE.md` pod kątem specyfiki `unity-studio` i zasad KISS, DRY, SOLID, SSOT oraz YAGNI.
* Dostosowano `.gitattributes` (reguły Git LFS i końców linii dla plików Unity) oraz scalono reguły `.gitignore`.

### Usunięto
* Nieaktualne odwołania szablonowe `app-*` (w tym profile innych platform, zbędne walidatory Pythona i zduplikowane pliki stanu).

## 0.3.0

### Dodano
* Pięć neutralnych ustawień referencyjnych oraz automatyczny dobór palety do nowego `workspace`.
* Lokalną adaptację tekstur.

## 0.2.0

### Dodano
* Wspólny generator `workspace` i panel `Workspace` (zachowanie lokalnych wyników bez nadpisywania).
* Przykładową scenę `GardenStudy`, paletę, prefab dekoracyjny, manekin z klipem, krajobraz, efekty oraz kolejki podgląd/film/zdjęcie.
* Integrację bibliotek `lib-*` i odpowiadające akcje: `PrepareModels`, `GenerateLandscape`, `GenerateVfx`, `PrepareCharacters` oraz `GenerateMaterials`.
* Projekt Unity 6.7 LTS z URP, przypiętą bibliotekę `lib-cinematic`, generator profili i sceny, neutralną animację kamery oraz skrypt Windows.

### Zmieniono
* Utrwalono stabilne GUID źródeł C#.

### Usunięto
* Nieużywany przykład w Pythonie oraz profile innych platform; uproszczono dokumentację i walidację.

## 0.1.0

### Dodano
* Początkową strukturę projektu.
