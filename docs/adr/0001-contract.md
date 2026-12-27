# ADR-0001: kanoniczny właściciel komponentu

**Status:** accepted  
**Data:** 2026-12-27  
**Kategoria:** ownership, compatibility

## Kontekst

Projekt `app-*` powinien przechowywać własny kod i publiczny kontrakt. Odbiorcy `msc-*` i `lib-*` wymagają stabilnych, odtwarzalnych wersji.

## Propozycja decyzji

Unity Studio jest właścicielem ośmiu osadzonych pakietów UPM. Zachowujemy osobne assembly i API, lecz tylko jeden repozytoryjny graf kodu. W katalogu pochodzenia zapisano oryginalne SHA i drzewa. Repozytoria manuskryptowe oraz niezależni odbiorcy korzystają z wersjonowanych wydań.

## Alternatywy

Kopiowanie źródeł do każdego odbiorcy upraszcza start, ale prowadzi do rozbieżności implementacji i trudnej kontroli bezpieczeństwa.

## Konsekwencje i odbiór

Potrzebne są testy zgodności kontraktów, kontrola wersji zależności i zgodność z [ARCHITECTURE.md](../../ARCHITECTURE.md). `proposed` nie oznacza, że zależności produkcyjne zostały już skonfigurowane. Właściciel zaakceptował konsolidację 27.12.2026. Archiwizacja starych repozytoriów dopiero po potwierdzeniu importu i odbioru. Rollback: powrót do wydania v1.0.0; nie usuwać źródeł, tagów ani historii.
