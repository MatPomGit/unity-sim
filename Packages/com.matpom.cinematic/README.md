# MatPom Cinematic

Pakiet Unity Editor do pracy nad scenami filmowymi. `Tools > Cinematic > Studio`: podgląd Draft/LookDev/Film/Photo, utworzenie sceny z Scene Template, kolejka PNG z Unity Recorder. Profile i kolejkę tworzy się przez Create > Cinematic. Tryb Photo to jedna klatka. Użyj aktywnej kamery MainCamera i najwyżej jednego PlayableDirector z wyłączonym Play On Awake. Własne niskopoligonowe warianty przypisz do ProxySet (draft/detail); biblioteka nie tworzy ich i nie zmienia transformacji.

Po przerwaniu ponów kolejkę: ukończone, niezmienione ujęcia są pomijane po sprawdzeniu hashy i wymiarów PNG. Niekompletne ujęcia nagrywane są od początku, w nowym katalogu. Nie gwarantuje to bitowej powtarzalności między GPU. Pliki trafiają do renders poza Assets. Recorder 5.1.8 — brak deklaracji path tracingu lub akumulacji HDRP w URP.

Studio > Camera optics: Clean/Wide/Film, wybrana kamera i globalny Volume, kopia profilu. Po nagraniu opcjonalną obróbkę zapewnia osadzony pakiet com.matpom.imaging wykorzystujący publiczne ReadVerified. Moduły 0.2.0 działają bez AI; zależność URP 17.7.0.

Preflight identyfikuje aktywne efekty z losowym ziarnem. Dla efektów autoplay ostrzega także o ryzyku niezależnej emisji, prewarm, nieskalowanym czasie i zatrzymaniu poza kadrem. Ostrzeżenia nie zmieniają scen i nie potwierdzają bindingów Timeline. Dla efektów czasowych użyj Control Track oraz stałego ziarna.

Bieżące dowody integracji i odbioru: [testy Studio](../../docs/testing.md). Plan rozwoju: [roadmapa Studio](../../ROADMAP.md).
