# Oculuris

Application pour macOS qui repère à l'écran les références à des articles de code et à des arrêts de la Cour de cassation, dans n'importe quelle application, et pose une petite loupe dessus. Un clic ouvre le texte dans un encart.

Elle reconnaît les écritures complètes et abrégées : `article 637 code civil`, `art. 1240 et 1241 C. civ.`, `L. 225-38 ccom`, `700 cpc`, `Civ. 1re, 12 janv. 2022, n° 20-12.345`…

## Installation

Il faut macOS 14 ou plus récent et les outils de développement d'Apple (le script propose de les installer s'ils manquent).

```
bash installer.sh
```

Le script compile l'application sur le Mac et la range dans Applications. Il faut ensuite l'autoriser dans Réglages Système, Enregistrement de l'écran, puis la relancer.

## Utilisation

L'icône dans la barre des menus permet de mettre en pause, de chercher une référence à la main, d'ouvrir les réglages et de quitter. Les réglages portent sur le code supposé quand une mention n'en précise pas, l'apparence de la loupe, la durée de conservation des textes consultés, l'ouverture au démarrage et l'accès PISTE.

## Vie privée

La lecture de l'écran se fait sur le Mac, avec la reconnaissance de texte de macOS. Aucune image n'est enregistrée ni envoyée. Quand on clique sur une loupe, seule la référence part vers la source interrogée. Les textes consultés sont gardés deux semaines par défaut dans `~/Library/Application Support/Oculuris`.

## Sources des textes

| Source | Contenu | Accès |
|---|---|---|
| [louisbrulenaudet](https://huggingface.co/louisbrulenaudet) sur Hugging Face | codes, d'après la base LEGI | libre |
| [antoinejeannot/jurisprudence](https://huggingface.co/datasets/antoinejeannot/jurisprudence) sur Hugging Face | arrêts, d'après Judilibre | libre |
| API Légifrance et Judilibre | textes à jour | compte [PISTE](https://piste.gouv.fr) gratuit |

Aucun de ces textes n'est inclus dans ce dépôt ; ils gardent leurs propres licences.

**Les copies libres ont du retard**, parfois de plus d'un an. L'encart indique la date de la base pour les articles. Vérifiez sur Légifrance ou Judilibre avant de citer un texte.

## Limites connues

- L'accès PISTE n'a pas encore été testé avec de vrais identifiants.
- Les décisions du Conseil d'État et du Conseil constitutionnel, la CEDH et les lois non codifiées ne sont pas prises en charge.
- Les anciennes rédactions d'articles demandent un accès PISTE, et seul le Code civil d'avant octobre 2016 est géré.

## Développement

| Fichier | Rôle |
|---|---|
| `detecteur.js` | repère les références dans un texte ; ajouter une abréviation se fait dans la liste `CODES` |
| `Sources/Ecran.swift` | capture et lecture de l'écran |
| `Sources/Modele.swift` | ordre des lignes, départage des lectures |
| `Sources/Sources.swift` | recherche des textes en ligne |
| `Sources/Reserve.swift` | textes gardés sur le disque |
| `Sources/Fenetres.swift`, `Reglages.swift`, `main.swift` | interface |

Tests du détecteur, avec Node.js :

```
node tests/detecteur.test.js
```

## Code généré par IA

Le code de cette application a été écrit par une IA (Claude, d'Anthropic), à partir des demandes et des essais de l'auteur du projet. Il n'a pas fait l'objet d'une relecture complète par un développeur et peut contenir des erreurs. Il est fourni sans garantie : relisez-le avant de vous y fier, et vérifiez toujours les textes affichés auprès des sources officielles.

## Licence

[PolyForm Noncommercial 1.0.0](LICENSE.md) : utilisation, modification et partage permis pour tout usage non commercial. Le code est public, mais ce n'est pas une licence « open source » au sens de l'OSI, qui n'admet pas cette restriction.
