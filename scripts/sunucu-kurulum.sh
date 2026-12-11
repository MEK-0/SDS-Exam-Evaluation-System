#!/bin/bash
# Ubuntu 24.04 sunucusunu hazırlar: Docker, swap, güvenlik duvarı ve .env dosyası. Tekrar çalıştırılabilir.
set -euo pipefail

root_dir=$(cd "$(dirname "$0")/.." && pwd)
env_file="$root_dir/.env"
generate_secrets=false

for argument in "$@"; do
    case $argument in
        --gizli-uret) generate_secrets=true ;;
        *)
            echo "Kullanım: scripts/sunucu-kurulum.sh [--gizli-uret]" >&2
            echo "  --gizli-uret  .env içindeki boş POSTGRES_PASSWORD ve Jwt__Key değerlerini openssl ile doldurur." >&2
            exit 2
            ;;
    esac
done

if [ "$(id -u)" -ne 0 ]; then
    echo "Bu betik root yetkisiyle çalışmalıdır: sudo scripts/sunucu-kurulum.sh" >&2
    exit 1
fi

install_docker() {
    if docker compose version >/dev/null 2>&1; then
        echo "Docker ve compose eklentisi zaten kurulu."
        return
    fi
    apt-get update
    apt-get install -y ca-certificates curl openssl
    install -m 0755 -d /etc/apt/keyrings
    curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
    chmod a+r /etc/apt/keyrings/docker.asc
    . /etc/os-release
    echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu ${UBUNTU_CODENAME:-$VERSION_CODENAME} stable" \
        >/etc/apt/sources.list.d/docker.list
    apt-get update
    apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
    systemctl enable --now docker
}

create_swap() {
    if swapon --show=NAME --noheadings | grep -q .; then
        echo "Swap zaten etkin."
        return
    fi
    if [ ! -f /swapfile ]; then
        fallocate -l 2G /swapfile
        chmod 600 /swapfile
        mkswap /swapfile
    fi
    swapon /swapfile
    grep -q '^/swapfile ' /etc/fstab || echo '/swapfile none swap sw 0 0' >>/etc/fstab
}

configure_firewall() {
    apt-get install -y ufw
    ufw allow 22/tcp
    ufw allow 80/tcp
    ufw allow 443/tcp
    ufw allow 443/udp
    ufw --force enable
}

fill_secret() {
    local key=$1
    if grep -Eq "^${key}=.+" "$env_file"; then
        return
    fi
    local value
    value=$(openssl rand -hex 32)
    sed -i "s|^${key}=.*|${key}=${value}|" "$env_file"
    echo "${key} üretildi ve .env dosyasına yazıldı."
}

prepare_env() {
    if [ ! -f "$env_file" ]; then
        cp "$root_dir/.env.example" "$env_file"
        chmod 600 "$env_file"
        if [ "$generate_secrets" = true ]; then
            fill_secret POSTGRES_PASSWORD
            fill_secret Jwt__Key
        fi
        echo
        echo "UYARI: $env_file oluşturuldu. Lütfen doldurun, sonra bu betiği yeniden çalıştırın veya compose komutuna geçin:" >&2
        echo "  - SDS_DOMAIN, ACME_EMAIL" >&2
        echo "  - Bootstrap__AdminUsername, Bootstrap__AdminPassword (en az 12 karakter)" >&2
        if [ "$generate_secrets" = false ]; then
            echo "  - POSTGRES_PASSWORD, Jwt__Key (veya betiği --gizli-uret ile yeniden çalıştırın)" >&2
        fi
        exit 1
    fi
    chmod 600 "$env_file"
    if [ "$generate_secrets" = true ]; then
        fill_secret POSTGRES_PASSWORD
        fill_secret Jwt__Key
    fi
}

install_docker
create_swap
configure_firewall
prepare_env

echo
echo "Sunucu hazır. Başlatmak için:"
echo "  docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d --build"
