# Decyzje architektoniczne (ADR)

Tutaj zapisujemy istotne decyzje dotyczące architektury JuniorQuest: ich kontekst, rozważane alternatywy i konsekwencje.

## Dodawanie decyzji

1. Skopiuj [template.md](template.md) do nowego pliku w tym katalogu.
2. Nazwij plik `NNNN-krotki-opis-decyzji.md`, np. `0001-wybor-centralnej-bazy-danych.md`. Używaj kolejnych numerów, zaczynając od `0001`.
3. Uzupełnij dokument ze statusem `Proponowana`. Zmień go na `Zaakceptowana` po podjęciu decyzji lub `Odrzucona`, jeśli jej nie przyjęto.
4. Dodaj link do dokumentu w spisie poniżej.

Gdy zaakceptowana decyzja się zmienia, utwórz nowy ADR. W poprzednim ustaw status `Zastąpiona` i dodaj link do nowego dokumentu, zachowując historię i uzasadnienie.

## Spis decyzji

| ADR | Status |
| --- | --- |
| [0001. Centralne oferty w Firebase SQL Connect i lokalne dane użytkownika w SQLite](0001-podzial-danych-firebase-sql-connect-sqlite.md) | Zaakceptowana |

[Szablon ADR](template.md).
