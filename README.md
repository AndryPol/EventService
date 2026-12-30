# Events API

REST API для управления мероприятиями на ASP.NET Core Web API (.NET 10).
Данные хранятся в PostgreSQL через Entity Framework Core. Для ручной проверки доступен Swagger UI.

## Требования

- .NET SDK 10
- Docker (для запуска PostgreSQL через `docker-compose.yml`) или локальный PostgreSQL 16

## Запуск

- Скачать проект из репозитория или склонируйте его
- Поднять PostgreSQL: `docker compose up -d` (контейнер создаёт базу `eventapi`, пользователя `postgres` и пароль `postgres`)
- Выполнить команду `dotnet restore`
- Выполнить команду `dotnet build`
- Выполнить команду `dotnet run --project src/EventsApi`
- Открыть в браузере: http://localhost:5004/swagger/index.html

При первом запуске `EnsureCreated()` автоматически создаёт базу `eventapi` и таблицы `events` и `bookings`.
Строка подключения хранится в `appsettings.json` в секции `ConnectionStrings:DefaultConnection`.
Для локального запуска её можно переопределить через переменную окружения `ConnectionStrings__DefaultConnection` или `appsettings.Development.json`, не меняя репозиторий.

## База данных и EF Core

- `AppDbContext` содержит `DbSet<Event> Events` и `DbSet<Booking> Bookings`.
- Маппинг настроен через Fluent API в `EventConfiguration` и `BookingConfiguration` (`IEntityTypeConfiguration<T>`).
- Таблицы: `events` и `bookings`; первичные ключи `Id` генерируются в коде (`ValueGeneratedNever()`).
- `Booking.Status` хранится в БД строкой (`Pending`, `Confirmed`, `Rejected`).
- Связь `Event` → `Booking` — один-ко-многим через `Booking.EventId`.
- Сервисы зарегистрированы как scoped и работают с `AppDbContext` напрямую.

## API

| Метод | Путь | Описание | Ответы |
|-------|------|----------|--------|
| GET | `/events` | Список событий с фильтрацией и пагинацией | 200, 400 |
| GET | `/events/{id}` | Событие по id | 200, 404 |
| POST | `/events` | Создать событие | 201, 400 |
| PUT | `/events/{id}` | Обновить событие | 200, 400, 404 |
| DELETE | `/events/{id}` | Удалить событие | 204, 404 |
| POST | `/events/{id}/book` | Создать бронь на событие | 202, 404, 409 |
| GET | `/bookings/{id}` | Получить бронь по id | 200, 404 |

`id` в теле запроса для `POST` и `PUT` игнорируется — идентификатор назначает сервер при создании и берёт из URL при обновлении.

`POST /events/{id}/book` тела не принимает — только `id` события в пути.

### Параметры GET /events

| Параметр | Тип | По умолчанию | Описание |
|----------|-----|:---:|----------|
| `title` | string | — | Поиск по названию (регистронезависимый, частичное совпадение) |
| `from` | DateTime | — | События, начинающиеся не раньше указанной даты |
| `to` | DateTime | — | События, заканчивающиеся не позже указанной даты |
| `page` | int | 1 | Номер страницы |
| `pageSize` | int | 10 | Количество элементов на странице, не больше 100 |

Все фильтры работают совместно (логическое И). Ответ — `PaginatedResult`:

```json
{
  "totalCount": 42,
  "items": [ { "id": "a1b2c3d4-...", "title": "...", "startAt": "...", "endAt": "...", "totalSeats": 10, "availableSeats": 9 } ],
  "page": 1,
  "pageSize": 10
}
```

`page` и `pageSize` должны быть >= 1, `pageSize` <= 100, иначе `400 Bad Request`.

### POST /events/:id/book

Создаёт бронь на событие. Возвращает `202 Accepted` с заголовком `Location: /bookings/{bookingId}`.
Бронь создаётся в статусе `Pending`, обработка идёт в фоне.

| Ответ | Когда |
|-------|-------|
| `202 Accepted` | бронь создана, место зарезервировано, `Location` указывает на `/bookings/{id}` |
| `404 Not Found` | события с таким `id` нет |
| `409 Conflict` | свободных мест на событии нет |

Пример ответа:

```json
{
  "id": "a1b2c3d4-...",
  "eventId": "e5f6...",
  "status": 0,
  "createdAt": "2025-06-01T10:00:00Z",
  "processedAt": null
}
```

`status` — число (`0` = Pending, `1` = Confirmed, `2` = Rejected).

### GET /bookings/:id

Возвращает текущее состояние брони.

| Ответ | Когда |
|-------|-------|
| `200 OK` | бронь найдена |
| `404 Not Found` | брони с таким `id` нет |

### Модель Event

| Поле | Тип | Описание |
|------|-----|----------|
| `Id` | `Guid` | уникальный идентификатор события |
| `Title` | `string` | название события |
| `Description` | `string?` | описание события |
| `StartAt` | `DateTime` | дата и время начала |
| `EndAt` | `DateTime` | дата и время окончания |
| `TotalSeats` | `int` | общее количество мест на событии |
| `AvailableSeats` | `int` | количество свободных мест, при создании равно `TotalSeats` |

При создании брони `AvailableSeats` уменьшается на 1. Если событие удалено к моменту
фоновой обработки или произошла ошибка, бронь переводится в `Rejected`, а место возвращается
через `ReleaseSeats`.

### Модель Booking

| Поле | Тип | Описание |
|------|-----|----------|
| `Id` | `Guid` | уникальный идентификатор брони |
| `EventId` | `Guid` | id события, к которому относится бронь |
| `Status` | `BookingStatus` | `Pending` → `Confirmed` / `Rejected` |
| `CreatedAt` | `DateTime` (UTC) | когда бронь создана |
| `ProcessedAt` | `DateTime?` (UTC) | когда обработана, `null` пока `Pending` |

