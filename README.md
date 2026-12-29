<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="logos/logo-clair.svg">
    <img src="logos/logo.svg" alt="Oculuris" width="420">
  </picture>
</p>

# Oculuris

Application pour macOS et Windows qui repère à l'écran les références à des articles de code ou de loi, à des arrêts de la Cour de cassation, et à des décisions du Conseil constitutionnel et des juridictions administratives, à la Convention européenne des droits de l'homme, aux traités, règlements et directives de l'Union européenne, dans n'importe quelle application, et pose une petite loupe dessus. Un clic ouvre le texte dans un encart.

Elle reconnaît les écritures complètes et abrégées : `article 637 code civil`, `art. 1240 et 1241 C. civ.`, `L. 225-38 ccom`, `700 cpc`, `art. 37 de la loi n° 91-647`, `Civ. 1re, 12 janv. 2022, n° 20-12.345`, `CE, ass., 20 oct. 1989, Nicolo`, `Cons. const., n° 71-44 DC`…

**Une philosophie local-first.** Oculuris vise à vous permettre de vous passer d'internet le plus possible, pour ne pas exposer votre activité en ligne : les textes officiels sont gardés et cherchés sur votre ordinateur. En contrepartie, ils y occupent quelques Go ([place nécessaire](#place-nécessaire)).

<details>
<summary><b>Illustrations</b></summary>

Les encarts, d'après la référence lue à l'écran. Cliquez sur une image pour l'agrandir.

<table>
<tr><th>Mac</th><th>Windows</th></tr>
<tr><th colspan="2">Article de code : <code>art. 1240 C. civ.</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/article.png" width="420" alt="Article de code, sur Mac"></td>
<td><img src="images/encarts/windows/article.png" width="420" alt="Article de code, sur Windows"></td>
</tr>
<tr><th colspan="2">Version antérieure d'un article : <code>art. L. 1132-1 C. trav.</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/version.png" width="420" alt="Version antérieure d'un article, sur Mac"></td>
<td><img src="images/encarts/windows/version.png" width="420" alt="Version antérieure d'un article, sur Windows"></td>
</tr>
<tr><th colspan="2">Comparaison de deux versions : <code>art. 37 de la loi n° 91-647</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/versions.png" width="420" alt="Comparaison de deux versions, sur Mac"></td>
<td><img src="images/encarts/windows/versions.png" width="420" alt="Comparaison de deux versions, sur Windows"></td>
</tr>
<tr><th colspan="2">Comparaison avec l'ancien article : <code>art. 1240 C. civ.</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/correspondance.png" width="420" alt="Comparaison avec l'ancien article, sur Mac"></td>
<td><img src="images/encarts/windows/correspondance.png" width="420" alt="Comparaison avec l'ancien article, sur Windows"></td>
</tr>
<tr><th colspan="2">Plage d'articles : <code>art. 1103 à 1105 C. civ.</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/plage.png" width="420" alt="Plage d'articles, sur Mac"></td>
<td><img src="images/encarts/windows/plage.png" width="420" alt="Plage d'articles, sur Windows"></td>
</tr>
<tr><th colspan="2">Partie du code où se trouve l'article : <code>art. 1240 C. civ.</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/partie.png" width="420" alt="Partie du code où se trouve l'article, sur Mac"></td>
<td><img src="images/encarts/windows/partie.png" width="420" alt="Partie du code où se trouve l'article, sur Windows"></td>
</tr>
<tr><th colspan="2">Article d'une loi : <code>art. 37 de la loi n° 91-647</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/loi.png" width="420" alt="Article d'une loi, sur Mac"></td>
<td><img src="images/encarts/windows/loi.png" width="420" alt="Article d'une loi, sur Windows"></td>
</tr>
<tr><th colspan="2">Article d'une convention : <code>art. 8 CEDH</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/convention.png" width="420" alt="Article d'une convention, sur Mac"></td>
<td><img src="images/encarts/windows/convention.png" width="420" alt="Article d'une convention, sur Windows"></td>
</tr>
<tr><th colspan="2">Code non précisé : <code>article 1240</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/question.png" width="420" alt="Code non précisé, sur Mac"></td>
<td><img src="images/encarts/windows/question.png" width="420" alt="Code non précisé, sur Windows"></td>
</tr>
<tr><th colspan="2">Arrêt de la Cour de cassation : <code>Ass. plén., 6 oct. 2006, n° 05-13.255</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/cassation.png" width="420" alt="Arrêt de la Cour de cassation, sur Mac"></td>
<td><img src="images/encarts/windows/cassation.png" width="420" alt="Arrêt de la Cour de cassation, sur Windows"></td>
</tr>
<tr><th colspan="2">Décision du Conseil d'État : <code>CE, ass., 20 oct. 1989, Nicolo, n° 108243</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/etat.png" width="420" alt="Décision du Conseil d'État, sur Mac"></td>
<td><img src="images/encarts/windows/etat.png" width="420" alt="Décision du Conseil d'État, sur Windows"></td>
</tr>
<tr><th colspan="2">Décision du Conseil constitutionnel : <code>Cons. const., n° 71-44 DC</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/constit.png" width="420" alt="Décision du Conseil constitutionnel, sur Mac"></td>
<td><img src="images/encarts/windows/constit.png" width="420" alt="Décision du Conseil constitutionnel, sur Windows"></td>
</tr>
<tr><th colspan="2">Plusieurs arrêts possibles : <code>Civ. 1re, 12 janv. 2022</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/choix.png" width="420" alt="Plusieurs arrêts possibles, sur Mac"></td>
<td><img src="images/encarts/windows/choix.png" width="420" alt="Plusieurs arrêts possibles, sur Windows"></td>
</tr>
<tr><th colspan="2">Article absent de la source installée : <code>art. 9999 C. civ.</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/introuvable.png" width="420" alt="Article absent de la source installée, sur Mac"></td>
<td><img src="images/encarts/windows/introuvable.png" width="420" alt="Article absent de la source installée, sur Windows"></td>
</tr>
<tr><th colspan="2">Source non installée : <code>art. 1240 C. civ.</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/absente.png" width="420" alt="Source non installée, sur Mac"></td>
<td><img src="images/encarts/windows/absente.png" width="420" alt="Source non installée, sur Windows"></td>
</tr>
<tr><th colspan="2">Arrêt de la CJUE : <code>CJUE, 13 mai 2014, Google Spain, C-131/12</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/cjue.png" width="420" alt="Arrêt de la CJUE, sur Mac"></td>
<td><img src="images/encarts/windows/cjue.png" width="420" alt="Arrêt de la CJUE, sur Windows"></td>
</tr>
<tr><th colspan="2">Arrêt de la CourEDH : <code>CEDH, 9 oct. 1979, Airey c. Irlande, n° 6289/73</code></th></tr>
<tr valign="top">
<td><img src="images/encarts/mac/cedh.png" width="420" alt="Arrêt de la CourEDH, sur Mac"></td>
<td><img src="images/encarts/windows/cedh.png" width="420" alt="Arrêt de la CourEDH, sur Windows"></td>
</tr>
</table>

