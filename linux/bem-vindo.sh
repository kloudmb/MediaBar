#!/bin/sh
# Aberto pelo instalador (.deb) na sessão da pessoa: mostra como adicionar o MediaBar ao painel.
uuid="mediabar@kloudmb"

# Uma cópia feita pelo instalar.sh teria prioridade e esconderia esta versão.
antiga="${XDG_DATA_HOME:-$HOME/.local/share}/cinnamon/applets/$uuid"
if [ -e "$antiga" ]; then gio trash "$antiga" || mv "$antiga" "${antiga%/applets/*}/mediabar-antigo-$(date +%s)"; fi

case "$XDG_CURRENT_DESKTOP" in
*Cinnamon*|"") ;; # vazio: sessão antiga que não informa o ambiente
*)
    exec zenity --warning --width=420 --title="MediaBar" --text="O MediaBar foi instalado, mas só funciona no ambiente Cinnamon, o padrão do Linux Mint.

Entre numa sessão do Cinnamon para usar."
    ;;
esac

if gsettings get org.cinnamon enabled-applets | grep -q "$uuid"; then
    exec zenity --info --width=420 --title="MediaBar" --text="MediaBar atualizado!

Ele já está no seu painel. Para carregar a versão nova, aperte Ctrl+Alt+Esc."
fi

zenity --question --width=420 --title="MediaBar" --ok-label="Abrir Applets" --cancel-label="Fechar" --text="MediaBar instalado! Falta colocar no painel:

1. Clique com o botão direito no painel e abra Applets (ou use o botão abaixo).
2. Procure MediaBar na lista.
3. Selecione e clique em + para adicionar.

Depois, abra o Spotify e toque uma música." && exec cinnamon-settings applets