Статусы:
- `Pending` — создана, ждёт обработки;
- `Confirmed` — подтверждена фоновым сервисом;
- `Rejected` — отклонена, если событие удалено или при обработке произошла ошибка.

### Фоновая обработка

`BackgroundBookingService` (наследник `BackgroundService`) раз в секунду получает список броней
в статусе `Pending` через отдельный scope `IServiceScopeFactory`. Каждая бронь обрабатывается
в собственном scope с отдельным `AppDbContext` и параллельно через `Task.WhenAll`: сначала
выполняется `Task.Delay(2s)` (имитация внешнего вызова), затем бронь подтверждается или
отклоняется. Если событие к моменту обработки отсутствует, бронь переводится в `Rejected`;
при неожиданной ошибке бронь отклоняется, а зарезервированное место возвращается событию.
Сервис учитывает `CancellationToken` и логирует каждый шаг через `ILogger`.

### Синхронизация и защита от овербукинга

- В `BookingService` критическая секция «проверка свободных мест + резервирование + создание
  брони» защищена статическим `SemaphoreSlim(1, 1)`, общим для всех scoped-экземпляров сервиса.
  `SemaphoreSlim` используется вместо `lock`, потому что внутри секции есть `await`
  (`FirstOrDefaultAsync`, `SaveChangesAsync`). Это не даёт двум конкурентным запросам
  одновременно увидеть одно и то же свободное место и создать лишнюю бронь.
- Один вызов `SaveChangesAsync()` сохраняет и новую бронь, и уменьшение `AvailableSeats`
  у события, поскольку оба объекта отслеживаются одним `AppDbContext`.
- В `BackgroundBookingService` отдельный scope и отдельный `AppDbContext` на каждую бронь,
  поэтому контекст не используется параллельно из разных задач; место освобождается только
  при фактическом отклонении брони.

Пример сценария с овербукингом: событие создаётся с `totalSeats = 3`, три запроса
`POST /events/{id}/book` возвращают `202 Accepted` и уменьшают `availableSeats` до 0,
четвёртый запрос возвращает `409 Conflict` с `ProblemDetails`.

## Валидация события (EventDto)

- `title` — обязательное, не пустое и не из одних пробелов, до 30 символов;
- `startAt`, `endAt` — обязательные;
- `endAt` должен быть позже `startAt`;
- `totalSeats` — обязательное, должно быть больше нуля.

Нарушение правила `endAt` позже `startAt` при `POST`/`PUT` ловится валидацией DTO
и возвращается как `ValidationProblemDetails` (поле `errors` по обоим полям).

При нарушении — `400 Bad Request` с деталями.

## Формат ошибок

Все ошибки возвращаются в формате `ProblemDetails` (`application/problem+json`):

```json
{
  "type": "about:blank",
  "title": "Bad Request",
  "status": 400,
  "detail": "page and pageSize must be >= 1.",
  "instance": "/events",
  "traceId": "0HN7..."
}
```

Источники ошибок:

| Источник | Исключение / механизм | HTTP-статус |
|----------|----------------------|:---:|
| Валидация DTO (`EventDto.Validate`) | `ValidationProblemDetails` (`errors`) | `400 Bad Request` |
| Сервис: невалидные `page`/`pageSize` | `AppValidationException` | `400 Bad Request` |
| Сервис: несуществующий `id` | `NotFoundException` | `404 Not Found` |
| Сервис: нет свободных мест | `NoAvailableSeatsException` | `409 Conflict` |
| Неизвестный маршрут или метод | `UseStatusCodePages` + `ProblemDetails` | `404` / `405` |
| Любое другое исключение | middleware | `500 Internal Server Error` |

Для `500` в `detail` уходит нейтральный текст; подробности (стектрейс, путь, метод) — только в лог.
`404` для несуществующих событий формируется middleware из `NotFoundException`, контроллер статус не выбирает.

## Тесты

```bash
dotnet test
```

Тесты работают через EF Core InMemory-провайдер: для каждого тестового класса создаётся
уникальная база, сервисы резолвятся через `ServiceCollection`, а для конкурентных запросов
создаётся отдельный scope на каждый запрос. Фоновый сервис в тестах использует короткую
задержку обработки, переданную через конструктор.

Покрыто: 

`EventService` (CRUD, фильтрация, пагинация, верхняя граница `pageSize`,
защита от переполнения смещения при `page = int.MaxValue`, несуществующие ID →
`NotFoundException`, невалидные `page`/`pageSize` → `AppValidationException`),
`EventDto.Validate` (все правила, включая `endAt` раньше `startAt` и `totalSeats`),
`Event` (инвариант `EndAt > StartAt` → `AppValidationException`, `TotalSeats > 0`,
резервирование и освобождение мест, `Clone`).

`Booking` (начальное состояние `Pending`, переходы `Confirm`/`Reject`, запрет повторной смены статуса, независимость `Clone`),
`BookingService` (создание для существующего события, уменьшение `AvailableSeats`,
исчерпание мест → `NoAvailableSeatsException`, освобождение места после `Reject`,
конкурентные запросы без овербукинга и с уникальными id,
получение по id, отражение смены статуса, `NotFoundException` для
несуществующего/удалённого события и несуществующей брони),
`BackgroundBookingService` (перевод `Pending` в `Confirmed` и заполнение `ProcessedAt`
при реальном запуске через `StartAsync`/`StopAsync`, отклонение брони при отсутствующем событии).