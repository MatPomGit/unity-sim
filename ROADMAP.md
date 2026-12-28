# ROADMAP

Plan wspólny Unity Studio i jego bibliotek, 2026-12-24. Cel: lokalne studio filmowe, jedno środowisko edycji i rejestracji, bez konieczności pracy w czasie rzeczywistym podczas finalnego renderu. Zachowaj KISS, URP i standard metrów; brak nowego renderera, serwera czy rozbudowy bibliotek na zapas.

Historyczny stan bazowy (24.12): Studio 0.3.0, Editor 6000.7.1f1 z ProjectVersion.txt, URP 17.7.0, Recorder 5.1.8. Sześć pakietów przypiętych do commitów. Dwa piny równe main, cztery wcześniejsze piny mają identyczne drzewa. CI Studio 40/40 EditMode i 1/1 PlayMode na Linux/llvmpipe. Windows/RTX 4080 i rejestracja Recorder na rzeczywistym GPU: NOT_RUN. Nie utożsamiaj testów z jakością finalnego obrazu. Wydanie 1.0.0 odebrano na Windows; dla kandydata 1.1.0 obowiązują M7.3–M7.4.

Zadania w Issues, wersje w Milestones, jeden PR na spójny etap. Odhaczaj tylko potwierdzone kryteria z dowodem. Postęp: `python scripts/roadmap_progress.py` mierzy udział spełnionych kryteriów, nie nakład ani jakość.

## Kolejność rozwoju

| Wydanie robocze | Rezultat | Szacunkowy nakład |
| --- | --- | --- |
| 0.4.0 | M0–M2: odbiór istniejących kolejek i rozszerzony smoke na Andromedzie | 1–2 sesje |
| 0.5.0 | M3: integracja istniejącego UI i scen oraz sześciu pakietów | 3–5 sesji |
| 0.6.0 | M4–M5: wizualny odbiór, benchmark Draft/Film i gotowe sceny | 3–5 sesji |
| 1.0.0 | M6–M7: pełny odbiór RC, autoryzowane wydanie i ponowna instalacja | 2–3 sesje |

Przejście do kolejnej wersji dopiero po zaliczeniu przypisanych kryteriów; nie wydawaj automatycznie. Są to propozycje, nie potwierdzone terminy. Najpierw zbadaj rzeczywiste blokery i popraw je w minimalnym zakresie. Od 1.1.0 rozwijaj, testuj i wydawaj Studio jako jeden projekt; zachowaj wersje manifestów pakietów wymagane przez UPM.

## M0 Koncepcja

- [x] M0.1 Cel, role bibliotek i przepływ autorski opisane w architekturze oraz README. | evidence: https://github.com/MatPomGit/unity-studio/commit/94146d7ab3c514a38d0ae61c5bbe2078af247449
- [x] M0.2 Zatwierdź cel MVP: świeży klon, jedno polecenie PrepareAll/Open, neutralna scena, test istniejących kolejek i zdjęcia; rozszerzony test 1080p i finalny film 4K jako osobne bramki. | evidence: https://github.com/MatPomGit/unity-studio/commit/e53c10a77ef5c891ea91681fa5cac8574cba7d4a

## M1 Architektura

- [x] M1.1 Walidacja struktury, metadanych, dokumentacji i spójności plików przechodzi na bazowym main. | evidence: https://github.com/MatPomGit/unity-studio/actions/runs/51492852137
- [x] M1.2 Kontrakty sześciu bibliotek, zakresy ich odpowiedzialności i aktualne piny określone w manifestach i architekturze. | evidence: https://github.com/MatPomGit/unity-studio/commit/94146d7ab3c514a38d0ae61c5bbe2078af247449
- [x] M1.3 Ujednolić Editor 6000.7.1f1 z ProjectVersion.txt, root `studio.ps1`, wymagania aktywnej licencji, Git i Python (`py.exe`). Istniejący lockfile sprawdzić w czystym imporcie, odtworzyć tylko jeśli Unity zgłosi różnicę. | evidence: https://github.com/MatPomGit/unity-studio/pull/19

## M2 MVP

