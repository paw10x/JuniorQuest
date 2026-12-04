# 0001. Centralne oferty w Firebase SQL Connect i lokalne dane użytkownika w SQLite

- Data: 2026-11-12
- Status: Zaakceptowana
- Zastępuje: —
- Zastąpiona przez: —

## Kontekst

JuniorQuest zbiera oferty pracy do wspólnego katalogu, a następnie dopasowuje je do profilu użytkownika. Katalog jest niezależny od konkretnych użytkowników: ta sama oferta może zostać wykorzystana przy wielu dopasowaniach. Agent zbierający oferty zapisuje i aktualizuje katalog, a agent dopasowujący odczytuje z niego oferty.

Dane użytkownika oraz jego powiązania z ofertami mają być przechowywane na jego urządzeniu. Profil, statusy aplikacji i notatki powinny być dostępne offline; odczyt treści ofert może wymagać internetu. Aplikacja nie powinna wymagać instalacji lokalnego serwera bazy danych.

## Rozważane opcje

| Opcja | Zalety | Ograniczenia |
| --- | --- | --- |
| 1. Agent wyszukujący i dopasowujący oferty indywidualnie dla każdego użytkownika, z lokalnym zapisem wyników | Brak centralnej bazy; wyszukiwanie od razu uwzględnia profil i preferencje użytkownika, a zapisane wyniki są dostępne offline. | Wyszukiwanie i ocena ofert są wykonywane osobno dla każdego użytkownika, co wymaga większej liczby uruchomień agenta i wywołań modelu oraz powiela wywołania do źródeł internetowych i przetwarzanie tych samych ofert. Jeśli agent przekazuje informacje z profilu do zewnętrznego modelu lub wyszukiwarki, zwiększa to zakres udostępniania danych użytkownika i ryzyko dla ich poufności. Brak wspólnego katalogu uniemożliwia ponowne wykorzystanie zebranych danych przy dopasowaniach dla innych użytkowników. |
| 2. Centralne oferty w Firebase SQL Connect, dane użytkownika i powiązania z ofertami w SQLite — wybrana opcja | Wspólne pobieranie i aktualizowanie ofert; lokalnie tylko dane użytkownika, identyfikatory ofert oraz statusy i notatki. Brak trwałych kopii treści ofert do synchronizowania. | Dwa magazyny danych i koszty usługi chmurowej. Odczyt treści ofert wymaga internetu i dostępności katalogu centralnego. |
| 3. Cloud SQL for PostgreSQL w Google Cloud z własną warstwą dostępu, dane użytkownika w SQLite | Bezpośrednie korzystanie z SQL i standardowych narzędzi PostgreSQL; swoboda projektowania zapytań, migracji i API w C# bez dopasowywania ich do operacji SQL Connect. Zarządzana usługa zapewnia mechanizmy kopii zapasowych, monitorowania i aktualizacji infrastruktury. | Własna warstwa dostępu wymaga implementacji, wdrażania i utrzymywania autoryzacji, walidacji oraz obsługi połączeń. Trzeba skonfigurować dostęp sieciowy i uprawnienia do bazy. Poza kosztami Cloud SQL dochodzi utrzymanie własnego API; na obecnym etapie zwiększa to zakres prac nad prostym katalogiem ofert. |

Wariant indywidualnego wyszukiwania odrzucamy ze względu na powielanie pobierania i przetwarzania tych samych ofert dla wielu użytkowników. Łączył on pozyskiwanie ofert z ich oceną względem konkretnego profilu, bez tworzenia wspólnego katalogu wszystkich znalezionych ofert. Wybrane rozwiązanie rozdziela te zadania: oferty zbieramy niezależnie od użytkowników, a następnie dopasowujemy je do ich profili. Rozdzielenie zadań pozwala pozyskiwać oferty bez dostępu do profilu użytkownika. Pierwsza opcja nie jest jednak z definicji mniej bezpieczna: dodatkowe ryzyko dla poufności zależy od danych przekazywanych przez agenta i usług, które je przetwarzają. Dane osobiste i historia nadal wymagają lokalnej ochrony i kopii zapasowych.

