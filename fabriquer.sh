#!/bin/bash
# Fabrique l'application : bash fabriquer.sh /chemin/Oculuris.app [arm64 x86_64]
# Sans architecture, celle de ce Mac. Appelé par installer.sh, et par GitHub pour le .dmg.
cd "$(dirname "$0")" || exit 1
ID=fr.oculuris.app
APP=$1; shift
[ -n "$APP" ] || { echo "Il manque l'emplacement de l'application."; exit 1; }
[ $# -gt 0 ] || set -- "$(uname -m)"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
{ sw_vers; xcrun swiftc --version; } > journal.txt 2>&1
MORCEAUX=()
for ARCHI in "$@"; do
  if ! xcrun swiftc -O -swift-version 5 -target "$ARCHI-apple-macos14.0" Sources/*.swift -o "$APP/Contents/MacOS/Oculuris-$ARCHI" >> journal.txt 2>&1; then
    echo "La compilation a échoué. Le détail est dans journal.txt, à côté de ce script."; exit 1
  fi
  MORCEAUX+=("$APP/Contents/MacOS/Oculuris-$ARCHI")
done
if [ $# -eq 1 ]; then mv "${MORCEAUX[0]}" "$APP/Contents/MacOS/Oculuris"
else xcrun lipo -create "${MORCEAUX[@]}" -output "$APP/Contents/MacOS/Oculuris" >> journal.txt 2>&1 && rm "${MORCEAUX[@]}" || { echo "L'assemblage a échoué : le détail est dans journal.txt."; exit 1; }; fi
cp Info.plist "$APP/Contents/"
# Numéro précis de la version : celui du dépôt, sinon celui que GitHub a inscrit dans l'archive. « + » signale des fichiers modifiés sur place.
if [ -e .git ]; then REV=$(git rev-parse HEAD 2>/dev/null | cut -c1-7); [ -n "$REV" ] && ! git diff --quiet HEAD 2>/dev/null && REV="$REV+"
else REV=$(cut -c1-7 revision 2>/dev/null); fi
echo "$REV" | grep -qE '^[0-9a-f]{7}\+?$' && /usr/libexec/PlistBuddy -c "Add :OculurisRevision string $REV" "$APP/Contents/Info.plist" >> journal.txt 2>&1
cp detecteur.js icone.icns barre.pdf kofi.pdf "$APP/Contents/Resources/"
# droits.plist autorise la compilation du JavaScript : sans elle, le détecteur est environ dix fois plus lent.
# Identité stable, pour que macOS retienne l'autorisation d'une version à l'autre.
if ! codesign --force --sign - --identifier $ID --entitlements droits.plist -r="designated => identifier \"$ID\"" "$APP" >> journal.txt 2>&1; then
  echo "La signature a échoué : le détail est dans journal.txt."; exit 1
fi
