# AI Handoff Guide

Документ задает правила для ИИ, который будет генерировать код проекта.

## 1. Objective
Сгенерировать рабочий MVP сервиса YouTubeSummary на C# с Telegram-интеграцией, worker-пайплайном и PostgreSQL.

## 2. Must-Have Deliverables
1. Solution со структурой проектов:
   - `src/Bot`
   - `src/Worker`
   - `src/Infrastructure`
   - `tests/*`
2. Docker-конфигурация для локального запуска.
3. Миграции БД.
4. Минимальные unit/integration тесты.
5. Обновленный `README` с инструкцией запуска.

## 3. Coding Constraints
1. Язык: C# (.NET LTS).
2. Все внешние ключи и токены через env vars.
3. Ошибки внешних API не должны падать без обработки.
4. Логи должны содержать `requestId` и `videoId`.
5. Весь асинхронный I/O через `async/await`.

## 4. Interfaces to Implement
1. `ISubtitleService`
   - `Task<string> GetTranscriptAsync(string videoUrl, CancellationToken ct)`
2. `ISummaryService`
   - `Task<string> SummarizeAsync(string transcript, CancellationToken ct)`
3. `IRequestRepository`
   - CRUD для `summary_requests`.
4. `ITelegramNotifier`
   - Отправка сообщений пользователю.

## 5. MVP Workflow Rules
1. Если субтитры не найдены:
   - статус `Failed`,
   - пользователю отправляется понятное сообщение.
2. Если LLM недоступна:
   - минимум 3 retry попытки,
   - затем `Failed`.
3. Если задача успешно завершена:
   - сохранить summary в БД,
   - отправить ответ в Telegram.

## 6. Done Criteria For Generated Code
1. `docker compose up` поднимает рабочее окружение.
2. Можно отправить ссылку в Telegram и получить саммари.
3. Тесты проходят локально.
4. Логи позволяют проследить путь запроса от приема до ответа.

## 7. Open Decisions (Need User Input)
1. Какой LLM провайдер используется на MVP.
2. Предпочтительный Telegram режим: webhook или long polling.
3. Ограничения по максимальной длине итогового саммари.
