#!/usr/bin/env bash
# Настраивает VPS (Ubuntu или Debian) и запускает приложение. Вызывается из deploy.sh, повторный запуск безопасен.
set -euo pipefail

if [[ $(id -u) -ne 0 ]]; then
    echo "Нужны права root" >&2
    exit 1
fi
cd "$(dirname "$0")/.."
umask 077

# Настройки прошлого запуска; заданные сейчас переменные важнее.
saved() { [[ -f .deploy ]] && sed -n "s/^$1=//p" .deploy || true; }
domain=${DOMAIN-$(saved DOMAIN)}
no_auth=${NO_AUTH-$(saved NO_AUTH)}
http_port=${HTTP_PORT:-$(saved HTTP_PORT)}
http_port=${http_port:-8081}
app_port=${APP_PORT:-$(saved APP_PORT)}
app_port=${app_port:-8080}
if [[ ! $http_port =~ ^[0-9]+$ || ! $app_port =~ ^[0-9]+$ || $http_port == "$app_port" ]]; then
    echo "HTTP_PORT и APP_PORT: ожидаются два разных номера порта" >&2
    exit 2
fi
if [[ -n $domain && ! $domain =~ ^[A-Za-z0-9.-]+$ ]]; then
    echo "DOMAIN: ожидается имя вида booking.example.com" >&2
    exit 2
fi

# Сборке .NET мало 1 ГБ памяти.
memory_kb=$(awk '/^(MemTotal|SwapTotal):/ { sum += $2 } END { print sum }' /proc/meminfo)
if (( memory_kb < 2000000 )) && [[ ! -e /swapfile ]]; then
    echo "==> Мало памяти, создаётся swap 2 ГБ"
    if fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile >/dev/null && swapon /swapfile; then
        echo '/swapfile none swap sw 0 0' >> /etc/fstab
    else
        rm -f /swapfile
        echo "Swap создать не удалось (так бывает в контейнерных VPS), продолжаю без него." >&2
    fi
fi

if ! docker compose version >/dev/null 2>&1; then
    echo "==> Установка Docker"
    command -v curl >/dev/null || { apt-get update -qq && apt-get install -y -qq curl ca-certificates; }
    # Официальный установочный скрипт Docker. umask по умолчанию, иначе apt не прочитает ключ репозитория.
    installer=$(mktemp)
    curl -fsSL https://get.docker.com -o "$installer"
    (umask 022 && sh "$installer")
    rm -f "$installer"
fi
if command -v systemctl >/dev/null && [[ -d /run/systemd/system ]]; then
    systemctl enable --now docker
fi

if ! command -v nginx >/dev/null; then
    echo "==> Установка nginx"
    (umask 022 && apt-get update -qq && apt-get install -y -qq nginx)
fi

password=
auth=
htpasswd=/etc/nginx/testcrm.htpasswd
if [[ $no_auth != 1 ]]; then
    password=${PASSWORD:-$(cat .password 2>/dev/null || true)}
    [[ -n $password ]] || password=$(head -c 12 /dev/urandom | base64 | tr -d '/+=')
    printf '%s\n' "$password" > .password
    printf 'demo:%s\n' "$(printf '%s\n' "$password" | openssl passwd -apr1 -stdin)" > "$htpasswd"
    # Читать файл должен рабочий процесс nginx.
    chmod 644 "$htpasswd"
    auth="auth_basic \"TestCRM\";
    auth_basic_user_file $htpasswd;"
fi
printf 'DOMAIN=%s\nNO_AUTH=%s\nHTTP_PORT=%s\nAPP_PORT=%s\n' "$domain" "$no_auth" "$http_port" "$app_port" > .deploy

echo "==> Сборка и запуск"
# Приложение слушает только 127.0.0.1, снаружи к нему ведёт nginx.
export APP_PORT=127.0.0.1:$app_port
compose=(docker compose -f docker-compose.yml -f deploy/docker-compose.vps.yml)
"${compose[@]}" up -d --build --remove-orphans

echo "==> Проверка"
for _ in $(seq 60); do
    if curl -fsS -o /dev/null "http://127.0.0.1:$app_port/" 2>/dev/null; then
        ready=1
        break
    fi
    sleep 2
done
if [[ -z ${ready-} ]]; then
    "${compose[@]}" logs --tail 50 app >&2
    echo "Приложение не отвечает, лог выше." >&2
    exit 1
fi

echo "==> Настройка nginx"
# Пишется только свой файл, остальная конфигурация сервера не меняется.
conf=/etc/nginx/conf.d/testcrm.conf
previous=$(cat "$conf" 2>/dev/null || true)
if [[ -n $domain ]]; then
    listen="listen 80;
    server_name $domain;"
else
    # Без домена отдельный порт, чтобы не пересечься с другими сайтами.
    listen="listen $http_port default_server;
    server_name _;"
fi
cat > "$conf" <<NGINX
server {
    $listen
    $auth

    location / {
        proxy_pass http://127.0.0.1:$app_port;
        proxy_set_header Host \$http_host;
        proxy_set_header X-Forwarded-For \$proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto \$scheme;
    }
}
NGINX
chmod 644 "$conf"
# Ошибочный файл не должен остаться: из-за него nginx не перезапустится со всеми сайтами.
if ! nginx -t; then
    if [[ -n $previous ]]; then printf '%s\n' "$previous" > "$conf"; else rm -f "$conf"; fi
    echo "nginx не принял конфигурацию, прежняя возвращена." >&2
    exit 1
fi
if command -v systemctl >/dev/null && [[ -d /run/systemd/system ]]; then
    systemctl enable --now nginx
    systemctl reload nginx
else
    nginx -s reload 2>/dev/null || nginx
fi

if [[ -n $domain ]]; then
    echo "==> Сертификат"
    command -v certbot >/dev/null || (umask 022 && apt-get update -qq && apt-get install -y -qq certbot python3-certbot-nginx)
    email=(--register-unsafely-without-email)
    [[ -z ${CERT_EMAIL-} ]] || email=(-m "$CERT_EMAIL")
    # Выпускает сертификат или подключает уже выпущенный и дописывает HTTPS в наш файл. Продление certbot делает сам.
    (umask 022 && certbot --nginx -n --agree-tos "${email[@]}" -d "$domain" --redirect --keep-until-expiring)
fi

address=${domain:+https://$domain}
echo
echo "Готово: ${address:-http://<IP сервера>:$http_port}"
if [[ -n $password ]]; then
    echo "Логин: demo   Пароль: $password"
else
    echo "ВНИМАНИЕ: сайт открыт всем, а войти можно под любым телефоном с кодом 0000."
fi
if [[ -z $domain ]]; then
    echo "Без домена соединение не шифруется. Для HTTPS повторите запуск с DOMAIN=..."
fi
