#!/bin/sh
# Copia o MediaBar para os miniaplicativos do usuário. Não precisa de sudo.
set -e
uuid="mediabar@kloudmb"
aqui="$(cd "$(dirname "$0")" && pwd)"
destino="${XDG_DATA_HOME:-$HOME/.local/share}/cinnamon/applets"
if ! command -v cinnamon >/dev/null; then
    echo "O MediaBar para Linux precisa do ambiente Cinnamon (padrão do Linux Mint)." >&2
    exit 1
fi
mkdir -p "$destino/$uuid"
cp -r "$aqui/$uuid/." "$destino/$uuid/"
echo "Instalado. Clique com o botão direito no painel > Miniaplicativos,"
echo "procure MediaBar e clique em + para adicionar."
echo "Se estava atualizando, reinicie o Cinnamon com Ctrl+Alt+Esc."
