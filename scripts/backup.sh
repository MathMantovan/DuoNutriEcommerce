#!/bin/sh
# Loop de backup: gera um dump por dia e apaga os com mais de 7 dias.
set -eu
RETENCAO_DIAS="${RETENCAO_DIAS:-7}"
HORA_ALVO="${HORA_ALVO:-03:00}"

fazer_backup() {
  arquivo="/backups/duonutri-$(date +%Y%m%d-%H%M%S).sql.gz"
  if pg_dump --no-owner | gzip > "$arquivo.tmp"; then
    mv "$arquivo.tmp" "$arquivo"
    echo "[backup] ok: $arquivo"
  else
    rm -f "$arquivo.tmp"
    echo "[backup] FALHOU" >&2
  fi
  find /backups -name 'duonutri-*.sql.gz' -mtime +"$RETENCAO_DIAS" -delete
}

echo "[backup] iniciado; um dump por dia as $HORA_ALVO, retencao $RETENCAO_DIAS dias"
ultimo=""
while true; do
  hoje="$(date +%Y%m%d)"
  if [ "$(date +%H:%M)" = "$HORA_ALVO" ] && [ "$ultimo" != "$hoje" ]; then
    fazer_backup
    ultimo="$hoje"
  fi
  sleep 30
done
