#!/bin/bash
# Compile Loupe juridique sur ce Mac et l'installe dans Applications.
cd "$(dirname "$0")" || exit 1
ID=fr.loupejuridique.app
if [ "$(sw_vers -productVersion | cut -d. -f1)" -lt 14 ]; then
  echo "Il faut macOS 14 ou plus récent (ici : $(sw_vers -productVersion))."; exit 1
fi
if ! xcode-select -p >/dev/null 2>&1; then
  xcode-select --install
  echo "Il manque les outils de développement d'Apple (gratuits)."
  echo "Clique sur Installer dans la fenêtre qui vient de s'ouvrir, attends la fin, puis relance cette commande."
  exit 1
fi
echo "Compilation (une minute environ)…"
TMP=$(mktemp -d); trap 'rm -rf "$TMP"' EXIT
APP="$TMP/Loupe juridique.app"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
{ sw_vers; xcrun swiftc --version; } > journal.txt 2>&1
if ! xcrun swiftc -O -swift-version 5 -target "$(uname -m)-apple-macos14.0" Sources/*.swift -o "$APP/Contents/MacOS/LoupeJuridique" >> journal.txt 2>&1; then
  echo "La compilation a échoué. Le détail est dans journal.txt, à côté de ce script."; exit 1
fi
cp Info.plist "$APP/Contents/"
cp detecteur.js icone.icns "$APP/Contents/Resources/"
# Identité stable, pour que macOS retienne l'autorisation d'une version à l'autre.
if ! codesign --force --sign - --identifier $ID -r="designated => identifier \"$ID\"" "$APP" >> journal.txt 2>&1; then
  echo "La signature a échoué : le détail est dans journal.txt."; exit 1
fi
DEST=/Applications; [ -w "$DEST" ] || { DEST="$HOME/Applications"; mkdir -p "$DEST"; }
pkill -x LoupeJuridique && sleep 1
rm -rf "$DEST/Loupe juridique.app"
if ! ditto "$APP" "$DEST/Loupe juridique.app"; then echo "Copie impossible dans $DEST."; exit 1; fi
echo "Installée dans $DEST." | tee -a journal.txt
open "$DEST/Loupe juridique.app"
echo "Autorise « Loupe juridique » dans Enregistrement de l'écran, puis accepte de la relancer."
