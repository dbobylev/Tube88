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
4. Subtitle service: загружает субтитры с помощью `yt-dlp`.
5. AI summary service: генерирует саммари на основе транскрипта.
6. Delivery service: отправляет ответ пользователю в Telegram.

## Технологии
- C#
- Docker
- PostgreSQL

## Документация
- [Product Spec](docs/product-spec.md)
- [Architecture](docs/architecture.md)
- [Implementation Plan](docs/plan.md)
- [AI Handoff](docs/ai-handoff.md)
