#!/bin/bash
# Refait les images Mac du menu « Illustrations » : bash images/encarts/captures.sh
# À relancer quand la mise en page d'un encart change. Il faut avoir installé toutes les sources locales.
cd "$(dirname "$0")/../.." || exit 1
T=$(mktemp -d) || exit 1
trap 'rm -rf "$T"' EXIT
# Dossier personnel d'emprunt : ni les réglages ni les textes consultés de l'utilisateur n'apparaissent. Sur APFS, la copie des bases ne prend pas de place.
D="$T/maison/Library/Application Support/Oculuris"
mkdir -p "$D" "$T/src"
for B in "$HOME/Library/Application Support/Oculuris"/*/; do
  [ "$(basename "$B")" = "Références" ] || cp -cR "${B%/}" "$D/" || exit 1
done
cp Sources/*.swift "$T/src/"; rm "$T/src/main.swift"
# Le Trousseau n'est pas lu.
sed -i '' -E 's/^( *static func lire\(_ nom: String\) -> String \{)/\1 return ""; /' "$T/src/Sources.swift"
grep -q 'lire(_ nom: String) -> String { return ""' "$T/src/Sources.swift" || { echo "La lecture du Trousseau a changé de forme."; exit 1; }
cp images/encarts/captures.swift "$T/src/main.swift"
xcrun swiftc -O -swift-version 5 "$T"/src/*.swift -o "$T/captures" 2> "$T/erreurs" || { grep error "$T/erreurs"; exit 1; }
mkdir "$T/vide"
CFFIXED_USER_HOME="$T/maison" "$T/captures" images/encarts/mac &
CFFIXED_USER_HOME="$T/vide" "$T/captures" images/encarts/mac vide
wait
