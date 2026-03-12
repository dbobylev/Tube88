# AI Handoff Guide

Документ задает правила для ИИ, который будет генерировать код проекта.

## 1. Objective
Сгенерировать рабочий MVP сервиса YouTubeSummary на C# с Telegram-интеграцией, worker-пайплайном и PostgreSQL.
Целевая среда деплоя: Ubuntu Server.

## 2. Must-Have Deliverables
1. Solution со структурой проектов:
   - `src/Bot`
   - `src/Worker`
   - `src/Infrastructure`
   - `tests/*`
2. Docker-конфигурация для локального запуска.
3. Deployment notes для Ubuntu Server.
4. Миграции БД.
5. Минимальные unit/integration тесты.
6. Обновленный `README` с инструкцией запуска.

## 3. Coding Constraints
1. Язык: C# (.NET LTS).
2. Все внешние ключи и токены через env vars.
3. Ошибки внешних API не должны падать без обработки.
4. Логи должны содержать `traceId`, `requestId` и `videoId`.
5. Весь асинхронный I/O через `async/await`.
6. Контекст для обработки субтитров ограничен 256KB.
7. Основной источник субтитров: auto-generated subtitles.
8. Язык субтитров не задается конфигом: сначала нужно определить original track через `yt-dlp --list-subs`, затем скачивать exact selector.
9. Итоговое саммари для пользователя всегда должно быть на русском.

## 4. Interfaces to Implement
1. `ISubtitleService`
   - `Task<string> GetTranscriptAsync(string videoUrl, CancellationToken ct)`
2. `ISummaryService`
   - `Task<string> SummarizeAsync(string transcript, CancellationToken ct)`
3. `IModelAvailabilityService`
   - `Task<bool> IsAvailableAsync(CancellationToken ct)`
4. `IRequestRepository`
   - CRUD для `summary_requests`.
5. `ITelegramNotifier`
   - Отправка сообщений пользователю.

## 5. MVP Workflow Rules
1. Если субтитры не найдены:
   - статус `Failed`,
   - пользователю отправляется понятное сообщение.
2. Для субтитров использовать flow:
   - `yt-dlp --list-subs`,
   - выбор original auto-subtitle selector (`*-orig` или `Original` в описании),
   - `--write-auto-subs --sub-langs <exact selector> --sub-format srv1`.
3. Если original auto-subtitle track не найден:
   - не выбирать translated track,
   - не делать fallback на `ru`/`en`,
   - вернуть `NoSubtitles`.
4. Если LLM недоступна:
   - пользователю отправляется сообщение `Модель отключена, нужно подождать`,
   - задача переводится в `WaitingModel`,
   - задача остается в очереди до восстановления модели,
   - повторная проверка модели идет по backoff-расписанию.
5. Если задача успешно завершена:
   - сохранить субтитры и summary в отдельной таблице контента в БД,
   - отправить ответ в Telegram на русском.

## 6. Done Criteria For Generated Code
1. `docker compose up` поднимает рабочее окружение.
2. Можно отправить ссылку в Telegram и получить саммари.
3. При недоступной модели задача переходит в `WaitingModel`, а пользователь получает корректное уведомление.
4. После восстановления модели задача автоматически дорабатывается.
5. Тесты проходят локально.
6. Логи позволяют проследить путь запроса от приема до ответа по `traceId`.
7. В trace logs должны быть различимы этапы `yt_dlp_list_subs_started/completed`, выбор original selector и финальный download step.

## 7. Open Decisions (Need User Input)
1. Какой LLM провайдер используется на MVP.
2. Предпочтительный Telegram режим: webhook или long polling.
3. Ограничения по максимальной длине итогового саммари.
4. Политика chunking для длинных транскриптов при лимите 256KB.
