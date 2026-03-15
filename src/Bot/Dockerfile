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
ENTRYPOINT ["dotnet", "Bot.dll"]
