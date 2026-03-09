# Architecture

## 1. High-Level Flow
1. Пользователь отправляет YouTube URL в Telegram-бот.
2. Бот валидирует URL и создает задачу в БД (`Pending`).
3. Worker выбирает задачу и переводит в `Processing`.
4. Worker вызывает сервис получения субтитров.
5. Worker вызывает AI сервис для генерации саммари.
6. Worker сохраняет результат и переводит задачу в `Completed`.
7. Delivery компонент отправляет ответ пользователю в Telegram.

## 2. Components
1. `Bot API`
   - Прием сообщений.
   - Валидация URL.
   - Постановка задачи.
2. `Worker`
   - Оркестрация этапов обработки.
   - Retry и error handling.
3. `Subtitle Provider`
   - Обертка над `yt-dlp`.
   - Нормализация текста субтитров.
4. `AI Summary Provider`
   - Формирование prompt.
   - Вызов LLM.
5. `Storage (PostgreSQL)`
   - Хранение задач, событий, результатов.

## 3. Data Model (Draft)

### Table: `summary_requests`
1. `id` (uuid, pk)
2. `telegram_user_id` (text)
3. `video_url` (text)
4. `video_id` (text)
5. `status` (text: `Pending|Processing|Completed|Failed`)
6. `error_code` (text, nullable)
7. `error_message` (text, nullable)
8. `summary_text` (text, nullable)
9. `created_at` (timestamp)
10. `updated_at` (timestamp)

### Table: `request_events`
1. `id` (uuid, pk)
2. `request_id` (uuid, fk -> `summary_requests.id`)
3. `event_type` (text)
4. `payload_json` (jsonb)
5. `created_at` (timestamp)

## 4. External Integrations
1. Telegram Bot API.
2. `yt-dlp` для получения субтитров.
3. LLM provider API (конкретный провайдер определяется отдельно).

## 5. Reliability Patterns
1. Retry для внешних вызовов с экспоненциальной задержкой.
2. Таймауты на каждый внешний запрос.
3. Idempotency key на уровне `videoId + userId + time window`.
4. Dead-letter статус (`Failed`) с причиной и возможностью ручного ретрая.
