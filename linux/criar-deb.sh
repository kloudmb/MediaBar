#!/bin/sh
# Monta dist/mediabar_<versão>_all.deb. Precisa só do dpkg-deb.
set -e
uuid="mediabar@kloudmb"
aqui="$(cd "$(dirname "$0")" && pwd)"
versao="$(sed -n 's/.*"version": *"\([^"]*\)".*/\1/p' "$aqui/$uuid/metadata.json")"
[ -n "$versao" ] || { echo "Versão não encontrada no metadata.json." >&2; exit 1; }
saida="$aqui/../dist"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
raiz="$tmp/raiz"
applets="$raiz/usr/share/cinnamon/applets"
doc="$raiz/usr/share/doc/mediabar"
mkdir -p "$raiz/DEBIAN" "$applets" "$doc" "$saida"
cp -r "$aqui/$uuid" "$applets/"
cp "$aqui/../LICENSE" "$doc/copyright"
cat > "$raiz/DEBIAN/control" <<FIM
Package: mediabar
Version: $versao
Section: x11
Priority: optional
Architecture: all
Depends: cinnamon
Maintainer: kloudmb <kloudmb@users.noreply.github.com>
Homepage: https://github.com/kloudmb/MediaBar
Description: Controle para Spotify e volume por aplicativo no Cinnamon
 Miniaplicativo do painel do Cinnamon, com capa, controles do Spotify
 e mixer de volume por aplicativo.
 .
 Depois de instalar, clique com o botão direito no painel, abra
 Miniaplicativos, procure MediaBar e clique em +.
FIM
find "$raiz" -type d -exec chmod 755 {} +
find "$raiz" -type f -exec chmod 644 {} +
dpkg-deb --root-owner-group -Zxz --build "$raiz" "$saida/mediabar_${versao}_all.deb"
