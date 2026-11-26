import sys

from tokenizers import Tokenizer


def main():
    tokenizer = Tokenizer.from_file(sys.argv[1])
    text = sys.stdin.buffer.read().decode("utf-8")
    print(len(tokenizer.encode(text, add_special_tokens=False).ids))


if __name__ == "__main__":
    main()