</details>

## Installation

Cliquez sur votre système pour afficher les étapes.

<details>
<summary><b>macOS</b></summary>

Comptez quelques minutes. **Avant de commencer**, vérifiez votre version de macOS : menu Pomme (en haut à gauche de l'écran), puis **À propos de ce Mac**. Il faut macOS 14 (Sonoma) ou plus récent.

### 1. Télécharger Oculuris

1. Ouvrez la [page de la dernière version](https://github.com/OsaCode/oculuris/releases/latest).
2. En bas de la page, sous **Assets**, cliquez sur **Oculuris.dmg**. Il est joint à partir de la version 1.1.1 ; juste après une publication, il peut manquer quelques minutes.

### 2. Glisser Oculuris dans Applications

1. Double-cliquez sur **Oculuris.dmg** dans vos téléchargements. Une fenêtre s'ouvre.
2. Faites glisser l'icône d'Oculuris sur le dossier **Applications**.
3. Fermez la fenêtre, puis éjectez « Oculuris » dans la barre latérale du Finder.

### 3. Ouvrir Oculuris la première fois

macOS bloque les applications qu'Apple n'a pas contrôlées, ce qui demande un abonnement payant que ce projet n'a pas. Le code est public : vous pouvez le lire, ou [fabriquer l'application vous-même](#avec-le-terminal).

1. Ouvrez **Oculuris** depuis le dossier Applications. macOS affiche « Élément “Oculuris” non ouvert » : cliquez sur **Terminé**, et non sur **Placer dans la corbeille**.
2. Ouvrez **Réglages Système**, puis **Confidentialité et sécurité**, et descendez jusqu'à **Sécurité**.
3. À côté du message sur Oculuris, cliquez sur **Ouvrir quand même**, puis confirmez avec votre mot de passe.

<img src="images/ouvrir-quand-meme.png" width="571" alt="Réglages Système, Confidentialité et sécurité, rubrique Sécurité : le bouton « Ouvrir quand même » est à droite du message « Oculuris a été bloqué pour protéger votre Mac »">

Cette étape n'est à faire qu'une fois.

### 4. Autoriser la lecture de l'écran

Oculuris doit voir l'écran pour y repérer les références. Aucune image n'est enregistrée ni envoyée (voir [Vie privée](#vie-privée)).

1. Ouvrez **Réglages Système**, puis **Confidentialité et sécurité**, puis **Enregistrement de l'écran** (le nom varie un peu selon la version de macOS).
2. Activez **Oculuris** dans la liste.
3. Si macOS propose de quitter et rouvrir l'application, acceptez. Sinon, quittez Oculuris (clic droit sur son icône dans la barre du haut), puis rouvrez-la depuis le dossier Applications.

macOS peut redemander cette autorisation de temps en temps : c'est normal.

### 5. Vérifier que tout marche

Affichez un texte contenant `article 1240 du Code civil`, par exemple cette page. Une petite loupe apparaît au bout de la mention après une ou deux secondes. Cliquez dessus : le texte de l'article s'ouvre.

Vous pouvez maintenant supprimer le fichier téléchargé.

### En cas de problème

| Ce que vous voyez | Que faire |
|---|---|
| « Ouvrir quand même » n'apparaît pas | Essayez d'abord d'ouvrir Oculuris : le bouton n'est proposé que pendant une heure environ après un essai. |
| « Glisse d'abord Oculuris dans Applications » | L'application est ouverte depuis le fichier téléchargé. Quittez-la et faites l'étape 2. |
| « macOS refuse de remplacer l'application » | Dans Réglages Système, Confidentialité et sécurité, Gestion des apps, activez Oculuris, puis réessayez. |
| Aucune loupe n'apparaît | Faites un clic droit sur l'icône d'Oculuris en haut de l'écran : la première ligne du menu indique s'il manque l'autorisation ou si l'application est en pause. |

### Mettre à jour

À partir de la version 0.3, Oculuris vérifie une fois par jour s'il existe une nouvelle version. Si c'est le cas, faites un clic droit sur son icône en haut de l'écran, puis cliquez sur **Mettre à jour vers la version…** : elle se télécharge, puis Oculuris redémarre. Rien ne s'installe sans votre accord, et vos réglages sont conservés.

La vérification quotidienne se désactive dans les réglages. Jusqu'à la version 1.1.0, la mise à jour fabrique l'application sur votre Mac et demande les outils d'Apple.

Vous pouvez aussi télécharger le nouveau `.dmg` et remplacer l'application dans le dossier Applications.

### Désinstaller

1. Dans les réglages d'Oculuris, cliquez sur **Ouvrir le dossier** et supprimez les fichiers qui s'y trouvent.
2. Faites un clic droit sur l'icône d'Oculuris en haut de l'écran, puis cliquez sur **Quitter Oculuris**.
3. Dans le dossier Applications, mettez Oculuris à la corbeille.

### Avec le Terminal

L'application est alors fabriquée sur votre Mac, sans l'avertissement de l'étape 3. Il faut les outils de développement d'Apple, gratuits, qui occupent quelques Go ; leur installation est proposée s'ils manquent.

```
git clone https://github.com/OsaCode/oculuris.git
bash oculuris/installer.sh
```

Si la compilation échoue, [signalez-le ici](https://github.com/OsaCode/oculuris/issues) en joignant le fichier `journal.txt`, créé à côté de `installer.sh`.

</details>

<details>
<summary><b>Windows</b></summary>

Il faut Windows 10 (version 2004 ou plus récente) ou Windows 11, sur un PC 64 bits classique (Intel ou AMD).

1. Ouvrez la [page de la dernière version](https://github.com/OsaCode/oculuris/releases/latest) et cliquez sur **Oculuris.exe**, sous **Assets**. Il est joint à partir de la version 1.2.3.
2. Ouvrez le fichier téléchargé. Oculuris n'étant pas signé par un éditeur payant, Windows peut afficher « Windows a protégé votre ordinateur » : cliquez sur **Informations complémentaires**, puis sur **Exécuter quand même**.
3. Oculuris propose de s'installer sur ce PC : cliquez sur **Installer**. Il se copie dans votre dossier personnel, sans droits d'administrateur, s'ajoute au menu Démarrer et s'ouvrira au démarrage de Windows (décochable dans les réglages).

Son icône apparaît dans la zone de notification, en bas à droite (parfois derrière la flèche **^**). Un clic sur l'icône ouvre la recherche d'une référence ; un clic droit donne le menu, les réglages et **Quitter**. Tout le reste fonctionne comme sur Mac : loupes, encarts, copie, sources locales, mises à jour.

La lecture de l'écran passe par la reconnaissance de texte intégrée à Windows, en français : si elle manque, Windows l'installe avec le module de langue française (**Paramètres**, **Heure et langue**, **Langue et région**). Les identifiants PISTE sont gardés dans le gestionnaire d'identifiants de Windows.

Pour désinstaller : **Paramètres**, **Applications**, **Applications installées**, puis **Oculuris** et **Désinstaller**. Oculuris demande s'il faut aussi effacer les textes téléchargés.

</details>

> ⚠️ **Acceptez les textes officiels.** À la première ouverture, Oculuris propose de télécharger les codes, les lois, les arrêts publiés et les arrêts européens : répondez **Télécharger (recommandé)**. Les textes s'ouvrent ensuite aussitôt, même hors connexion, avec leurs versions antérieures. Sans eux, chaque texte demande un clic sur **Chercher sur internet**. Le téléchargement pèse environ 2,9 Go et se fait en arrière-plan ; s'il est interrompu, il reprend à l'ouverture suivante. Vous avez répondu « Plus tard » ? Faites un clic droit sur l'icône d'Oculuris (barre des menus sur Mac, zone de notification sur Windows), puis **Télécharger les textes officiels…**. Le détail est dans [Place nécessaire](#place-nécessaire) et [Sources locales](#sources-locales-recommandées).

## Place nécessaire

Sans source locale, Oculuris prend moins de 10 Mo, plus les textes consultés, gardés deux semaines. Chaque source installée ajoute :

| Source locale | Place sur le Mac | À télécharger |
|---|---|---|
| Conseil constitutionnel | 26,9 Mo | 13 Mo |
| Constitution de 1958 | 106 ko | moins de 1 Mo |
| Convention européenne des droits de l'homme | 102 ko | 1 Mo (estimation) |
| Traités et Charte de l'Union | 688 ko | 2 Mo (estimation) |
| Règlements et directives de l'Union | 8,8 Mo | 30 Mo (estimation) |
| Arrêts de la CJUE, liste | 16,1 Mo | 16 Mo |
| Arrêts de la CJUE, tous les textes | 340 Mo (Windows : 520 Mo) | 1,2 Go (estimation) |
| Arrêts de la CourEDH, liste | 5,4 Mo | 1 Mo |
| Arrêts de la CourEDH, tous les textes | 165 Mo (Windows : 250 Mo) | 220 Mo (estimation) |
| Codes, lois et anciens numéros | 1,01 Go | 1,2 Go |
| Cour de cassation, arrêts publiés | 606,2 Mo | 250 Mo |
| *Cour de cassation, arrêts inédits* | 1,4 Go | 660 Mo |
| *Jurisprudence administrative* : Conseil d'État, Tribunal des conflits et cours administratives d'appel | 2,65 Go (681,6 Mo sans les cours d'appel) | 1,2 Go |
| **Sources cochées par défaut** (hors italique) | **2,2 Go** (Windows : 2,5 Go) | **2,9 Go** |
| **Toutes les sources** | **6,2 Go** (Windows : 6,5 Go) | **4,8 Go** |

Tailles relevées en décembre 2026, sauf mention contraire. L'onglet **Textes et sources** des réglages affiche la taille réelle. Prévoyez 5 Go libres pendant leur installation, car l'archive et la base coexistent un moment.

## Utilisation

Cliquez sur une loupe pour ouvrir l'encart, et n'importe où ailleurs pour le fermer. **Restez appuyé** une demi-seconde pour copier directement, sans ouvrir l'encart : la loupe devient une coche pendant deux secondes. Le bouton **Copier** copie l'article suivi de sa référence, ou le résumé de l'arrêt suivi de la sienne, par exemple « (Cass. com., 8 mars 2017, n° 15-22.987) ». L'onglet **Copiage** des réglages change cette présentation : référence abrégée ou en entier, au début ou à la fin, en gras, avec un lien, en citation ou en encadré Notion, avec des réglages séparés pour les dispositions et la jurisprudence. Pour copier un autre passage, sélectionnez-le et faites Cmd + C.

**Un clic sur l'icône** de la barre des menus ouvre une barre de recherche : tapez « 1240 cciv » ou « art. 8 CEDH », puis Entrée. Un clic ailleurs, ou Échap, la referme. **Un clic droit** (ou Ctrl et clic) donne les options : mettre en pause, ouvrir les réglages, quitter.

**Plusieurs encarts à la fois.** Un encart s'ouvre à la taille de son texte, jusqu'à 40 % de la largeur de l'écran et 30 % de sa hauteur (réglables dans l'onglet **Apparence**) ; au-delà, le texte défile. Étirez-le par ses bords ou ses coins pour l'agrandir. Saisissez un encart par le haut pour le déplacer : il reste alors au premier plan, et le prochain clic sur une loupe en ouvre un nouveau. L'épingle, en haut à droite, le garde sans le déplacer. Elle devient ensuite une croix, pour le fermer.

**Suivre un renvoi.** Les articles et arrêts cités dans le texte d'un encart sont soulignés. Un clic ouvre le leur à côté, et l'encart de départ reste épinglé. Un « article 1231-1 » cité dans le Code civil est bien celui du Code civil, et l'article 1147 cité par un arrêt de 2012 s'ouvre dans sa rédaction d'avant la réforme de 2016.

**Plusieurs articles à la fois.** « Articles 1833 à 1844 du code civil » n'a qu'une loupe, qui ouvre tous les articles de la plage dans un même encart. Les numéros en haut mènent à chaque article ; un clic sur son titre l'ouvre seul, à côté. « 1101 et suivants » montre les cinq premiers, puis la suite à la demande. Il faut que le texte soit installé sur votre Mac.

**Comparer deux versions.** Pour un article qui a changé, l'icône aux deux colonnes affiche la version précédente à gauche et la version ouverte à droite, ou l'ancien article s'il a changé de numéro : en rouge ce qui a été supprimé, en vert ce qui a été ajouté. Les flèches font défiler les versions de gauche ; pour changer celle de droite, choisissez-la avec les flèches avant de comparer. Les autres icônes ouvrent la source en ligne (la planète ; une recherche Google si l'arrêt est introuvable) et copient le texte (les deux carrés).

**Titres du code.** Quand plusieurs articles sont affichés, les titres, chapitres et sections apparaissent là où ils commencent. Il faut avoir téléchargé « Codes et lois ».

**Énergie.** Oculuris ne relit que la partie de l'écran qui a changé, et regarde moins souvent quand vous ne touchez à rien. La case **Économiser l'énergie**, dans l'onglet Général, espace encore les lectures ; elle s'active d'elle-même avec le mode économie d'énergie de macOS.

**Remonter dans le code.** La pyramide, en haut de l'encart d'un article, ouvre la plus petite partie du code où il se trouve, avec tous ses articles ; un nouveau clic ouvre la partie au-dessus, et ainsi de suite jusqu'au livre, puis ramène à l'article. La souris posée dessus affiche le titre de la partie. Un clic droit montre tout le plan. Il faut avoir téléchargé « Codes et lois ».

**Anciens numéros.** Quand un article a changé de numéro, une horloge apparaît en haut de l'encart : le 1240 du Code civil est l'ancien 1382. Un clic ouvre l'ancien article à côté ; s'il y en a plusieurs, un menu les propose. Si le numéro a changé de règle, le menu donne les deux : pour le 1382, « Ancien article 1353 » (la règle affichée) et « Nouvel article 1240 » (la règle que le numéro portait avant). La comparaison s'ouvre directement avec l'ancien article, et ne propose que ceux qui portent la même règle ; un menu permet d'en choisir plusieurs, ou de revenir aux versions du même numéro. Il faut la source « Anciens numéros », dans les réglages, onglet Textes et sources ; si les codes sont déjà installés, l'ajouter les retélécharge une fois (1,2 Go).

Les réglages ont cinq onglets : **Général** (ouverture au démarrage, autorisation, mises à jour), **Apparence** (loupe et encart), **Détection** (vos abréviations), **Textes et sources** (article cité sans code, sources locales, durée de conservation, accès PISTE) et **Copiage**.

### Vos propres abréviations

Dans l'onglet **Détection**, ajoutez vos façons d'écrire : « C° » pour la Constitution, « loi 85 » pour la loi n° 85-677, « arrêt Bérézina » pour un arrêt précis. Oculuris indique aussitôt ce qu'il a compris. Les points, les espaces et les accents n'ont pas d'importance. **Exporter** et **Importer** permettent de partager une liste.

L'onglet **Copiage** fait l'inverse : cochez **Personnaliser**, puis choisissez par quoi remplacer chaque élément d'une référence copiée (« Code civil », « chambre commerciale », « n° »…). Pour une formation, ce que vous écrivez remplace tout ce qui précède la date : « Ass. plén. » s'affiche sans « Cass. ».

## Vie privée

La lecture de l'écran se fait sur le Mac, avec la reconnaissance de texte de macOS. Aucune image n'est enregistrée ni envoyée. Quand on clique sur une loupe, le texte est lu dans les sources locales. Rien n'est cherché en ligne sans un clic sur **Chercher sur internet** ; seule la référence part alors vers la source interrogée. Oculuris interroge aussi GitHub une fois par jour pour savoir s'il existe une nouvelle version, et les sites officiels d'où viennent les textes si des sources locales sont installées. Les textes consultés sont gardés deux semaines par défaut dans `~/Library/Application Support/Oculuris`.

### Arrêts sans numéro de pourvoi

Pour une mention comme « Com., 8 mars 2017 », Oculuris compare les arrêts rendus ce jour-là par cette chambre avec le texte qui entoure la mention. Si l'un d'eux se détache nettement, il s'ouvre avec les mots qui l'ont désigné ; sinon, une liste s'affiche, les plus proches en premier. Vérifiez toujours le résumé : c'est une déduction. Les décisions administratives et constitutionnelles citées sans numéro suivent la même règle. Si cette chambre n'a rien rendu ce jour-là, Oculuris cherche dans les autres formations et signale que l'arrêt vient d'une autre chambre. La base installée sur votre Mac passe toujours avant internet.

Le nom de l'affaire peut être écrit avant la date, et le rang de la chambre avant « cass. » : « 3ème cass. ERDF 28 janvier 2015 ».

Sans chambre, il faut écrire « arrêt » devant la date : « l'arrêt du 6 octobre 2006 ». Une trentaine de grands arrêts sont aussi reconnus par leur nom, à la même condition : « l'arrêt Perruche ». Pour en ajouter, complétez la liste `NOMS` de `detecteur.js`.

Les bases officielles ne contiennent presque rien d'avant 1960. Pour quelques grands arrêts plus anciens (Caquelard, Canal de Craponne, Jand'heur, Mercier), Oculuris affiche l'attendu de principe, avec un lien vers la source. La liste est dans `Sources/Anciens.swift`.

L'arrêt que vous choisissez est retenu pour cette date et cette chambre. **Copier la référence** donne la référence complète, numéro compris, à coller dans vos notes. La comparaison se fait sur le Mac : seules la date et la chambre sont envoyées.

### Arrêts européens

Oculuris reconnaît les arrêts de la Cour de justice de l'Union (CJCE, puis CJUE), de son Tribunal et de la Cour européenne des droits de l'homme : « CJUE, 26 mars 2015, C More Entertainment, C-279/13 », « CJCE, 31 janv. 1984, Luisi et Carbone, aff. 286/82 », « CEDH, 10 nov. 2015, Couderc c. France, n° 40454/07 ». Une cinquantaine de grands arrêts se reconnaissent aussi à leur nom : « l'arrêt Costa c. ENEL ».

La liste des arrêts, installée sur votre ordinateur, retrouve l'arrêt par son numéro, vérifié avec la date. Sans numéro, le nom et la date suffisent souvent ; sinon, l'encart propose les arrêts du jour. Les textes en français sont téléchargés aussi, sauf si vous décochez **Tous les textes** dans les réglages. S'il en manque un, un clic sur **Chercher sur internet** le demande au site officiel de la cour, puis il est gardé.

Plus de la moitié des arrêts de la Cour européenne des droits de l'homme n'ont pas de texte français officiel : l'encart le dit et donne le lien. C'est aussi le cas d'environ 1 460 arrêts du Tribunal de l'Union, surtout des années 2010. Les ordonnances, les décisions d'irrecevabilité et les conclusions des avocats généraux ne sont pas prises en charge.

### Codes

Oculuris connaît 69 codes, du Code civil au Code des impositions sur les biens et services. Chacun se reconnaît en toutes lettres, collé (« cpénal »), par son sigle (« CGI », « C.G.I. ») ou par les abréviations des éditeurs juridiques ([Ref-Lex](https://reflex.sne.fr/abreviations-codes-officiels)) : « C. pr. exéc. », « C. voirie routière », « CJF »… « CPCE » désigne le Code des postes si le numéro n'a que deux chiffres (L. 34-5), sinon celui des procédures civiles d'exécution.

### Lois, ordonnances et décrets

Oculuris reconnaît « article 37 de la loi n° 91-647 du 10 juillet 1991 », « L. n° 89-462, art. 15 », « art. 42 L. 10 juillet 1965 », « art. 49 de la Constitution » et une soixantaine de surnoms, comme « loi Badinter », « LCEN », « loi Sapin II » ou « loi Climat et résilience ». Ces textes demandent la source locale « Lois ». La Constitution, elle, a sa propre source, très légère. Avec une date sans numéro, une liste s'affiche si plusieurs textes portent cette date. Pour ajouter un surnom, complétez la liste `SURNOMS` de `detecteur.js`.

Il reconnaît aussi « art. 6 § 1 CEDH », « art. 1er du Protocole n° 1 », « art. 101 TFUE », « art. 47 de la Charte », « art. 4 DDHC » et « al. 8 du Préambule de 1946 ». La Déclaration de 1789 et le Préambule de 1946 sont livrés avec l'application ; les autres textes viennent de l'Office des publications de l'Union européenne, de la Cour européenne des droits de l'homme et, pour la Constitution, du Conseil constitutionnel.

Pour les règlements et directives, écrivez le numéro ou le nom courant : « art. 17 RGPD », « art. 7 du règlement (UE) n° 1215/2012 », « art. 5 Bruxelles I bis », « art. 6 bis de la directive 2011/83/UE ». Oculuris affiche la dernière version consolidée applicable et sa date. Un acte absent du Mac se télécharge depuis l'encart, d'un clic sur **Chercher sur internet**, puis il est gardé, ou seulement jusqu'à la fermeture d'Oculuris si aucune source de l'Union n'est installée. La liste des actes installés d'office est `ACTES`, dans `detecteur.js`.

Pour un article cité sans code ni loi, Oculuris **demande la source au clic** : la loupe s'affiche, et l'encart demande d'où vient l'article (« code civil », « cciv », « loi n° 85-677 »…). Les réglages permettent aussi d'ignorer ces articles, ou de les rattacher toujours au même code.

## Sources locales (recommandées)

Dans les réglages, onglet **Textes et sources**, cochez les textes à garder sur votre Mac, puis cliquez sur **Télécharger et mettre à jour**. Les textes français viennent des bases publiées par la DILA, l'administration qui édite Légifrance ; les textes de l'Union, de son Office des publications ; la Convention européenne des droits de l'homme, de Fedlex, le recueil officiel suisse, complété par le site de la Cour pour les Protocoles n° 1, 4, 12 et 16.

| Source | Contenu |
|---|---|
| Conseil constitutionnel | toutes les décisions depuis 1958 |
| Sources constitutionnelles | Constitution de 1958, en vigueur ; la Déclaration de 1789 et le Préambule de 1946 sont livrés avec Oculuris |
| Normes de la CEDH | Convention européenne des droits de l'homme et ses Protocoles n° 1, 4, 6, 7, 12, 13 et 16 |
| Union européenne : traités et Charte | TUE, TFUE, Charte des droits fondamentaux |
| Union européenne : règlements et directives | 74 actes de l'Union parmi les plus cités (RGPD, Rome I et II, Bruxelles I bis, consommation, travail, concurrence, numérique…), et tous ceux que vous ouvrez |
| Arrêts de la CJUE | liste des arrêts de la Cour de justice et du Tribunal de l'Union depuis 1954, et tous leurs textes français |
| Arrêts de la CourEDH | liste des arrêts de la Cour européenne des droits de l'homme, et tous leurs textes français |
| Codes, lois, anciens numéros | codes ; Constitution, lois, ordonnances et décrets en vigueur ; avec leurs versions antérieures ; correspondances entre anciens et nouveaux articles |
| CE et TC, CAA | Conseil d'État, Tribunal des conflits, cours administratives d'appel |
| Arrêts publiés | Cour de cassation, arrêts publiés au Bulletin |
| Inédits | Cour de cassation, autres arrêts |

La taille de chaque source est indiquée plus haut, dans [Place nécessaire](#place-nécessaire).

Les sources locales apportent :

- des textes à jour, actualisés automatiquement tant qu'Oculuris est ouvert ;
- une consultation immédiate, même hors connexion ;
- toutes les versions antérieures des articles, avec deux flèches pour passer de l'une à l'autre.

**Internet seulement si vous le demandez.** Oculuris ne cherche jamais un texte en ligne de lui-même, même quand sa source n'est pas installée. S'il ne trouve pas un article ou un arrêt, ou s'il propose plusieurs arrêts possibles, l'encart affiche la référence dans un champ que vous pouvez corriger. **Réessayer en local**, ou la touche Entrée, la cherche de nouveau sur votre ordinateur ; **Chercher sur internet** l'envoie aux sites nommés sur le bouton : rien ne part sans ce clic. Le texte autour de la mention reste toujours sur votre ordinateur ; il sert seulement à classer les résultats.

Un téléchargement interrompu reprend où il s'est arrêté. Décocher une source puis cliquer sur le même bouton la retire du Mac.

Les flèches suivent l'article comme Légifrance : une version antérieure peut donc porter sur un tout autre sujet si l'article a été renuméroté. L'ancien article 1240 du Code civil, par exemple, traitait du paiement ; l'équivalent de l'actuel 1240 était l'article 1382.

## Sources des textes

| Source | Contenu | Accès |
|---|---|---|
| Bases [LEGI](https://echanges.dila.gouv.fr/OPENDATA/LEGI/), [CONSTIT](https://echanges.dila.gouv.fr/OPENDATA/CONSTIT/), [JADE](https://echanges.dila.gouv.fr/OPENDATA/JADE/), [CASS](https://echanges.dila.gouv.fr/OPENDATA/CASS/) et [INCA](https://echanges.dila.gouv.fr/OPENDATA/INCA/) de la DILA | textes et décisions, voir ci-dessus | libre, à télécharger depuis les réglages |
| [Office des publications de l'Union européenne](https://op.europa.eu) | traités, actes de l'Union, arrêts de la CJUE et du Tribunal | libre, en citant la source |
| [HUDOC](https://hudoc.echr.coe.int) | arrêts de la CourEDH, © Conseil de l'Europe / Cour européenne des droits de l'homme | libre pour l'information, en citant la source ; chaque ordinateur télécharge les siens |
| [louisbrulenaudet](https://huggingface.co/louisbrulenaudet) sur Hugging Face | codes, d'après la base LEGI | libre, utilisé sans la source locale |
| [antoinejeannot/jurisprudence](https://huggingface.co/datasets/antoinejeannot/jurisprudence) sur Hugging Face | arrêts, d'après Judilibre, jusqu'à mars 2025 | libre, utilisé sans la source locale |
| API Légifrance et Judilibre | textes à jour | compte [PISTE](https://piste.gouv.fr) gratuit |

Aucun de ces textes n'est inclus dans ce dépôt ; ils gardent leurs propres licences.

**Les copies libres ont du retard**, parfois de plus d'un an. À côté du titre d'un article, l'encart indique la date à laquelle le texte était applicable, plus foncée au-delà de 15 jours. Vérifiez sur Légifrance ou Judilibre avant de citer un texte.

## Limites connues

- L'accès PISTE n'a pas encore été testé avec de vrais identifiants.
- Les traités de l'Union sont donnés dans leur version consolidée de 2016. Pour les règlements et directives, les annexes et les considérants ne sont pas affichés, et une version consolidée n'a pas de valeur officielle : seul le Journal officiel fait foi.
- Les cours d'appel judiciaires et les tribunaux ne sont pas pris en charge.
- Les arrêts de la Cour européenne des droits de l'homme viennent de l'accès qu'utilise le site HUDOC lui-même : s'il change, il faudra une mise à jour d'Oculuris.
- Les arrêtés, et les lois, ordonnances et décrets entièrement abrogés, ne sont pas dans la base installée.
- Les versions antérieures des articles demandent la source locale ou un accès PISTE.

## Développement

| Fichier | Rôle |
|---|---|
| `detecteur.js` | repère les références dans un texte ; ajouter une abréviation se fait dans la liste `CODES` |
| `Sources/Ecran.swift` | capture et lecture de l'écran |
| `Sources/Reactivite.swift` | masquage des loupes dès le défilement, désactivable |
| `Sources/Modele.swift` | ordre des lignes, départage des lectures |
| `Sources/Copie.swift` | mise en forme des textes copiés |
| `Sources/Abreviations.swift` | abréviations de l'utilisateur et éléments remplacés à la copie |
| `Sources/Contexte.swift` | recherche d'un arrêt d'après le texte des notes |
| `Sources/Sources.swift` | recherche des textes en ligne |
| `Sources/Europe.swift` | arrêts de la CJUE et de la CourEDH |
| `Sources/Archives.swift`, `BaseLegi.swift`, `BaseDecisions.swift`, `GardienBase.swift` | sources locales : téléchargement, mises à jour, lecture |
| `Sources/MiseAJour.swift` | mises à jour depuis GitHub |
| `Sources/Reserve.swift` | textes gardés sur le disque |
| `Sources/Fenetres.swift`, `Reglages.swift`, `main.swift` | interface |
| `windows/Oculuris` | version Windows (C#, .NET 10) : `Lecture` pour la capture et la lecture de l'écran, `Interface` pour les loupes, les encarts et les réglages, `Coeur` pour les sources ; elle reprend `detecteur.js` et le numéro de version d'`Info.plist` |

Pour publier une version, augmentez `CFBundleShortVersionString` dans `Info.plist`, puis créez une release dont l'étiquette porte le même numéro (`v0.3` pour 0.3). Les applications installées refusent une release mal numérotée. GitHub fabrique alors `Oculuris.dmg` et `Oculuris.exe` et les joint à la release (voir `.github/workflows/dmg.yml` et `exe.yml`) ; pour un essai sans publier, lancez « Application » ou « Application Windows » à la main dans l'onglet Actions. Pour fabriquer l'exe sur un PC : `dotnet publish windows/Oculuris -c Release -o build/windows`.

Tests du détecteur, avec Node.js :

```
node tests/detecteur.test.js
```

## Soutenir le projet

Oculuris est gratuit. Si l'application vous est utile, vous pouvez soutenir son auteur sur Ko-fi :

<a href="https://ko-fi.com/osaaa"><img src="kofi.svg" alt="Logo Ko-fi" width="28" align="middle"> <b>ko-fi.com/osaaa</b></a>

## Code généré par IA

Le code de cette application a été écrit par une IA (Claude, d'Anthropic), à partir des demandes et des essais de l'auteur du projet. Il n'a pas fait l'objet d'une relecture complète par un développeur et peut contenir des erreurs. Il est fourni sans garantie : relisez-le avant de vous y fier, et vérifiez toujours les textes affichés auprès des sources officielles.

## Licence

[PolyForm Noncommercial 1.0.0](LICENSE.md) : utilisation, modification et partage permis pour tout usage non commercial. Le code est public, mais ce n'est pas une licence « open source » au sens de l'OSI, qui n'admet pas cette restriction.
