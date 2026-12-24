#!/bin/bash
# Compile Oculuris sur ce Mac et l'installe dans Applications.
cd "$(dirname "$0")" || exit 1
ID=fr.oculuris.app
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
APP="$TMP/Oculuris.app"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
{ sw_vers; xcrun swiftc --version; } > journal.txt 2>&1
if ! xcrun swiftc -O -swift-version 5 -target "$(uname -m)-apple-macos14.0" Sources/*.swift -o "$APP/Contents/MacOS/Oculuris" >> journal.txt 2>&1; then
  echo "La compilation a échoué. Le détail est dans journal.txt, à côté de ce script."; exit 1
fi
cp Info.plist "$APP/Contents/"
# Numéro précis de la version : celui du dépôt, sinon celui que GitHub a inscrit dans l'archive. « + » signale des fichiers modifiés sur place.
if [ -e .git ]; then REV=$(git rev-parse HEAD 2>/dev/null | cut -c1-7); [ -n "$REV" ] && ! git diff --quiet HEAD 2>/dev/null && REV="$REV+"
else REV=$(cut -c1-7 revision 2>/dev/null); fi
echo "$REV" | grep -qE '^[0-9a-f]{7}\+?$' && /usr/libexec/PlistBuddy -c "Add :OculurisRevision string $REV" "$APP/Contents/Info.plist" >> journal.txt 2>&1
cp detecteur.js icone.icns barre.pdf kofi.pdf "$APP/Contents/Resources/"
# Identité stable, pour que macOS retienne l'autorisation d'une version à l'autre.
if ! codesign --force --sign - --identifier $ID -r="designated => identifier \"$ID\"" "$APP" >> journal.txt 2>&1; then
  echo "La signature a échoué : le détail est dans journal.txt."; exit 1
fi
DEST=${OCULURIS_DEST:-/Applications}; [ -w "$DEST" ] || { DEST="$HOME/Applications"; mkdir -p "$DEST"; }

# L'ancienne version n'est écartée qu'une fois la nouvelle prête, et revient en cas d'échec.
NOUVELLE="$DEST/.Oculuris-nouvelle.app"
rm -rf "$NOUVELLE"
if ! ditto "$APP" "$NOUVELLE"; then rm -rf "$NOUVELLE"; echo "Copie impossible dans $DEST."; exit 1; fi
if [ -e "$DEST/Oculuris.app" ] && ! mv "$DEST/Oculuris.app" "$TMP/ancienne.app"; then
  rm -rf "$NOUVELLE"
  echo "macOS refuse de remplacer l'application. Autorise Oculuris (ou le Terminal) dans Réglages Système, Confidentialité et sécurité, Gestion des apps, puis réessaie."; exit 1
fi
if ! mv "$NOUVELLE" "$DEST/Oculuris.app"; then
  [ -e "$TMP/ancienne.app" ] && mv "$TMP/ancienne.app" "$DEST/Oculuris.app"
  rm -rf "$NOUVELLE"
  echo "Remplacement impossible dans $DEST."; exit 1
fi
echo "Installée dans $DEST." | tee -a journal.txt

# Depuis la 0.4.1, Oculuris redémarre lui-même après une mise à jour.
[ -n "$OCULURIS_REDEMARRE_SEUL" ] && exit 0

# Les versions 0.3 et 0.4 comptent sur ce script, qui doit alors survivre à leur fermeture.
# Sans -a, pkill épargne l'application qui l'a lancé.
trap '' HUP PIPE
pkill -a -x Oculuris && sleep 1
# L'application s'appelait « Loupe juridique » : les deux ne doivent pas tourner ensemble.
pkill -x LoupeJuridique && sleep 1
for ANCIENNE in "/Applications/Loupe juridique.app" "$HOME/Applications/Loupe juridique.app"; do
  [ -f "$ANCIENNE/Contents/MacOS/LoupeJuridique" ] && rm -rf "$ANCIENNE"
done
open "$DEST/Oculuris.app"
echo "Autorise « Oculuris » dans Enregistrement de l'écran si macOS le demande, puis accepte de la relancer."
