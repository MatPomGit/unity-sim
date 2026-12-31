# ADR 0003: Gotowość do przejścia na Unity 7 (7000.0)

## Kontekst

Unity Studio działa obecnie na Unity 6.7 LTS (`6000.7.1f1`), URP `17.7.0`, Recorder `5.1.8` oraz `com.unity.pipeline` `1.2.0`. Przejście na Unity 7 (`7000.0`) wprowadza dwie główne zmiany architektoniczne: całkowite usunięcie Built-In Render Pipeline oraz migrację środowiska uruchomieniowego Editora z Mono na CoreCLR.

## Status

`proposed` (nie zmienia wersji Editora ani pinów pakietów przed instalacją i odbiorem Unity 7 na docelowej maszynie oraz CI).

## Propozycja

Zachować zgodność z Unity 6.7 LTS jako bieżącym SSOT i utrzymywać repozytorium w stanie gotowym do migracji na Unity 7 poprzez eliminację zależności od Built-In RP i API specyficznych dla Mono.

### Wynik audytu zgodności

1. **Built-In Render Pipeline (usunięty w Unity 7):**
   - Usunięto ostatni fallback `Shader.Find("Standard")` z `Packages/com.matpom.vehicles/Editor/VehicleDemoBuilder.cs`.
   - Pozostałe materiały i generatory korzystają wyłącznie z shaderów URP (`Universal Render Pipeline/Lit`, `Universal Render Pipeline/Terrain/Lit`, `Universal Render Pipeline/Particles/Unlit`).
2. **CoreCLR (zastępuje Mono w Editorze):**
   - Brak użycia `Mono.*`, `BinaryFormatter`, `AppDomain`, `Thread.Abort`, `System.Runtime.Remoting`, `System.Reflection.Emit`, `unsafe` oraz `DllImport` w `Assets/Studio/` i `Packages/com.matpom.*`.
3. **API Unity 6+:**
   - Wyszukiwanie obiektów używa już `Object.FindObjectsByType<T>(FindObjectsSortMode.None)` (`QualityScope.cs`, `QueueRunner.cs`).
4. **Punkty do weryfikacji po instalacji Unity 7:**
   - Serializowane pola URP w `StudioBootstrap.ApplyProfile` (`m_ScalingMode`, `m_HDRColorBufferPrecision`, `m_ColorGradingMode`, `m_MainLightShadowmapResolution`, `m_AdditionalLightsShadowmapResolution`, `m_SoftShadowQuality`, `m_ShadowCascadeCount`, `m_ColorGradingLutSize`, `m_UseSRPBatcher`) — metoda zgłasza jawny wyjątek przy zmianie schematu.
   - Zaktualizować piny wersji dopiero po dostępności Unity 7: `ProjectSettings/ProjectVersion.txt`, `Packages/manifest.json`, `Packages/packages-lock.json`, `Packages/com.matpom.*/package.json` (`"unity"`), `tests/test_studio.py`, `tests/test_validate_upm.py`, `config/component.json` oraz `docs/runbook.md`.
   - W `QueueRunner.Fingerprint` uwzględnić zmianę stałej `"|recorder-5.1.8|v2"` (nowa rewizja schematu, aby nie mieszać starych i nowych `receipt.json`).

## Alternatywy

- Przedwczesna zmiana `ProjectSettings/ProjectVersion.txt` na `7000.0`: odrzucona, ponieważ Unity 7 nie jest jeszcze zainstalowane lokalnie (`6000.7.1f1`, `6000.6.8f1`) i zerwałoby to `studio.ps1` oraz CI.

## Konsekwencje

- Brak martwego odwołania do Built-In RP w `VehicleDemoBuilder.cs`.
- Projekt pozostaje w pełni działający na Unity 6.7 LTS z jawną listą kontrolną do migracji.

## Dowody

- `Select-String` po wszystkich `.cs` dla `Standard`, `Mono.*`, `BinaryFormatter`, `FindObjectsOfType`, `unsafe`, `DllImport`.
- `py scripts/validate_upm.py --root . --require-lock` (`PASS` z `com.unity.pipeline: 1.2.0`).

## Powiązane kontrakty

- `ProjectSettings/ProjectVersion.txt`
- `Packages/manifest.json`
- `AGENTS.md`

## Data

2026-12-31
