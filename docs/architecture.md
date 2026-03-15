# Architecture

## 1. High-Level Flow
1. Пользователь отправляет YouTube URL в Telegram-бот.
2. Бот валидирует URL и создает задачу в БД (`Pending`).
3. Worker выбирает задачу и переводит в `Processing`.
4. Worker извлекает авто-сгенерированные субтитры.
5. Worker проверяет доступность AI модели.
6. Если модель недоступна, задача переводится в `WaitingModel`, пользователю отправляется сообщение `Модель отключена, нужно подождать`.
7. Планировщик периодически проверяет доступность модели и возвращает задачи `WaitingModel` обратно в `Pending`.
8. Worker генерирует саммари при доступной модели.
9. Worker сохраняет субтитры и саммари в отдельной таблице контента.
10. Worker переводит задачу в `Completed`, Delivery отправляет итог в Telegram.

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
   - Двухшаговый flow: `--list-subs` -> выбор original selector -> скачивание exact auto-subtitles.
   - Никакого конфигурируемого fallback по языкам.
   - Нормализация текста субтитров.
4. `AI Summary Provider`
   - Формирование prompt.
   - Итоговый ответ всегда на русском независимо от языка транскрипта.
   - Вызов LLM с лимитом входного контекста 256KB.
5. `Model Availability Monitor`
   - Проверка доступности домашней модели.
   - Переотправка задач из `WaitingModel` в очередь обработки.
6. `Storage (PostgreSQL)`
   - Хранение задач, событий, субтитров и саммари.

## 3. Data Model (Draft)

### Table: `summary_requests`
1. `id` (uuid, pk)
2. `telegram_user_id` (text)
3. `video_url` (text)
4. `video_id` (text)
5. `status` (text: `Pending|Processing|WaitingModel|Completed|Failed`)
6. `error_code` (text, nullable)
7. `error_message` (text, nullable)
8. `trace_id` (text)
9. `retry_count` (int, default 0)
10. `next_retry_at` (timestamp, nullable)
11. `last_model_error` (text, nullable)
12. `created_at` (timestamp)
13. `updated_at` (timestamp)

### Table: `summary_contents`
1. `id` (uuid, pk)
2. `request_id` (uuid, fk -> `summary_requests.id`, unique)
3. `subtitle_text` (text)
4. `summary_text` (text)
5. `language` (text: `ru|en|mixed`)
6. `subtitle_source` (text: `auto`)
7. `created_at` (timestamp)
8. `updated_at` (timestamp)

### Table: `request_events`
1. `id` (uuid, pk)
2. `request_id` (uuid, fk -> `summary_requests.id`)
3. `event_type` (text)
4. `payload_json` (jsonb)
5. `trace_id` (text)
6. `created_at` (timestamp)

### Table: `trace_logs`
1. `id` (bigserial, pk)
2. `trace_id` (text)
3. `request_id` (uuid, nullable)
4. `level` (text)
5. `component` (text)
6. `message` (text)
7. `details_json` (jsonb, nullable)
8. `created_at` (timestamp)
9. Index `idx_trace_logs_trace_id_created_at` (`trace_id`, `created_at`)
10. Index `idx_trace_logs_request_id_created_at` (`request_id`, `created_at`)

`details_json` хранит `{ context, exception }`. Ошибка записи в `trace_logs` не должна прерывать основной flow (best-effort).

## 4. External Integrations
1. Telegram Bot API.
2. `yt-dlp` для получения списка subtitle tracks и скачивания exact original auto-subtitles.
3. LLM provider API (конкретный провайдер определяется отдельно).

## 5. Reliability Patterns
1. Retry для внешних вызовов с экспоненциальной задержкой.
2. Таймауты на каждый внешний запрос.
3. Idempotency key на уровне `videoId + userId + time window`.
4. Если original subtitle track не найден, pipeline завершает subtitle stage ошибкой `NoSubtitles` без fallback на другой язык.
5. Для состояния `WaitingModel` используется отложенная повторная обработка по расписанию.
6. Dead-letter статус (`Failed`) с причиной и возможностью ручного ретрая.

## 6. Deferred Processing Logic (`WaitingModel`)
1. При ошибке недоступности модели worker выставляет `status=WaitingModel`.
2. Сразу отправляется одно уведомление пользователю: `Модель отключена, нужно подождать`.
3. В `summary_requests` сохраняются поля:
   - `next_retry_at` (время следующей попытки),
   - `retry_count`,
   - `last_model_error`.
4. Фоновый `Model Availability Monitor` раз в N секунд проверяет модель.
5. При недоступной модели:
   - увеличивает `retry_count`,
   - рассчитывает новый `next_retry_at` (backoff с upper bound),
   - не держит задачу в ожидании дольше 3 дней суммарно,
   - пишет событие в `request_events` и `trace_logs`.
6. При доступной модели:
   - переводит задачу в `Pending`,
   - worker продолжает обработку с этапа генерации саммари.

## 7. Deployment Target
1. Основной runtime target: Ubuntu Server.
2. Сервисы запускаются через Docker Compose или systemd unit wrappers.
