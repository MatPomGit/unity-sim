# Unity Studio 1.2.0 (w przygotowaniu)

[![CI](https://github.com/MatPomGit/unity-studio/actions/workflows/ci.yml/badge.svg)](https://github.com/MatPomGit/unity-studio/actions/workflows/ci.yml)
[![Unity 6.7 LTS](https://img.shields.io/badge/Unity-6000.7.1f1-000000?logo=unity&logoColor=white)](https://unity.com/)
[![URP](https://img.shields.io/badge/Render_Pipeline-URP-blue)](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@latest)
[![Platform](https://img.shields.io/badge/Platform-Windows-0078D6?logo=windows&logoColor=white)](#szybki-start-windows)
[![License: Apache 2.0](https://img.shields.io/badge/License-Apache_2.0-green.svg)](LICENSE)
[![GitHub Release](https://img.shields.io/github/v/release/MatPomGit/unity-studio?include_prereleases&label=Release)](https://github.com/MatPomGit/unity-studio/releases)
[![Last Commit](https://img.shields.io/github/last-commit/MatPomGit/unity-studio)](https://github.com/MatPomGit/unity-studio/commits/main)
[![Issues](https://img.shields.io/github/issues/MatPomGit/unity-studio)](https://github.com/MatPomGit/unity-studio/issues)
[![Status](https://img.shields.io/badge/Status-W_trakcie_odbioru_Unity_6.7-yellow)](https://github.com/MatPomGit/unity-studio/milestones)

Szablon studia do przygotowywania animacji, zdjęć i filmów w **Unity 6.7 LTS** (`6000.7.1f1`). Projekt wykorzystuje URP, metry, liniową przestrzeń barw oraz prosty interfejs edytora. Nie jest grą ani systemem symulacji.

> **Status:** wydanie 1.0.0 odebrano na Windows/RTX 4080 i wydano. Wersja 1.2.0 jest kandydatem z osadzonymi pakietami; wymaga ponownego importu, CI i odbioru renderu.

## Szybki start (Windows)

1. Zainstaluj w Unity Hub **Editor `6000.7.1f1`** oraz **Git for Windows** i Python (launcher `py.exe`), a następnie aktywuj własną licencję Unity.
2. W katalogu repozytorium uruchom:

```powershell
powershell -NoProfile -File .\studio.ps1 -Action Check
powershell -NoProfile -File .\studio.ps1 -Action Open
```

* `Open` — przygotowuje pełny workspace i otwiera scenę `GardenStudy` (ponowne uruchomienie korzysta z gotowego zestawu dla tej samej konfiguracji bez nadpisywania scen, materiałów i profili).
* `PrepareAll` — przygotowuje cały workspace bez otwierania okna edytora.
* `NewWorkspace` — generuje osobny zestaw; `Initialize` — inicjalizuje wyłącznie bazę.
* `Test` — przygotowuje workspace, zapisuje lokalny dowód pierwszego przygotowania i sprawdza jego zgodność przed i po ponowieniu, weryfikuje lockfile i uruchamia testy `EditMode`. GPU/Recorder odbieraj osobno.
* `EditTests` — uruchamia testy NUnit `EditMode` Studio i osadzonych pakietów i wymaga niepustego raportu XML.
* `PlayTests` — uruchamia testy NUnit `PlayMode` (`UnityStudio.Tests.PlayMode`) w trybie batchmode i weryfikuje raport XML.
* `VerifyRenders` — sprawdza integralność zapisanych sekwencji PNG i zdjęć na podstawie `receipt.json`; wymaga tylko Pythona, bez Unity i FFmpeg.
* `Execute` — uruchamia dowolną statyczną metodę C# w trybie batchmode Unity CLI (`-ExecuteMethod Namespace.Type.Method`, opcjonalnie `-UnityArgs` i `-NoGraphics`) z limitem czasu oraz raportem `.log`/`.json` w `outputs/`.
* `-UnityEditorPath` — pozwala wskazać inną lokalizację tej samej wersji Editora.
* `-NoGraphics` — dodaje `-nographics` dla zadań headless (niedozwolone dla `Open`, `RenderPreview`, `RenderReview`, `RenderFilm` i wzajemnie wykluczające się z `-ForceD3D11`).
* Artefakty lokalne: nagrania w `renders/`, logi w `outputs/`.

Po pierwszym rzeczywistym imporcie zatwierdź przez `PR` plik lock (`Packages/packages-lock.json`), metadane `.meta` oraz niezbędne ustawienia projektu. Nie commituj katalogów cache (`Library/`, `Temp/`) ani gotowych nagrań.

## Praca w studio

* **Menu edytora:** `Tools > Studio` (przygotowanie zasobów i demonstracja), `Tools > Studio > Workspace` (wybór sceny, palety, efektów, obiektu i manekina), `Tools > Cinematic > Studio` (wybór kolejki, np. `Assets/Studio/Settings/DemoQueue.asset`, `PreviewQueue.asset` lub `FilmQueue.asset`).
* **Kolejki:** `RenderPreview` uruchamia lekką kolejkę w interaktywnym Editorze (np. `PreviewQueue.asset`: 12 klatek `640×360`); `RenderReview` sprawdza cały klip w 1080p z profilem Film; `RenderFilm` jawnie uruchamia kolejkę 4K i zdjęcie (`FilmQueue.asset`). Samo otwarcie lub przygotowanie nie renderuje automatycznie.
* **Scena i korekcja:** `MaterialStudy` zawiera zapisany 10-sekundowy klip kamery przypięty do `PlayableDirector` (bez autostartu przy rozgrzewaniu), a `MaterialStudy.scenetemplate` służy do powielania. Wspólna korekcja obrazu: ACES i delikatny bloom.
* **Kodowanie MP4:** po nagraniu zainstaluj lokalnie FFmpeg (`libx264`) i uruchom:

```powershell
powershell -NoProfile -File .\studio.ps1 -Action Encode -ReceiptPath <ścieżka-do-receipt.json>
```

Skrypt weryfikuje hashe, kolejność, wymiary, `fps` i liczbę zakodowanych klatek. Jeden klip zapisuje `film.mp4` obok źródeł. W panelu Tools > Cinematic > Studio dodaj gotowe klipy w sekcji Montage, ustaw kolejność i wybierz Encode selected clips to MP4. Możesz też podać ich `receipt.json` w kolejności montażu (patrz runbook). Nie nadpisuje PNG ani istniejących filmów. Zdjęcia pozostają w PNG.

### Kontrola renderów

Kontrola ukończonych renderów bez kodowania i bez uruchamiania Unity:

```powershell
.\studio.ps1 -Action VerifyRenders -ReceiptPath @('renders/shot-a/receipt.json','renders/photo/receipt.json')
```

Polecenie wymaga wyłącznie Pythona. Weryfikuje liczbę, kolejność i nazwy plików, SHA-256, rozmiary w bajtach oraz wymiary z nagłówków PNG. Akceptuje pojedyncze zdjęcia i różne rozdzielczości lub FPS w jednym sprawdzeniu. Zwraca JSON dopiero po sprawdzeniu wszystkich wskazanych dowodów; przy błędzie kończy się kodem różnym od zera. Nie dekoduje ponownie obrazów i nie ocenia ich jakości wizualnej. Nie zapisuje ani nie modyfikuje plików. Nie zmieniaj źródłowych klatek i dowodów w czasie kontroli; wynik dotyczy bajtów odczytanych podczas weryfikacji.

Szczegółowa procedura operacyjna: [docs/runbook.md](docs/runbook.md).

### Profile renderowania

| Profil | Renderer | Skala / MSAA | HDR / LUT | Cienie (atlas, kaskady, zasięg) |
| --- | --- | --- | --- | --- |
| Draft | Forward | 0,6 / 1 | 32 bit / 32 | 1024, 1, 150 m |
| LookDev | Forward+ | 1 / 2 | 32 bit / 32 | 2048, 2, 400 m |
| Film | Forward+ | 1 / 4 | 64 bit / 64 | 4096, 4, 800 m |
| Photo | Forward+ | 1 / 8 | 64 bit / 64 | 8192, 4, 1200 m |

Wszystkie profile mają zasoby postprocessingu i HDR grading (ACES w scenie). Film/Photo renderują natywnie. Draft ogranicza koszt przez skalę, prostsze cienie i brak kopii głębi/koloru. Zastosuj ustawienia do istniejących profili poleceniem `studio.ps1 -Action ConfigureProfiles` przy zamkniętym Unity lub menu `Tools > Studio > Apply Recommended Profiles`. Operacja zmienia tylko wskazane właściwości czterech profili Studio; zwykłe Initialize zachowuje własne ustawienia. [Szczegóły](docs/runbook.md).

### Benchmark profili renderowania

Wybierz zapisany asset sceny (np. własną scenę VFX sterowaną Timeline) i użyj Tools > Studio > Create Profile Benchmark Queue. Otwórz utworzoną kolejkę w Tools > Cinematic > Studio, sprawdź preflight i uruchom Render / resume. Kolejka rejestruje 120 klatek 1920 × 1080 przy 30 FPS i 30 klatkach rozgrzewania dla każdego z czterech profili; Photo celowo rejestruje sekwencję. Ścieżka katalogu wyników jest w Console. Każde powtórzenie rozpocznij od nowej kolejki, ponieważ wznowienie pomija ukończone ujęcia.

```powershell
py scripts/report_profile_benchmark.py "renders/<GUID-kolejki>"
```

Porównanie odrzuca brakujące lub zdublowane raporty timing.json, różnice sceny, środowiska, ustawień, sprzętu i hashy receipt. Czas ścienny Recorder obejmuje renderowanie i zapis PNG, nie stanowi pomiaru GPU ani p95 klatek. Użyj osobno Unity Profiler i obserwacji VRAM na docelowej maszynie. Porównuj tę samą scenę przy stałym ziarnie i warunkach; kolejkę bez efektów wykonaj osobno jako bazę kosztu VFX. Nie zmieniaj jakości na podstawie pojedynczego pomiaru.

## Moduły osadzone w projekcie

Wszystkie osiem pakietów UPM znajduje się w `Packages/com.matpom.*/`. Jeden klon zawiera kod, metadane, licencje i testy. Nagrywanie obsługuje [cinematic](Packages/com.matpom.cinematic); pozostałe moduły zachowują własne API.

| Biblioteka | Akcja `studio.ps1` / menu | Katalogi lokalne (niecommitowane) | Uwagi |
| --- | --- | --- | --- |
| [assets](Packages/com.matpom.assets) | `PrepareModels` | `Assets/ModelInbox/`, `Assets/PreparedModels/` | [Przygotowanie modeli](Packages/com.matpom.assets/README.md) |
| [landscape](Packages/com.matpom.landscape) | `GenerateLandscape` / `Tools > Landscape > Generate Selected` | `Assets/GeneratedLandscapes/` | Domyślny teren `200×200 m` |
| [vfx](Packages/com.matpom.vfx) | `GenerateVfx` / `Tools > VFX > Generate Selected` | `Assets/GeneratedVfx/` | 7 efektów sterowanych w Timeline |
| [characters](Packages/com.matpom.characters) | `PrepareCharacters` / `Tools > Characters > Prepare Inbox` | `Assets/CharacterInbox/`, `Assets/PreparedCharacters/` | Wymaga weryfikacji retargetingu w Animatorze |
| [materials](Packages/com.matpom.materials) | `GenerateMaterials` / `Tools > Materials > Generate Selected` | `Assets/GeneratedMaterials/` | Paleta 6 nieprzezroczystych materiałów URP Lit |
| [vehicles](Packages/com.matpom.vehicles) | `PrepareVehicles` / `Tools > Studio > Create Vehicle Study` | `Assets/GeneratedVehicles/` | Neutralny prefab, autorski klip, podążająca kamera i kolejka |
| [imaging](Packages/com.matpom.imaging) | `Tools > Imaging > Finish PNG Sequence` | `renders/`, `Assets/LocalModels/` | Opcjonalna obróbka SDR i lokalny ONNX |

Optyka: `Tools > Cinematic > Studio > Camera optics`. Odczytaj i modyfikuj wygenerowaną kopię VolumeProfile. `PrepareVehicles` tworzy osobny VehicleStudy i VehicleQueue, bez nadpisywania GardenStudy. Kamera jest przypięta do wizualnego CameraAnchor.

## Paleta i lokalny import tekstur

Domyślny `GardenStudy` korzysta z pięciu neutralnych ustawień referencyjnych (barwa, metaliczność, gładkość). Polecenie:

```powershell
powershell -NoProfile -File .\studio.ps1 -Action ImportVisuals -ReferenceProject "C:\ścieżka\do\projektu"
```

odczytuje wybrane ustawienia i kopiuje oraz optymalizuje tekstury wyłącznie lokalnie do nowego `workspace` (`Assets/GeneratedStudio/`), bez modyfikacji źródeł i bez pobierania z sieci. Wskaźnik Git LFS nie zastępuje pliku zasobu; używaj wyłącznie materiałów z prawami do wykorzystania.

## Rozwój modułów

Edytuj istniejący pakiet w `Packages/com.matpom.*` i testuj w tym samym projekcie. Nie zakładaj osobnych repozytoriów dla kolejnych funkcji Studio. [Pochodzenie migracji](Packages/studio-libraries.json) zachowuje SHA i drzewa pierwotnych pakietów; nie są to zależności sieciowe. Generator osobnych bibliotek pozostaje opcjonalny dla przyszłego, rzeczywistego odbiorcy poza Studio.

## Dokumentacja i zasady

* **Architektura:** [ARCHITECTURE.md](ARCHITECTURE.md)
* **Kontrakt dla agentów:** [AGENTS.md](AGENTS.md)
* **Procedura pracy:** [.github/AGENT_WORKFLOW.md](.github/AGENT_WORKFLOW.md)
* **Bezpieczeństwo:** [SECURITY.md](SECURITY.md)
* **Zarządzanie:** [GOVERNANCE.md](GOVERNANCE.md)
* **Historia zmian:** [CHANGELOG.md](CHANGELOG.md)
* **Decyzje architektoniczne:** [docs/adr/](docs/adr/)
