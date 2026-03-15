# Request State Machine

Документ описывает жизненный цикл `summary_request` и правила переходов для воркера.

## 1. States

| State | Назначение |
|---|---|
| `Pending` | Задача создана и ожидает обработки |
| `Processing` | Воркeр выполняет этапы обработки |
| `WaitingModel` | Модель недоступна, задача отложена до следующей попытки |
| `Completed` | Саммари успешно сформировано и отправлено |
| `Failed` | Невосстановимая ошибка обработки |

## 2. Events

| Event | Описание |
|---|---|
| `RequestCreated` | Создан новый запрос из Telegram |
| `WorkerPicked` | Воркeр забрал задачу в работу |
| `SubtitlesFetched` | Авто-субтитры успешно получены |
| `ModelUnavailable` | Модель недоступна |
| `RetryScheduled` | Назначена следующая попытка |
| `ModelAvailable` | Модель снова доступна |
| `SummaryGenerated` | Саммари успешно получено |
| `DeliverySucceeded` | Ответ отправлен пользователю |
| `NonRecoverableError` | Ошибка, не подлежащая ретраю |

## 3. Transition Table

| From | Event | Guard | To | Side Effects |
|---|---|---|---|---|
| `Pending` | `WorkerPicked` | `now >= next_retry_at` or `next_retry_at is null` | `Processing` | lock row, write `request_events`, write `trace_logs` |
| `Processing` | `SubtitlesFetched` | subtitles not empty | `Processing` | normalize transcript, enforce 256KB input limit |
| `Processing` | `ModelUnavailable` | model healthcheck failed | `WaitingModel` | send Telegram notice `Модель отключена, нужно подождать` (one-time per waiting cycle), set `retry_count += 1`, set `next_retry_at` |
| `WaitingModel` | `RetryScheduled` | `now < next_retry_at` | `WaitingModel` | keep queued, no user spam |
| `WaitingModel` | `ModelAvailable` | healthcheck passed and `now >= next_retry_at` | `Pending` | clear `last_model_error`, enqueue for worker |
| `Processing` | `SummaryGenerated` | summary not empty | `Processing` | persist `subtitle_text` and `summary_text` in `summary_contents` |
| `Processing` | `DeliverySucceeded` | telegram send ok | `Completed` | finalize status, update timestamps |
| `Processing` | `NonRecoverableError` | retry policy exhausted or invalid input | `Failed` | persist `error_code`, `error_message`, write trace |

## 4. Backoff Policy for `WaitingModel`

1. Initial delay: 30 seconds.
2. Formula: `next_delay = min(30s * 2^retry_count, 15m)`.
3. Jitter: `0..20%` randomization.
4. Maximum total waiting time for model availability: 3 days.
5. `retry_count` resets to `0` after successful completion.

## 5. Idempotency Rules

1. Один активный запрос на ключ `video_id + telegram_user_id` в заданном time window.
2. Повторная отправка сообщения о недоступной модели запрещена до смены статуса из `WaitingModel`.
3. Повторная доставка финального саммари в Telegram запрещена, если статус уже `Completed`.

## 6. Traceability

1. Каждый переход состояния пишет запись в `request_events`.
2. Каждый шаг воркера пишет структурированный лог в `trace_logs` с тем же `trace_id`.
3. Для каждого `trace_id` должна быть восстановима полная цепочка: intake -> subtitles -> model wait/retry -> summary -> delivery.

## 7. Mermaid Diagram

```mermaid
stateDiagram-v2
    [*] --> Pending: RequestCreated
    Pending --> Processing: WorkerPicked
    Processing --> WaitingModel: ModelUnavailable
    WaitingModel --> WaitingModel: RetryScheduled
    WaitingModel --> Pending: ModelAvailable
    Processing --> Completed: SummaryGenerated + DeliverySucceeded
    Processing --> Failed: NonRecoverableError
    Completed --> [*]
    Failed --> [*]
```
