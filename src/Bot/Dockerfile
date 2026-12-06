FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY YoutubeSummary.sln ./
COPY src/Bot/Bot.csproj src/Bot/
RUN dotnet restore src/Bot/Bot.csproj

COPY src/Bot/ src/Bot/
# Guard against host build artifacts accidentally copied from the context.
RUN rm -rf src/Bot/bin src/Bot/obj \
    && dotnet restore src/Bot/Bot.csproj \
    && dotnet publish src/Bot/Bot.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app
RUN apt-get update \
    && apt-get install -y --no-install-recommends python3 python3-pip nodejs ca-certificates curl ffmpeg \
    && python3 -m pip install --no-cache-dir --break-system-packages --pre telegramify-markdown \
    && curl -fL "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp" -o /usr/local/bin/yt-dlp \
    && chmod a+rx /usr/local/bin/yt-dlp \
    && yt-dlp --version \
    && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish .
RUN python3 -m pip install --no-cache-dir --break-system-packages tokenizers==0.22.2 \
    && curl -fsSL --retry 3 "https://huggingface.co/Qwen/Qwen3.8-27B/resolve/37561816e66b5b9153b1b64c10968c18c1e6f4a0/tokenizer.json" \
       -o /app/Tools/qwen3.8-tokenizer.json \
    && echo "0997f410c57a1f4e53b09e4be8f4a172d90edd9564368fb0847030937229b9f3  /app/Tools/qwen3.8-tokenizer.json" | sha256sum -c - \
    && curl -fsSL --retry 3 "https://huggingface.co/Qwen/Qwen4-35B-A3B/resolve/c06f0c19d9411aba77f8d5948f69ae825c7161cb/tokenizer-compat/tokenizer.json" \
       -o /app/Tools/qwen4-tokenizer.json \
    && echo "acfb8b5f1aefe5b6705cb33f4bd82e0525efcd6c26658f26a15397696983262e  /app/Tools/qwen4-tokenizer.json" | sha256sum -c -
ENTRYPOINT ["dotnet", "Bot.dll"]
