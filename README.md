_Преамбула от автора:_  
Этот проект полностью сгенерирован с помощью ИИ (**GPT-5.4** + codex)  
Основная цель упражнения — познакомиться с инструментами разработки ИИ.  
Это мой первый проект, написанный в таком формате.

### Результаты
#### Плюсы:
- Скорость разработки колоссальная. Проект написан за неделю в неторопливом режиме
- ИИ действительно генерирует рабочий код в большом объеме. (Не верил пока сам не увидел)
- Были проблемы ошибки и косяки, но они исправлялись легко и непринуждённо. Ошибок было не больше чем при ручной разработке
- В проекте мы так же настроили простой ci/cd с автоматической сборкой, тестами и деплоем
- Сам сервис действительно полезный и удобный, пользуюсь им каждый день (дома стоит qwen3.5)

#### Минусы:
- Чувствую себя на втором плане в проекте, по началу я пытался следить за каждым шагом ИИ, вчитываться и проверял код, вносил исправления. На начальных этапах это точно сыграло положительную роль. Но потом я отпустил ситуацию и просто общался в чате с ИИ, слегка поглядывая на структуру приложения. Приходилось несколько раз брать паузу, чтобы разобраться в тонкостях реализации. 
- Как следствие, практический опыт в таком формате накапливается хуже. Новые темы запоминаются поверхностно.
- Познакомился с термином оверинжиниринг. 10 000 строк в проекте. Серьезно? Для такой небольшой задачи!?
- Некоторые тесты смешные, лишь бы нагенерировать побольше. И о чудо, они всегда на 100% проходят несмотря на то, что всегда есть что исправить.

_далее описание от ИИ..._

---

# YouTubeSummary
Сервис для получения краткого текстового резюме YouTube-видео через Telegram.

## Цель
Личный инструмент, который по ссылке на видео:
1. Получает субтитры.
2. Формирует саммари через ИИ.
3. Возвращает результат пользователю в Telegram.

## Основные компоненты
1. Telegram-бот: принимает ссылку и возвращает готовый ответ.
2. PostgreSQL: хранит запросы, статусы обработки и результаты.
3. Worker: обрабатывает очередь задач и координирует пайплайн.
4. Subtitle service: через `yt-dlp` сначала определяет original auto-subtitle track, потом скачивает exact selector этого трека.
5. AI summary service: генерирует саммари на основе транскрипта (контекст до 256KB) и всегда возвращает ответ пользователю на русском.
6. Delivery service: отправляет ответ пользователю в Telegram.
7. Telegram formatter: перед отправкой прогоняет итоговое summary через `telegramify-markdown`, вызываемый как внешний Python-процесс.
8. Trace logging: детально логирует каждый этап по `traceId`.

## Технологии
- C#
- Docker
- PostgreSQL

## Deployment
- Target environment: Ubuntu Server

## Особенности домена
1. Основной тип контента: интервью и подкасты на русском и английском.
2. Обычно отсутствуют готовые субтитры, поэтому приоритет на авто-субтитры.
3. Язык субтитров заранее неизвестен: система сначала делает `yt-dlp --list-subs`, выбирает original track (`*-orig` / `Original`) и только потом скачивает exact auto-subtitles.
4. Типичная длина видео: от 30 минут до нескольких часов.

## Поведение при недоступной модели
1. Если модель временно недоступна, пользователю отправляется сообщение: `Модель отключена, нужно подождать`.
2. Задача не завершается ошибкой, а остается в очереди в состоянии ожидания.
3. После восстановления модели обработка продолжается автоматически.

## Документация
- [Product Spec](docs/product-spec.md)
- [Architecture](docs/architecture.md)
- [Implementation Plan](docs/plan.md)
- [AI Handoff](docs/ai-handoff.md)
- [State Machine](docs/state-machine.md)
- [Infra](infra/README.md)