- [x] M2.1 Na Andromedzie uruchom Check, PrepareAll/Open, ponowienie i Test. Zachowaj istniejący workspace oraz wyniki z tym samym fingerprintem. | evidence: https://github.com/MatPomGit/unity-studio/actions/runs/52101137609
- [x] M2.2 Odbierz domyślne Preview: 12 klatek 640 × 360 @30 FPS (lub mniej wg klipu), Film 4K @30 FPS o długości gestu (~72 klatki) i Photo 4K. Osobno kopia kolejki: 24 klatki 1080p @24 FPS. Preflight, liczby, wymiary, hashe PASS. | evidence: https://github.com/MatPomGit/unity-studio/pull/19
- [x] M2.3 Przerwij kolejkę ≥2 ujęć po pierwszym zapieczętowanym; niezmienione receipt/hash/mtime ukończonego, osobna pełna próba nieukończonego, odrzucony uszkodzony receipt. Wejścia i układ scen bez zmian; bazowe renderery/pipeline przywrócone. Draft włącz ponownie jawnie. | evidence: https://github.com/MatPomGit/unity-studio/pull/19

## M3 Implementacja

- [x] M3.1 Bazowe 40 testów EditMode wszystkich pakietów i 1 test PlayMode działają na Linux/llvmpipe (nie GPU). | evidence: https://github.com/MatPomGit/unity-studio/actions/runs/51492852111
- [x] M3.2 Jedno okno robocze Study/Workspace wywołuje panel kolejki należący do lib-cinematic. Kamera MainCamera i opcjonalny PlayableDirector ze sceny, zakres wynika z frames/FPS od t=0. StudioClipAsset to obecny autorski klip; ręczny Timeline Track weryfikuj osobno, bez drugiego runtime. | evidence: https://github.com/MatPomGit/unity-studio/pull/24
- [x] M3.3 Odbierz prawnie dopuszczone modele, palety, fikcyjne krajobrazy, neutralne gesty i pasywne efekty. Przed M4 przygotuj trzy sceny referencyjne: GardenStudy, szeroki krajobraz, scena postaci z efektami. Przypinaj tylko zaakceptowane rewizje. | evidence: https://github.com/MatPomGit/unity-studio/pull/23

- [x] M3.4 Konsumencki import Vehicles, Cinematic 0.2.0 i Imaging; pełne testy Unity na pinach, lockfile z Unity; osobne neutralne VehicleStudy i pochodna PNG. | evidence: https://github.com/MatPomGit/unity-studio/pull/19

## M4 Walidacja

- [x] M4.1 Benchmark GardenStudy: Windows/RTX 4080, 1920 × 1080 Draft, identyczna kamera, klip, assety, ustawienia, rozgrzewka i zapisany przebieg. Cel p95 ≤33,3 ms tylko dla tego benchmarku; zapisz medianę, p95, VRAM, czas importu i warunki. | evidence: https://github.com/MatPomGit/unity-studio/pull/19
- [x] M4.2 Przygotuj osobne neutralne ujęcie ≥10 s z faktyczną animacją (nie hold krótkiego gestu). Zapisz 240 klatek 4K @24 FPS i zdjęcie 4K, PNG/receipt, opcjonalny MP4; kontrola cieni, tekstur, LOD, migotania, timingu. | evidence: https://github.com/MatPomGit/unity-studio/pull/19
- [x] M4.3 Sprawdź Draft/LookDev/Film/Photo, awarie, wznowienie, przywrócenie zapisanego układu scen i bazowego pipeline/rendererów. Porównuj jawne presety VFX osobno od profilu Studio. Audyt przechodnich zależności, licencji i kosztów. | evidence: https://github.com/MatPomGit/unity-studio/pull/21

## M5 Użyteczność

- [x] M5.1 Świeży klon na Windows z zainstalowaną licencjonowaną wersją Unity uruchamia pełny workspace bez ręcznej konfiguracji generatora. | evidence: https://github.com/MatPomGit/unity-studio/commit/50834b8d6276f1a414a49501abb887709713e037
- [x] M5.2 Udostępnij trzy wcześniej przygotowane i odebrane sceny referencyjne z M3.3–M4; jeden proces, zapisane przykłady, bez drugiego panelu renderowania. | evidence: https://github.com/MatPomGit/unity-studio/pull/23

## M6 Stabilizacja

- [x] M6.1 Czysta instalacja RC na dokładnych pinach i lockfile, pełne testy 6× assembly EditMode oraz PlayMode, regresje integracji, SemVer/kompatybilność i niezależny review. Udokumentuj SHA, środowisko, polecenia i dowody. | evidence: https://github.com/MatPomGit/unity-studio/commit/547b5577f329ff52f18651629b82cd1316ac05b8
- [x] M6.2 Powtórz odbiór Windows/GPU na dokładnym RC, integralność obrazów, audyt praw i zależności przechodnich, hash artefaktu; zatwierdzenie wydania osobno. | evidence: https://github.com/MatPomGit/unity-studio/commit/547b5577f329ff52f18651629b82cd1316ac05b8

## M7 Wydanie stabilne

