#!/bin/sh
# Ponto de entrada da imagem do Fiora.
#   (sem argumentos)  inicia o servidor web
#   migrate           aplica as migrations do EF Core e, se configurado, cria o administrador inicial
#   qualquer outro    executa o comando informado
set -eu

# O Render pode repetir o caminho do script ao executar o comando de pré-deploy.
if [ "${1:-}" = "$0" ] || [ "${1:-}" = "/app/docker-entrypoint.sh" ]; then
    shift
fi

# Monta a conexão a partir das partes injetadas pelo render.yaml ou pelo docker-compose.
if [ -z "${DATABASE_URL:-}" ] && [ -n "${DB_HOST:-}" ]; then
    : "${DB_PASSWORD:?Defina DB_PASSWORD}"
    DATABASE_URL="Host=${DB_HOST};Port=${DB_PORT:-5432};Database=${DB_NAME:-fiora};Username=${DB_USER:-fiora};Password='${DB_PASSWORD}';SSL Mode=${DB_SSLMODE:-Disable}"
    export DATABASE_URL
fi

# Discos montados pelo Render pertencem ao root: prepara as pastas privadas e reduz o privilégio.
run_as_app() {
    if [ "$(id -u)" = "0" ]; then
        for dir in "${DataProtection__KeysPath:-}" "${Autentique__StoragePath:-}"; do
            if [ -n "$dir" ]; then
                mkdir -p "$dir"
                chown -R app:app "$dir"
                chmod 700 "$dir"
            fi
        done
        exec setpriv --reuid=app --regid=app --init-groups "$@"
    fi
    exec "$@"
}

case "${1:-serve}" in
    serve)
        run_as_app dotnet /app/Fiora.dll
        ;;
    migrate)
        echo "Aplicando migrations..."
        /app/efbundle
        if [ -n "${IdentitySeed__AdminPassword:-}" ]; then
            echo "Conferindo roles e administrador inicial..."
            dotnet /app/Fiora.dll --seed-admin
        fi
        echo "Banco pronto."
        ;;
    *)
        run_as_app "$@"
        ;;
esac
