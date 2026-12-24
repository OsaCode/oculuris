#!/bin/bash
# Compile Oculuris sur ce Mac et l'installe dans Applications.
cd "$(dirname "$0")" || exit 1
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
bash fabriquer.sh "$APP" || exit 1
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
