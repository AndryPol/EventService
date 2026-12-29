# Events API

REST API для управления мероприятиями на ASP.NET Core Web API (.NET 10).
Данные хранятся в памяти приложения. Для ручной проверки доступен Swagger UI.

## Требования

- .NET SDK 10

## Запуск

- Скачать проект из репозитория или склонируйте его
- Запустить командную строку
- Выполнить команду cd <папка> для перехода в папку проекта
- Выполнить команду dotnet restore
- Выполнить команду dotnet build
- Выполнить команду dotnet run --project src/EventsApi
- Откройте в браузере: http://localhost:5004/swagger/index.html

## API

| Метод | Путь | Описание | Ответы |
|-------|------|----------|--------|
| GET | `/events` | Список событий с фильтрацией и пагинацией | 200, 400 |
| GET | `/events/{id}` | Событие по id | 200, 404 |
| POST | `/events` | Создать событие | 201, 400 |
| PUT | `/events/{id}` | Обновить событие | 200, 400, 404 |
| DELETE | `/events/{id}` | Удалить событие | 204, 404 |
| POST | `/events/{id}/book` | Создать бронь на событие | 202, 404 |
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
  "items": [ { "id": "a1b2c3d4-...", "title": "...", "startAt": "...", "endAt": "..." } ],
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
| `202 Accepted` | бронь создана, `Location` указывает на `/bookings/{id}` |
| `404 Not Found` | события с таким `id` нет |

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
- `Rejected` — отклонена (зарезервировано на будущее, сейчас не выставляется).

### Фоновая обработка

`BackgroundBookingService` (наследник `BackgroundService`) раз в секунду опрашивает хранилище
на предмет броней в статусе `Pending`. Для каждой делает `Task.Delay(2s)` — имитация вызова
внешней системы — затем переводит в `Confirmed` и заполняет `ProcessedAt`. Сервис учитывает
`CancellationToken` и логирует каждый шаг через `ILogger`.

## Валидация события (EventDto)

- `title` — обязательное, не пустое и не из одних пробелов, до 30 символов;
- `startAt`, `endAt` — обязательные;
- `endAt` должен быть позже `startAt`.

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
| Неизвестный маршрут или метод | `UseStatusCodePages` + `ProblemDetails` | `404` / `405` |
| Любое другое исключение | middleware | `500 Internal Server Error` |

Для `500` в `detail` уходит нейтральный текст; подробности (стектрейс, путь, метод) — только в лог.
`404` для несуществующих событий формируется middleware из `NotFoundException`, контроллер статус не выбирает.

## Тесты

```bash
dotnet test
```

Покрыто: 

`EventService` (CRUD, фильтрация, пагинация, верхняя граница `pageSize`,
защита от переполнения смещения при `page = int.MaxValue`, несуществующие ID →
`NotFoundException`, невалидные `page`/`pageSize` → `AppValidationException`),
`EventDto.Validate` (все правила, включая `endAt` раньше `startAt`),
`Event` (инвариант `EndAt > StartAt` → `AppValidationException`, `Clone`).

`Booking` (начальное состояние `Pending`, переходы `Confirm`/`Reject`, запрет повторной смены статуса, независимость `Clone`),
`BookingService` (создание для существующего события, уникальность id,
получение по id, отражение смены статуса, `NotFoundException` для
несуществующего/удалённого события и несуществующей брони),
`BackgroundBookingService` (перевод `Pending` в `Confirmed` и заполнение `ProcessedAt`
при реальном запуске через `StartAsync`/`StopAsync`).