# Testy

`python -m pip install -r requirements-ci.txt` w lokalnym venv, `python scripts/validate_repository.py --phase scaffold`, `python -m unittest discover -s tests -v`. Studio quality sprawdza statyczną strukturę, politykę, manifest i dokumentację. Wydanie 1.0.0 odebrano na Windows/RTX 4080 ([PR #19](https://github.com/MatPomGit/unity-studio/pull/19)). Kandydat 1.1.0: [CI #33](https://github.com/MatPomGit/unity-studio/actions/runs/52359794269) wykonał 95/95 EditMode i 2/2 PlayMode dla PR HEAD 31cf3acb. Dowód każdej kolejnej rewizji zapisuj w bieżącym PR. CI na Linux/llvmpipe nie zastępuje importu i GPU Windows. `powershell -NoProfile -File .\studio.ps1 -Action Test` zapisuje dowód pierwszego przygotowania w `outputs/workspace-<id>.txt`. W drugiej instancji Editor porównuje tożsamość, SHA-256 i mtime manifestu, sceny i kolejek przed ponowieniem oraz po nim i weryfikacji. Sprawdza lockfile i EditMode. Odczyt logów nie zastępuje testu GPU. Odbiór GPU: otwórz GardenStudy, sprawdź cztery profile i domyślne Preview/Review/Film/Photo wg ROADMAP. Sprawdź liczbę, format, wymiary, hashe; po przywróceniu bazowego stanu wybierz Draft jawnie. Windows/Recorder/GPU dla kandydata 1.1.0: wymagany ponowny odbiór.

`powershell -NoProfile -File .\studio.ps1 -Action EditTests` uruchamia testy EditMode Studio i ośmiu osadzonych pakietów; wymaga raportu NUnit XML z co najmniej jednym zaliczonym testem w każdym zestawie, bez błędów i pominiętych testów. Raport musi obejmować wszystkie dziewięć wymaganych assembly.

PrepareModels: pięć autorskich dekoracyjnych OBJ o różnej liczbie boków (test EditMode), SHA-256 źródła/prefabu/raportu, zachowanie starej rewizji, odrzucenie zmienionego raportu i brakującej sumy. Własny legalny FBX i ocena materiału, osi oraz skali na Windows pozostają do odbioru.

GenerateLandscape: test sceny demonstracyjnej porównuje zapisane cztery kafle (wspólne krawędzie wysokości i warstw barwy). Odbiór własnego presetu oraz jakości cieni, LOD i odbić na GPU pozostaje osobny.

GenerateVfx: odbiór obejmuje czysty import, odtwarzanie efektów i zapis próbnych obrazów w URP z domyślną i własną konfiguracją.

PrepareCharacters: test nieinwazyjnej zgodności bindingów, dwa autorskie szkielety T-pose (native HumanPoseHandler, pojedynczy gest i położenie stóp); rzeczywisty import, retarget klipu na modelach FBX, skórę i kontakt stóp oceń na scenie. PlayMode sprawdza ponowne przewijanie istniejącego StudioClipAsset.

GenerateMaterials: testy palety, rzeczywistego PNG sRGB/linear i odrzucenia błędnych slotów bez zmiany importu. Odbiór własnych map i wyglądu sceny na GPU pozostaje osobny.

Na świeżym klonie inicjalizacja zapisuje nienazwaną scenę w lokalnym ignorowanym `Assets/GeneratedStudio/BootstrapContext*.unity`; nie nadpisuje istniejących scen. W trybie interaktywnym niezapisane zmiany wymagają zapisu przez autora. Weryfikacja MaterialStudy używa sceny podglądu. Jeśli nowa scena nie może zostać aktywowana, Bootstrap zapisuje i ponownie otwiera tymczasowy plik lokalny przed generowaniem; usuwa wyłącznie swój plik roboczy po zamknięciu.

Test zintegrowanego workspace: PrepareAll, powtórzenie bez nowego katalogu, Test (VerifyWorkspace i EditTests), RenderPreview, rzeczywiste 12 PNG i receipt, ponowienie kolejki oraz próbna kontrola uszkodzenia klatki. Review 1080p i Film 4K osobno; odbierz render i wznowienie na Windows. Nie utożsamiać statycznego CI z kompilacją C#.

ImportVisuals: odbiór obejmuje lokalną paletę, rzeczywiste PNG/JPEG, pominięcie niepoprawnych plików, kontrolę mipmap/kompresji, oryginałów i nowego workspace.

Test czterech profili sprawdza realne zasoby URP postprocessingu, tryb renderera, HDR/LUT, MSAA, skalę oraz cienie. Nie jest testem wyglądu; po ConfigureProfiles porównaj Preview, Review, Film i Photo na GPU.

Encode: `python -m unittest discover -s tests -p test_encode_video.py -v`. Studio quality wymaga FFmpeg/ffprobe i libx264; lokalnie bez tych narzędzi testy integracyjne są pomijane. Test składa dwa różnobarwne syntetyczne klipy, sprawdza kolejność, liczbę klatek, rozdzielczość, FPS, hashe i niezmienność oryginałów; odrzuca modyfikację klatki i raportu w trakcie kodowania. Test CLI składa cztery syntetyczne klatki 1080p @30 FPS z dwóch klipów. EditMode sprawdza wybór ścieżek i quoting argumentów panelu. Odbiór panelu, rzeczywistych klipów 1080p/4K i GPU na Windows pozostaje odrębny.