## Implemented MVP Flow
Реализованы intake, worker pipeline и финальная доставка результата:
1. Telegram long polling (`src/Bot`).
2. Валидация YouTube URL и извлечение `video_id`.
3. Создание записи в `summary_requests` со статусом `Pending` и сохранением `telegram_user_id` + `telegram_chat_id`.
4. Worker извлекает авто-субтитры, генерирует саммари и сохраняет результат в `summary_contents`.
5. Перед доставкой summary форматируется через `telegramify-markdown`, запущенный как внешний Python-процесс, чтобы Telegram MarkdownV2 не превращал ответ в текст с кучей служебных `*` и `\`.
6. Готовое саммари отправляется обратно в Telegram, а `Completed` выставляется только после успешной доставки (`DeliverySucceeded`).

## Environment Variables
- `TELEGRAM_BOT_TOKEN` (required)
- `POSTGRES_CONNECTION_STRING` (required)
- `TELEGRAM_POLL_TIMEOUT_SECONDS` (optional, default: `30`)
- `POLL_ERROR_DELAY_SECONDS` (optional, default: `3`)
- `HTTP_TIMEOUT_SECONDS` (optional, default: `60`)
- `YtDlp__BinaryPath` (optional, default: `yt-dlp`)
- `YtDlp__TimeoutSeconds` (optional, default: `120`)
- `Ollama__BaseUrl` (required in LAN setup, example: `http://192.168.1.10:11434`)
- `Ollama__Model` (optional, default: `llama3.1:8b`)
- `Ollama__TimeoutSeconds` (optional, default: `120`)
- `Ollama__Temperature` (optional, default: `0.2`)
- `Ollama__MaxInputBytes` (optional, default `262144`). Maximum source bytes per generation request. For Qwen3.8, Tube88 checks rendered prompt token counts for transcript parts and merge batches before falling back to smaller pieces. Other models and unavailable tokenizers use conservative UTF-8 budgeting.
- `Ollama__QwenTokenizerPath` (optional). Path to the Qwen3.8 tokenizer JSON when running outside the container. Install Python `tokenizers` for local token counting. The bot image includes both.
- `Ollama__ContextTokens` (optional, default `32768`). Context window sent with each Ollama request.
- `Ollama__MaxOutputTokens` (optional, default `6144`). Space reserved for generated tokens, including thinking tokens when enabled.
- `Ollama__RetryCount` (optional, default: `2`)
- `Ollama__RetryBaseDelayMs` (optional, default: `500`)
- `Worker__PollIntervalMs` (optional, default: `5000`)
- `Worker__BatchSize` (optional, default: `1`)
- `Worker__MaxRetryCount` (optional, default: `3`, not used for `WaitingModel`)
- `Worker__RetryBaseDelayMs` (optional, default: `30000`)
- `Worker__MaxModelUnavailableWaitMs` (optional, default: `259200000` = 3 days)
- `TelegramFormatting__PythonBinaryPath` (optional, default: `python3`)
- `TelegramFormatting__SummaryDeliveryMode` (optional, default `Legacy`). Set `Rich` to deliver summaries as collapsed Rich Markdown messages. Long summaries are split at Markdown block boundaries into similarly sized parts of up to 32,768 UTF-8 bytes each, including the title and wrapper. Tube88 uses MarkdownV2 for the undelivered text if a block exceeds that limit or Telegram rejects the Rich format. Recreate the bot container after changing the value.
- `TelegramFormatting__ScriptPath` (optional, default: `Tools/telegram_markdown_formatter.py`)
- `TelegramFormatting__TimeoutSeconds` (optional, default: `30`)

Пример файла окружения: `.env.example`.

## Local Run (Docker Compose)
1. Создай `.env` на основе `.env.example` и укажи токен Telegram бота.
2. Запусти:

```bash
docker compose up --build
```

## Local Run (dotnet)
1. Подними PostgreSQL (локально или через docker).
2. Экспортируй переменные:

```bash
export TELEGRAM_BOT_TOKEN="your_token"
export POSTGRES_CONNECTION_STRING="Host=localhost;Port=5432;Database=youtubesummary;Username=postgres;Password=postgres"
```

3. Запусти бота:

```bash
dotnet run --project src/Bot/Bot.csproj
```

