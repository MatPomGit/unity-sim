# Architektura — `MatPomGit/unity-studio`

`unity-studio` przygotowuje i renderuje sceny w Unity Editorze — nie wymaga serwera, konta chmurowego ani samodzielnej aplikacji wykonywalnej. Katalogi `renders/` oraz `outputs/` pozostają lokalne.

## 1. Struktura i granice repozytorium

* **`Assets/Studio/Editor`:** generuje zasoby przez API Unity (bez ręcznego tworzenia YAML) oraz udostępnia akcje integrujące pakiety osadzone.
* **`Assets/Studio/Runtime`:** zawiera wyłącznie powiązanie zapisanego klipu z `PlayableDirector` w neutralnym przykładzie (`StudioClipAsset`).
* **`Packages/manifest.json`:** deklaruje pakiety Unity. Osiem pakietów `com.matpom.*` jest osadzonych; katalog źródeł i pochodzenia: `Packages/studio-libraries.json`. Lock zachowuje dotychczasowe wersje Unity oraz przechodzi weryfikację w czystym imporcie.
* **`ProjectSettings/ProjectVersion.txt`:** wymagana wersja instalacji Unity Editor.
* **`studio.ps1`:** lokalna instalacja, test importu, testy `-batchmode` oraz kodowanie MP4. `scripts/encode_video.py` weryfikuje zapisane zdjęcia i montuje ukończone sekwencje PNG poza Unity, z kontrolą integralności i zachowaniem masterów.

## 2. Moduły w jednym repozytorium

`unity-studio` utrzymuje granice istniejących pakietów i ich publiczne API; nie wymaga osobnych repozytoriów:

| Biblioteka | Zakres odpowiedzialności | Wywołanie ze Studio | Zasoby lokalne / wynik |
| --- | --- | --- | --- |
| `com.matpom.cinematic` | Mechanizm profili i nagrań | profile / Recorder | `renders/`, `outputs/` |
| `com.matpom.vehicles` | Pasywna choreografia filmowa | prefab / klip | `Assets/GeneratedVehicles/` |
| `com.matpom.imaging` | Obróbka po nagraniu | SDR / lokalny ONNX | `renders/` |
| `com.matpom.assets` | `ModelIntake` i ogólny import modeli | `PrepareModels` | `Assets/PreparedModels/` |
| `com.matpom.landscape` | Fikcyjne krajobrazy dekoracyjne i zapis scen | `GenerateLandscape` | sceny lokalne |
| `com.matpom.vfx` | Niezależne prefaby efektów i scena pokazowa | `GenerateVfx` | lokalne prefaby |
| `com.matpom.characters` | Kwalifikacja humanoidalnych Avatarów i klipów | `PrepareCharacters` | oddzielne API |
| `com.matpom.materials` | Wspólne dekoracyjne materiały URP Lit (bez parametrów fizycznych) | `GenerateMaterials`, `ImportVisuals` | paleta materiałów |

## 3. Orkiestracja i przepływ danych (`StudioWorkspace`)

1. **`StudioWorkspace`** integruje pakiety przez ich API poprzez polecenia `BuildScene` oraz `BuildQueues`.
2. Każda biblioteka pozostaje właścicielem swoich zasobów. Workspace kopiuje wyłącznie scenę i `TerrainData` do odrębnego lokalnego katalogu, zachowując wspólne materiały jako referencje.
3. **`workspace.json`** jest zapisywany po kroku `preflight`. Kolejne uruchomienie ponownie wykorzystuje istniejący komplet dla tej samej konfiguracji pakietów.
4. **Paleta materiałów (`ImportVisuals`):** `com.matpom.materials` pobiera wybrane neutralne materiały z lokalnego źródła bez jego modyfikacji. Workspace preferuje ukończoną paletę importowaną; w razie jej braku generuje domyślną paletę pięciu ustawień. `fingerprint` obejmuje wybraną paletę i nakłada jej materiały ścieżki, drzew oraz parametry terenu na kopię sceny.

## 4. Sceny i renderowanie URP

* Studio jest właścicielem parametrów czterech zasobów URP oraz treści własnych scen.
* Generator tworzy `MaterialStudy.scenetemplate` przez `SceneTemplateService`; sceny można duplikować lub tworzyć z wykorzystaniem Unity Scene Templates.
* Kamera demonstracyjna ma daleką płaszczyznę `8000 m` (1 jednostka Unity = 1 metr).
* Własne sceny korzystają z `LOD Group`, wypiekanych lub wspieranych przez URP technik GI, `Terrain` oraz standardowych materiałów PBR.
* Projekt nie narzuca niestandardowego renderera; funkcje eksperymentalne i sprzętowe wymagają osobnej weryfikacji.