- [x] M7.1 Po osobnej zgodzie autoryzowane 1.0.0 jest faktycznie dostępne z identyfikowalnym artefaktem, instrukcją instalacji i sumami. | evidence: https://github.com/MatPomGit/unity-studio/commit/064a757c2310e961e61e8700d0ea8185ece52b18
- [ ] M7.2 Odbiorca otwiera świeży klon, przygotowuje neutralną scenę, nagrywa film i zdjęcie bez ręcznej konfiguracji generatora.

- [ ] M7.3 Osadzić wszystkie osiem pakietów (API, GUID, testy i licencje); potwierdzić świeży import, wszystkie assembly, lock oraz odbiór Windows. Dopiero wtedy zarchiwizować stare repozytoria.
- [ ] M7.4 Szybki podgląd, pełny klip 1080p Review i master 4K; test renderu i wznowienia po zmianie źródła, bez nadpisywania poprzednich nagrań.

M7.5–M7.10 to dalszy rozwój po odbiorze monorepo, nie dodatkowe warunki konsolidacji M7.3–M7.4.

- [ ] M7.5 Odbierz ≥5 legalnych modeli (OBJ i FBX) w jednym przepływie importu. Porównaj skale, osie, pivot, bounds, LOD, materiały i hashe źródeł; sprawdź integralność intake.json, brak nadpisania i odrzucanie niekompletnych danych. Prowadź ewidencję praw do użycia. Uprość receptury za pomocą istniejących ScriptableObject, scen i Timeline, bez nowego formatu. Schema 2 i pięć autorskich OBJ w testach; FBX i odbiór Windows oczekują.
- [ ] M7.6 Odbierz dekoracyjne kafle 2×2, szwy i odtwarzalność presetu/ziarna, paletę bliskiego i dalszego planu oraz roślinność. Sprawdź LOD, mapy sRGB/linear, cienie i odbicia przy tym samym ujęciu. Porównaj SSR, GTAO, GI i rozgrzewanie klatek na RTX 4080 (czas, VRAM, migotanie); przyjmij tylko korzystne konfiguracje. Test wspólnych krawędzi czterech zapisanych dekoracyjnych kafli i kontrola map sRGB/linear; porównanie GPU oczekuje.
- [ ] M7.7 Uprość kolejkę i montaż zweryfikowanych klipów przez istniejący panel i lokalny encoder; sprawdź liczbę, kolejność i hashe klatek, zachowaj master PNG. Bez dodatkowych usług ani zakupów. Montaż `Encode` i uporządkowana lista klipów w panelu wdrożone w PR #30; test CLI 1080p na syntetycznych PNG, odbiór panelu i rzeczywistych klipów Windows oczekuje.
- [ ] M7.8 Odbierz neutralną animację dwóch legalnych humanoidów: Avatar, zgodność bindingów, kontakt stóp i retargeting. W scenie artystycznej sprawdź autorski klip neutralnego pojazdu, kamerę i przewijanie; nie wprowadzaj drugiego runtime. Preflight bindingów, dwa autorskie szkielety T-pose i test przewijania istniejącego Playable w PR #30; odbiór rzeczywistych modeli, klipów i kamery oczekuje.
- [ ] M7.9 Porównaj pasywne dekoracyjne VFX przy stałym ziarnie i konfiguracji Timeline w scenie dziennej i nocnej. Sprawdź reset, preroll, płynność, koszt przezroczystości i niezmienione prefaby; bez obietnicy identycznych pikseli między GPU.
- [ ] M7.10 Jeżeli dostępny jest legalny lokalny ONNX do odszumiania/upscale, porównaj CPU i GPUCompute na 24 klatkach z niezmienionym masterem oraz natywnym renderem. Zapisz czas, VRAM, detale, migotanie i licencję. Bez uzasadnionej potrzeby lub modelu odnotuj decyzję o pominięciu; zwykła korekta SDR działa bez AI.

## Kierunek po 1.0

Eksperymentuj z jakością oświetlenia, stabilnością czasową, wysoką rozdzielczością i materiałami tylko na mierzalnych porównaniach. Ray tracing, path tracing, akumulacja próbek, EXR lub inne dodatkowe formaty są opcjonalne wyłącznie po potwierdzeniu wsparcia przez bieżący URP i Recorder. Nie stanowią wymagania wydania 1.0. Sceny i efekty pozostają artystyczne, bez symulacji operacyjnej i automatycznych zachowań.

Następne 3–5 spójnych iteracji po odbiorze monorepo (połącz pokrewne kryteria), zależnie od wyników pomiarów i rzeczywistych potrzeb twórcy.
