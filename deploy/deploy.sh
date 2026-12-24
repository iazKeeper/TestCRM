#!/usr/bin/env bash
# Копирует исходники на VPS и запускает там настройку. Выполняется на вашей машине.
#
#   deploy/deploy.sh root@203.0.113.10
#   DOMAIN=booking.example.com deploy/deploy.sh root@203.0.113.10
#
# Переменные (все необязательные):
#   DOMAIN      домен или поддомен для приложения, указывающий на сервер: включает HTTPS. Запоминается.
#   CERT_EMAIL  почта для Let's Encrypt, нужна только при первом выпуске сертификата.
#   HTTP_PORT   порт nginx для приложения без домена, по умолчанию 8081. Запоминается.
#   APP_PORT    внутренний порт приложения на 127.0.0.1, по умолчанию 8080. Запоминается.
#   PASSWORD    общий пароль на вход в сайт (логин demo). Если не задан, создаётся на сервере.
#   NO_AUTH     1 — открыть сайт без пароля, 0 — вернуть пароль. Запоминается на сервере.
#   SSH_PORT    порт SSH, по умолчанию 22.
#   REMOTE_DIR  папка на сервере, по умолчанию testcrm в домашней папке.
set -euo pipefail

if [[ $# -ne 1 || $1 == -* ]]; then
    echo "Использование: $0 пользователь@сервер" >&2
    exit 2
fi
target=$1
dir=${REMOTE_DIR:-testcrm}
if [[ ! $dir =~ ^[A-Za-z0-9._/-]+$ ]]; then
    echo "REMOTE_DIR: допустимы буквы, цифры и . _ / -" >&2
    exit 2
fi
root=$(cd "$(dirname "$0")/.." && pwd)

# Одно соединение на весь скрипт: пароль SSH спрашивается один раз.
control=$(mktemp -d)
ssh_opts=(-p "${SSH_PORT:-22}" -o ControlMaster=auto -o "ControlPath=$control/s" -o ControlPersist=60)
trap 'ssh "${ssh_opts[@]}" -O exit "$target" 2>/dev/null || true; rm -rf "$control"' EXIT

echo "==> Проверка сервера"
# rsync нужен на обеих сторонах. Чужую непустую папку не трогаем.
ssh -t "${ssh_opts[@]}" "$target" "
    set -e
    if [ -d '$dir' ] && [ -n \"\$(ls -A '$dir')\" ] && [ ! -f '$dir/deploy/setup.sh' ]; then
        echo 'Папка $dir занята другими файлами. Задайте другую через REMOTE_DIR.' >&2
        exit 1
    fi
    if ! command -v rsync >/dev/null; then
        sudo=; [ \"\$(id -u)\" = 0 ] || sudo=sudo
        \$sudo apt-get update -qq && \$sudo apt-get install -y -qq rsync
    fi
    mkdir -p '$dir'"

echo "==> Копирование исходников"
# Копируется только перечисленное. Остальное на сервере (пароль, настройки) --delete не трогает.
rsync -az --delete -e "ssh ${ssh_opts[*]}" \
    --exclude='bin/' --exclude='obj/' --exclude='.env*' \
    --include='/docker-compose.yml' --include='/.dockerignore' \
    --include='/src/***' --include='/deploy/***' \
    --exclude='*' \
    "$root/" "$target:$dir/"

echo "==> Настройка сервера"
vars=
for name in DOMAIN CERT_EMAIL HTTP_PORT APP_PORT PASSWORD NO_AUTH; do
    if [[ -n ${!name+x} ]]; then
        vars+=" $name=$(printf '%q' "${!name}")"
    fi
done
ssh -t "${ssh_opts[@]}" "$target" "
    sudo=; [ \"\$(id -u)\" = 0 ] || sudo=sudo
    \$sudo env$vars bash '$dir/deploy/setup.sh'"
