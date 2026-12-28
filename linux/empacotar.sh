#!/bin/sh
# Gera dist/MediaBar-Linux.deb.
set -e
cd "$(dirname "$0")"
uuid="mediabar@kloudmb"
versao=$(sed -n 's/.*"version": "\(.*\)".*/\1/p' "$uuid/metadata.json")
raiz=$(mktemp -d)
trap 'rm -rf "$raiz"' EXIT
chmod 755 "$raiz"
umask 022

mkdir -p "$raiz/DEBIAN" "$raiz/usr/share/cinnamon/applets" "$raiz/usr/share/doc/mediabar"
cp -r "$uuid" "$raiz/usr/share/cinnamon/applets/"
install -Dm755 bem-vindo.sh "$raiz/usr/share/mediabar/bem-vindo.sh"
install -m755 postinst "$raiz/DEBIAN/postinst"
install -m644 LEIA-ME.txt "$raiz/usr/share/doc/mediabar/LEIA-ME.txt"
install -m644 ../LICENSE "$raiz/usr/share/doc/mediabar/copyright"
chmod -R u=rwX,go=rX "$raiz/usr"
cat > "$raiz/DEBIAN/control" <<FIM
Package: mediabar
Version: $versao
Architecture: all
Installed-Size: $(du -sk "$raiz/usr" | cut -f1)
Maintainer: kloudmb <349316971+kloudmb@users.noreply.github.com>
Depends: cinnamon, zenity, libglib2.0-bin
Section: sound
Priority: optional
Homepage: https://github.com/kloudmb/MediaBar
Description: Controle para Spotify e volume por aplicativo no painel do Cinnamon
 Depois de instalar, clique com o botão direito no painel, abra
 Applets, procure MediaBar e clique em + para adicionar.
FIM
mkdir -p ../dist
# xz: o zstd, padrão no Ubuntu, não abre em versões mais antigas do Debian e do LMDE.
dpkg-deb -Zxz --root-owner-group --build "$raiz" ../dist/MediaBar-Linux.deb
