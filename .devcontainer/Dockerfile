# Теги: https://mcr.microsoft.com/v2/devcontainers/dotnet/tags/list
# resolute (Ubuntu 26.04): в её репозитории postgresql-client той же мажорной версии, что и сервер в compose.
FROM mcr.microsoft.com/devcontainers/dotnet:3-10.0-resolute

RUN apt-get update && export DEBIAN_FRONTEND=noninteractive \
    && apt-get install -y --no-install-recommends postgresql-client-18 \
    && rm -rf /var/lib/apt/lists/*

# Рабочая папка примонтирована с Windows, владелец не совпадает с vscode.
# Настройка системная: если создать ~/.gitconfig, VS Code не скопирует в контейнер конфиг хоста.
RUN git config --system --add safe.directory /workspaces/TestCRM

USER vscode

# Каталоги под именованные volume'ы: иначе Docker создаст их от root.
RUN mkdir -p ~/.nuget/packages ~/.claude

ENV PATH="/home/vscode/.local/bin:/home/vscode/.dotnet/tools:${PATH}"

RUN dotnet tool install --global dotnet-ef --version '10.*'

# Нативный установщик: feature claude-code ставит для CLI устаревший Node 18.
RUN curl -fsSL https://claude.ai/install.sh | bash
