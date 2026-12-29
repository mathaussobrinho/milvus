#!/usr/bin/env bash
# Uso na VPS (pasta do clone git, ex.: /root/visohelp-git):
#   bash deploy/vps-update.sh
set -eu
REPO_ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$REPO_ROOT"
git pull origin main
# O pacote do agente Windows é gerado na máquina de desenvolvimento
# (installer/publish-release.ps1) e copiado manualmente. Sem ele, ou com ele
# velho, o painel distribui agente desatualizado (inventário incompleto).
AGENT_ZIP="apps/web/public/downloads/VisoHelp.Agent.zip"
if [[ ! -f "$AGENT_ZIP" ]]; then
  echo "AVISO: $AGENT_ZIP não existe — download do agente no painel vai falhar."
  echo "       Gere com installer/publish-release.ps1 (Windows) e copie pra cá antes do build da web."
elif [[ -n "$(find apps/agent \( -name '*.cs' -o -name '*.csproj' \) -newer "$AGENT_ZIP" -print -quit)" ]]; then
  echo "AVISO: código do agente mais novo que $AGENT_ZIP — pacote publicado pode estar desatualizado."
  echo "       Regere com installer/publish-release.ps1 (Windows) e copie pra cá."
fi
# Evitar falha do migrate-vps.sh se o ficheiro tiver CRLF (Windows)
sed -i 's/\r$//' deploy/migrate-vps.sh
bash deploy/migrate-vps.sh
docker compose build
docker compose up -d
docker compose ps