Na potrzeby porównania doprecyzowujemy opcję „baza w Google Cloud” jako Cloud SQL for PostgreSQL z własną warstwą dostępu zamiast SQL Connect. Firebase SQL Connect również wykorzystuje Google Cloud — bazę PostgreSQL w Cloud SQL. Jest to więc wybór sposobu udostępniania i obsługi bazy, a nie dwóch niezależnych dostawców. Kopie zapasowe i zarządzana infrastruktura są korzyściami obu wariantów, a nie przewagą nad SQL Connect.

Obecne uzasadnienie wyboru SQL Connect zamiast własnej warstwy dostępu to mniejszy zakres kodu i infrastruktury do utrzymania przy aktualnych potrzebach katalogu. Wariant z własnym API warto ponownie rozważyć, jeśli pojawią się wymagania, których realizacja przez SQL Connect będzie nadmiernie skomplikowana. Jest to ocena architektoniczna na potrzeby tego ADR; pierwotny powód odrzucenia opcji Google Cloud nie został zapisany.

## Decyzja

Używamy **Firebase SQL Connect** dla centralnego katalogu ofert oraz **SQLite** na urządzeniu użytkownika dla jego danych oraz powiązań z ofertami.

### Centralny katalog ofert: Firebase SQL Connect

Firebase SQL Connect (wcześniej Firebase Data Connect) udostępnia relacyjną bazę PostgreSQL w Cloud SQL przez schemat i operacje definiowane w GraphQL.

Wybieramy to rozwiązanie, ponieważ:

- Oferty mają wspólny, określony model. SQL pozwala egzekwować unikalność, stosować indeksy i transakcje oraz rozwijać filtrowanie danych.
- Jeden katalog pozwala zbierać i aktualizować ofertę raz, a następnie wykorzystywać ją przy dopasowaniach dla wielu użytkowników.
- SQL Connect zapewnia warstwę zdefiniowanych operacji dostępu do danych, ograniczając zakres własnego API potrzebnego do obsługi katalogu.
- Rozwiązanie pasuje do istniejącej konfiguracji Firebase i adaptera C# korzystającego z REST. Zachowujemy już przygotowany schemat i operacje.

Centralna baza przechowuje wyłącznie oferty i metadane ich pozyskania. Nie zapisujemy w niej profili, CV, przypisań ofert ani wyników dopasowania do użytkownika. Agent zbierający potrzebuje uprawnień do odczytu i zapisu, a agent dopasowujący do odczytu. Uprzywilejowane dane uwierzytelniające pozostają po stronie zaufanej infrastruktury, poza aplikacją użytkownika.

### Lokalna baza użytkownika: SQLite

Każda lokalna baza zawiera dane jednego użytkownika:

- profil, doświadczenie, umiejętności, preferencje i dane wyodrębnione z CV;
- identyfikatory ofert przypisanych temu użytkownikowi (`JobOfferId`);
- informacje związane z tymi przypisaniami, np. wynik dopasowania, status aplikacji i notatki.

Pełnych rekordów ofert nie zapisujemy trwale w SQLite.

Wybieramy SQLite, ponieważ jest osadzoną bazą SQL, która nie wymaga osobnego serwera ani jego administracji. Zapewnia transakcje i relacje między lokalnymi danymi. Odczyt profilu, statusów i notatek działa offline, a dane osobiste nie wymagają przechowywania w centralnym katalogu. Lokalnie nie replikujemy całej bazy ofert ani danych innych użytkowników.

### Powiązanie obu magazynów

