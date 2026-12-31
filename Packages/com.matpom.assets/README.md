# MatPom Assets

Samodzielny pakiet edytora Unity 6.7. Tools > Assets > Prepare Selection / Prepare Inbox. Wprowadź modele do Assets/ModelInbox lub wybierz pliki i foldery. Narzędzie zlicza siatki, renderery, klipy, grupy LOD i brakujące materiały. Tworzy wrapper prefab, intake.json (schema 2) i intake.sha256.txt w Assets/PreparedModels/GUID/hash-v2; zachowuje geometrię, hierarchię i ustawienia importu źródła. Wznowienie sprawdza SHA-256 źródła, prefabu i raportu oraz zależności Unity. Zmienione źródło otrzymuje nowy katalog; wyniki schema 1 i zmodyfikowane lub częściowe wyniki nie są nadpisywane. Sumy wykrywają niezamierzoną zmianę, nie stanowią podpisu ani potwierdzenia licencji. Nie konwertuje shaderów ani nie generuje ułożenia części i animacji. Wymaga kontroli autora: skala, osie, materiał, licencja; raport nie jest certyfikatem zgodności.

Tools > Assets > Prepare Demo tworzy neutralny przykład OBJ oraz prefab bez zewnętrznych zasobów. Można uruchomić batch przez MatPom.Assets.Editor.ModelIntake.PrepareDemo.

Tools > Assets > Inspect Vehicle Readiness (oraz `ModelIntake.InspectVehicle(GameObject)`) wykonuje nieniszczący audyt nowego pojazdu (samochód, ciężarówka, czołg): sprawdza brakujące materiały, zgodność shaderów z URP (Unity 7), obecność tekstur (`_BaseMap`/`_MainTex`, `_BumpMap`), skalę w metrach, wyrównanie pivotu do gruntu (`bottomOffsetY`), `CameraAnchor` oraz kandydatów części ruchomych (`Wheel`, `Track`/`Gąsienica`, `Turret`/`Wieża`, `Barrel`/`Lufa`). Zwraca klasyfikację (`TRACKED_VEHICLE`, `WHEELED_VEHICLE`, `STATIC_OR_UNRIGGED`), wynik punktowy oraz konkretne rekomendacje dostosowania.

Bieżące dowody integracji i odbioru: [testy Studio](../../docs/testing.md). Plan rozwoju: [roadmapa Studio](../../ROADMAP.md).
