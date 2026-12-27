# Agent: profil Unity

Stosuj nadrzędny [AGENTS.md](../../../AGENTS.md), [procedurę](../../../.github/AGENT_WORKFLOW.md) oraz lokalny [README](README.md).

Przed zmianą ustal wersję Unity Editora, `Packages/manifest.json`, `packages-lock.json`, render pipeline, platformę i GPU. Utrzymuj istniejące osadzone pakiety UPM w Packages/com.matpom.*; nowe zewnętrzne zależności przypinaj do wersji lub commitu. Zachowaj `Assets/`, `Packages/`, `ProjectSettings/`; nie commituj katalogów wygenerowanych `Library/`, `Temp/`, `Logs/`. Dowód kompilacji Editor nie oznacza odbioru renderu na fizycznym GPU. Bez odpowiedniego środowiska lub uprawnień oznacz `NOT_RUN`.