При старте приложения EF Core автоматически применяет миграции (`Database.MigrateAsync()`).

## Subtitle Retrieval
1. Сервис запускает `yt-dlp --list-subs <videoUrl>`.
2. Из вывода выбирается exact original subtitle selector, например `ru-orig` или `en-orig`.
3. Если original track не найден, запрос завершается ошибкой `NoSubtitles` без fallback на `ru`/`en`.
4. После выбора selector сервис скачивает только этот трек через `--write-auto-subs --sub-langs <selector> --sub-format srv1`.

## Summary Language
1. Язык саммари не конфигурируется.
2. Независимо от языка оригинальных субтитров итоговый prompt требует ответ на русском.

## EF Migrations
Создать новую миграцию:

```bash
dotnet ef migrations add <MigrationName> --project src/Bot/Bot.csproj --output-dir Persistence/Migrations
```

Применить миграции вручную (если нужно отдельно от запуска бота):

```bash
dotnet ef database update --project src/Bot/Bot.csproj
```

## Build and Test
```bash
dotnet build YoutubeSummary.sln
dotnet test YoutubeSummary.sln
```

## Docker Compose (OpenVPN)
Use the optional VPN override only when Telegram traffic must go through OpenVPN:

```bash
cp .env.vpn.example .env.vpn
docker compose --env-file .env --env-file .env.vpn -f docker-compose.yml -f docker-compose.vpn.yml up -d --build
```

Expected local secrets layout:

```text
secrets/openvpn/
  client.ovpn
  auth.txt      # optional
  ca.crt        # optional
  client.crt    # optional
  client.key    # optional
```

Notes:
- The VPN sidecar forces full-tunnel routing for the bot runtime.
- RFC1918 networks remain bypassed by default so Docker bridge traffic and LAN resources keep working.
- `Ollama__BaseUrl` is mirrored into the OpenVPN sidecar as `OLLAMA_BASE_URL`; if it points to a LAN/private host, a bypass route is added automatically.
- Use comma-separated `VPN_BYPASS_CIDRS` and `VPN_BYPASS_HOSTS` values for extra split-routing exceptions.
- `deploy.sh` auto-loads `.env.vpn` when it exists and enables the override if `ENABLE_OPENVPN=1`.
- The detailed smoke-check lives in `infra/openvpn/README.md`.

Extra config checks:

```bash
docker compose config
docker compose --env-file .env --env-file .env.vpn -f docker-compose.yml -f docker-compose.vpn.yml config
```

## CI Infrastructure
Инфраструктурные файлы для Gitea runner и job-образов лежат в `infra/`.

Основные сценарии:
1. Образ для test/build job с label `dotnet9`: `infra/job-images/dotnet9/Dockerfile`
2. Образ и compose для контейнера `gitea/act_runner`: `infra/gitea-runner/`
3. Docker assets для optional OpenVPN sidecar, используемого compose override: `infra/openvpn/`

Если на deploy-host присутствует `.env.vpn` и в нём выставлен `ENABLE_OPENVPN=1`, Gitea workflow использует `docker-compose.vpn.yml` при build/deploy и ожидает OpenVPN secrets в `secrets/openvpn/`.

## Проверка OLLAMA подключения
1. Убедись, что `Ollama__BaseUrl` указывает на доступный LAN-хост с OLLAMA.
2. Проверь модель на удаленном хосте (`ollama list`) и выставь `Ollama__Model`.
3. Запусти тесты:
```bash
dotnet test YoutubeSummary.sln
```

## Current Behavior
1. Валидный YouTube URL:
   - пользователю отправляется подтверждение с `RequestId`;
   - в БД создается `summary_requests` со статусом `Pending` и полем `telegram_chat_id`;
   - worker сохраняет субтитры и саммари в `summary_contents`;
   - итоговое саммари отправляется в Telegram;
   - статус `Completed` выставляется только после события `DeliverySucceeded`.
2. Невалидный URL:
   - бот отправляет сообщение о некорректной ссылке;
   - запись в БД не создается.
