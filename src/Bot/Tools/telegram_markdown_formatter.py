#!/usr/bin/env python3
import json
import sys
import traceback

from telegramify_markdown import convert, entities_to_markdownv2, split_entities
from telegramify_markdown.config import get_runtime_config


def configure_runtime() -> None:
    cfg = get_runtime_config()
    cfg.markdown_symbol.heading_level_1 = ""
    cfg.markdown_symbol.heading_level_2 = ""
    cfg.markdown_symbol.heading_level_3 = ""
    cfg.markdown_symbol.heading_level_4 = ""
    cfg.markdown_symbol.heading_level_5 = ""
    cfg.markdown_symbol.heading_level_6 = ""


def main() -> int:
    try:
        configure_runtime()

        payload = json.loads(sys.stdin.buffer.read().decode("utf-8-sig"))
        markdown = payload["markdown"]
        max_utf16_len = int(payload["max_utf16_len"])

        if not isinstance(markdown, str) or not markdown.strip():
            raise ValueError("Field 'markdown' must be a non-empty string.")
        if max_utf16_len <= 0:
            raise ValueError("Field 'max_utf16_len' must be a positive integer.")

        text, entities = convert(markdown)
        chunks = [
            entities_to_markdownv2(chunk_text, chunk_entities)
            for chunk_text, chunk_entities in split_entities(
                text,
                entities,
                max_utf16_len=max_utf16_len,
            )
        ]

        if not chunks:
            raise ValueError("Formatter returned zero chunks.")

        sys.stdout.buffer.write(
            json.dumps({"chunks": chunks}, ensure_ascii=False).encode("utf-8")
        )
        return 0
    except Exception as ex:  # pragma: no cover - exercised in runtime integration
        sys.stderr.buffer.write(
            f"telegramify-markdown formatting failed: {ex}\n".encode("utf-8")
        )
        sys.stderr.buffer.write(traceback.format_exc().encode("utf-8"))
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
