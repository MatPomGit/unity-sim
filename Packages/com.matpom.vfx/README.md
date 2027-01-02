# MatPom VFX

Edytor Unity do tworzenia efektów artystycznych. Create > VFX > Artistic Effect Preset, następnie Tools > VFX > Generate Selected. Każde generowanie zapisuje prefab, kopię presetu, dwie proceduralne tekstury i materiały URP oraz scenę pokazową w Assets/GeneratedVfx. Ogień ogniska, mgła, pył, świetliste iskierki, dekoracyjny błysk, deszcz i śnieg. Tools > VFX > Generate Demo przygotowuje pokaz siedmiu efektów. Cztery limity cząstek, stałe ziarno, regulowane barwa, rozmiar i czas. Prefabrykaty mają Play On Awake wyłączone; tylko instancje pokazowe włączone. Efekty ParticleSystem bez skryptów, kolizji, wyzwalaczy i symulacji. Wymaga URP Particles/Unlit.

## Synchronizacja z Timeline

Nowo generowane efekty mają wyłączony prewarm i Play On Awake, stałe ziarno, skalowany czas oraz Always Simulate. Ten ostatni tryb zapobiega zatrzymaniu cząstek poza kadrem, ale kosztuje czas GPU/CPU; porównaj profile jakości przed finalnym renderem.

W istniejącym Timeline dodaj Control Track i klip Control. Wskaż instancję efektu w scenie, włącz sterowanie Particle System, wyłącz sterowanie aktywacją i dodatkowym PlayableDirector. Ustaw początek, długość klipu i stałe ziarno. Sprawdź podgląd po przewinięciu w obie strony. Nie włączaj Play On Awake w efekcie sterowanym Timeline. Preflight kolejki ostrzega o ryzyku niezależnej emisji podczas rozgrzewania. Istniejące prefabrykaty i sceny nie są automatycznie modyfikowane.

Bieżące dowody integracji i odbioru: [testy Studio](../../docs/testing.md). Plan rozwoju: [roadmapa Studio](../../ROADMAP.md).
