# Lab09 — lokalny PostgreSQL

Uruchom Docker Desktop i wykonaj w katalogu Lab09:

```bash
docker compose up -d --wait
docker compose exec db psql -U lab -d rozmowy -c "SELECT call_id, call_date, client_name FROM calls_with_clients ORDER BY call_id;"
```

Przy pierwszym uruchomieniu PostgreSQL zaimportuje trzy pliki CSV i teksty
transkrypcji z `Lab09/data/przykladowe_rozmowy`. Dane zostają w wolumenie Dockera
po zatrzymaniu przez `docker compose stop`.

Do połączenia z C# przez Npgsql użyj lokalnych danych logowania:

```text
Host=127.0.0.1;Port=5433;Database=rozmowy;Username=lab;Password=lab_local_password
```

Widok `calls_with_clients` łączy rozmowy z klientami przez ujednolicony
polski numer telefonu. Rozmowa bez przypisania ma `NULL` w `client_name`.
## Wyszukiwanie semantyczne w .NET

Uruchom Ollamę, a potem wykonaj w katalogu Lab09:

```bash
ollama pull qwen3-embedding:0.6b
dotnet run --project Lab09/Lab09.csproj
```

Wpisz `Norwegia`. W przykładowych danych oczekiwany wynik to rozmowa
`R006` z fragmentem „Czy realizujecie dostawy do Norwegii?” i etykietą
„Nieprzypisany numer”.

Aplikacja pobiera transkrypcje z widoku `calls_with_clients`. Lokalna
Ollama generuje wektory fragmentów i zapytania, a C# oblicza ich
podobieństwo. Przy każdym uruchomieniu aplikacja oblicza embeddingi
ponownie. Wyświetla rozmowy z podobieństwem co najmniej 0,50.
Próg `minimumScore` w `Program.cs` jest wartością początkową do sprawdzenia
na zapytaniach z trafieniami i na zapytaniach spoza danych.
Do tej wersji wystarczy istniejący schemat PostgreSQL.

## Odpowiedź na pytanie na podstawie rozmów

```bash
ollama pull qwen3:4b
dotnet run --project Lab09/Lab09.csproj
```

Najpierw wpisz frazę do wyszukania, np. `opóźnienie dostawy`. Po wyświetleniu
wyników wpisz pytanie do znalezionych rozmów albo naciśnij Enter, żeby
zakończyć po wyszukiwaniu. Model otrzymuje pełne transkrypcje rozmów,
których fragmenty wyświetlono w konsoli. Przy pustej liście aplikacja
kończy się po komunikacie o braku pasujących rozmów.
Po odpowiedzi aplikacja pokazuje identyfikatory,
daty i nazwy klientów rozmów wskazanych jako źródła.

| Fraza | Pytanie | Oczekiwana odpowiedź, jeśli wyszukano wskazane rozmowy |
|---|---|---|
| opóźnienie dostawy | Który klient zgłaszał opóźnienie dostawy i co odpowiedział mu konsultant? | Alfa Meble, dostawa przewidywana na 4 listopada (R001). Beta Handel, awaria samochodu przewoźnika i dostawa planowana na 12 listopada (R007). |
| Norwegia | Czy firma dostarcza do Norwegii? | Dostawy są realizowane wyłącznie w Polsce (R006, nieprzypisany numer). |
| Norwegia | Czy firma oferuje leasing? | W znalezionych rozmowach brakuje informacji potrzebnych do odpowiedzi. |

Przykładowe zapytanie SQL do sprawdzenia danych:

```sql
SELECT call_id, call_date,
       coalesce(client_name, 'Nieprzypisany numer') AS client_name, transcript
FROM calls_with_clients
WHERE transcript ILIKE '%norweg%';
```

Po edycji plików wejściowych możesz ponownie wykonać import. Polecenie dodaje
i aktualizuje rekordy z plików. Rekordy usunięte z CSV pozostają w bazie.

```bash
docker compose exec db psql -U lab -d rozmowy -f /docker-entrypoint-initdb.d/10-import.sql
```
