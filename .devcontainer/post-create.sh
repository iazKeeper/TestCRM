#!/usr/bin/env bash
# Выполняется один раз после создания контейнера. Повторный запуск безопасен.
set -euo pipefail
cd "$(dirname "$0")/.."

if compgen -G '*.sln' >/dev/null || compgen -G '*.slnx' >/dev/null; then
  dotnet restore
else
  echo "Решения .NET в корне пока нет, restore пропущен."
fi