Lokalny rekord przypisania zawiera `JobOfferId` wskazujący ofertę w katalogu centralnym oraz dane interakcji użytkownika. Jest to logiczne odwołanie, a nie klucz obcy egzekwowany przez SQLite między dwiema bazami. Treść ofert aplikacja pobiera z katalogu centralnego na podstawie tych identyfikatorów, w miarę możliwości zbiorczo.

Katalog centralny jest źródłem treści i statusu dostępności oferty. SQLite jest źródłem danych użytkownika oraz jego historii interakcji z ofertą. Status dostępności oferty i status aplikacji użytkownika są odrębnymi informacjami; zmiana oferty nie nadpisuje lokalnych notatek ani statusu aplikacji.

Docelowo nieaktywne oferty zachowujemy w katalogu ze stabilnymi identyfikatorami zamiast je usuwać. Jeśli rekord zostanie usunięty lub nie można go pobrać, lokalne przypisanie, status i notatki pozostają zachowane, a aplikacja powinna pokazać brak dostępnej treści. Sam identyfikator nie pozwala odtworzyć oferty ani jej treści z momentu aplikowania.

### Rozważane warianty lokalnego zapisu ofert

| Wariant | Zalety | Ograniczenia |
| --- | --- | --- |
| Pełne kopie przypisanych ofert w SQLite | Treść dostępna offline; możliwość zachowania treści z momentu aplikowania. | Powielanie danych; trzeba określić, czy kopia jest historycznym zapisem, czy ma być odświeżana, i obsłużyć jej aktualizację. |
| Tylko `JobOfferId` oraz dane interakcji — wybrany wariant | Mniejsza lokalna baza; brak synchronizacji trwałych kopii treści; jedna centralna wersja oferty. | Treść wymaga dostępu do katalogu; brak historycznej treści i treści offline. |

Na obecnym etapie wybieramy identyfikatory i dane interakcji. Pełne kopie warto dodać, jeśli pojawi się wymaganie przeglądania ofert offline lub zachowania ich treści z momentu aplikowania. Jest to wariant w ramach opcji 2, a nie osobna alternatywa dla wyboru centralnej bazy.

## Konsekwencje

- Wspólne pozyskiwanie ofert nie wymaga powielania całego katalogu na urządzeniach użytkowników.
- Profile, statusy aplikacji i notatki są dostępne offline; treść ofert wymaga połączenia z katalogiem centralnym.
- Utrzymujemy dwa schematy danych i ich migracje. Musimy obsłużyć błędy pobierania ofert oraz identyfikatory wskazujące niedostępne rekordy; nie synchronizujemy trwałych lokalnych kopii treści.
- Firebase SQL Connect i Cloud SQL generują koszty oraz zależność od usług Google. PostgreSQL ułatwia przeniesienie danych, ale operacje SQL Connect i autoryzacja wymagają dostosowania przy zmianie dostawcy.
- SQLite nie zapewnia automatycznej synchronizacji między urządzeniami ani kopii zapasowych. Utrata lokalnej bazy może oznaczać utratę profilu i historii; eksport i odtwarzanie wymagają osobnego rozwiązania.
- Lokalny plik SQLite nie jest domyślnie szyfrowany. Samo lokalne przechowywanie nie zastępuje kontroli dostępu do urządzenia.
- Miejsce wykonywania dopasowania i ewentualne przekazywanie danych do modeli AI wymagają odrębnej decyzji. Lokalny zapis nie gwarantuje, że dane nigdy nie opuszczają urządzenia podczas przetwarzania.

## Powiązane materiały

- [Wizja projektu](../vision.md)
- [Konfiguracja Firebase SQL Connect w projekcie](../firebase.md)
- [Schemat centralnej bazy ofert](../../dataconnect/schema/schema.gql)
- [Dokumentacja Firebase SQL Connect](https://firebase.google.com/docs/sql-connect)
- [Dokumentacja Cloud SQL for PostgreSQL](https://cloud.google.com/sql/docs/postgres/introduction)
- [Zastosowania SQLite](https://www.sqlite.org/whentouse.html)
