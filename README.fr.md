# Essence

[English](README.md) · **Français**

Essence vous dit où faire le plein au Québec pour moins cher, une fois le trajet compté. Chaque station-service du
Québec doit publier ses prix auprès de la Régie de l'énergie, qui les réunit dans un fichier mis à jour toutes les
5 minutes (près de 2 500 stations). Essence le lit, affiche les prix de l'ordinaire, du super et du diesel sur une carte,
dans n'importe quel navigateur et dans une application Android, et choisit la station qui vaut vraiment le détour, près
de vous ou en chemin. Aucun compte, aucune publicité, aucun pistage : Essence fonctionne sur votre propre serveur, ou sur
celui de quelqu'un qui l'héberge pour vous.

<p align="center">
  <img src="docs/images/fr/best-desktop.webp" width="900"
       alt="Meilleur choix près de vous à Trois-Rivières : l'Esso à 1,8 km, à 145,9 ¢/L, fait économiser 4,43 $ sur 40 litres par rapport à la station la plus proche, un Petro-Canada à 157,9 ¢/L">
</p>
<p align="center"><sub>Trois-Rivières, le vendredi 4 décembre 2026 à 23 h 45 : l'Esso à 1,8 km fait économiser 4,43 $
sur un plein de 40 L par rapport à la station la plus proche, en comptant les 3,7 km aller-retour.</sub></p>

## Ce qu'elle fait

- **Meilleur choix près de vous.** D'une touche, elle classe les stations autour de vous selon ce que le plein coûte
  vraiment : le prix, plus l'essence brûlée pour l'aller-retour. Elle montre son choix, la plus proche et la moins chère
  côte à côte, quelques autres qui valent le détour, et ce que vous économisez en dollars.
- **Meilleur choix en chemin.** Donnez-lui une destination (une adresse, Maison, Travail ou un point sur la carte) et
  elle classe les stations le long du trajet selon ce que le plein coûte, détour compris, par rapport à la moins chère
  directement sur votre chemin. Sur un long trajet, entrez l'autonomie qu'indique votre tableau de bord et elle vous dit
  où vous arrêter. *Y passer* envoie l'arrêt à Google Maps.
- **Les prix dans le secteur.** Le prix le plus bas et le prix médian près de vous, par rapport à hier et à la semaine
  dernière, les dernières 24 heures, et quand les prix montent d'habitude et quand ils sont au plus bas. Les stations
  *souvent moins chères* sont signalées et, pendant une hausse, celles qui n'ont *pas encore monté*.
- **Chaque station.** Ses prix et quand ils ont changé, leur historique sur 7, 30 ou 90 jours, avec leur moyenne si vous
  le souhaitez, qui montre la tendance sous les hausses quotidiennes, et ses heures d'ouverture, tirées des bannières et
  d'OpenStreetMap : quand sa bannière publie ses heures, une station qui sera fermée à votre arrivée n'est pas proposée.
  Des heures erronées peuvent être corrigées sur l'appareil, et envoyées à OpenStreetMap.
- **Favoris et comparaison.** Ajoutez vos stations en favoris; comparez-en jusqu'à 8 sur un même graphique, par leur
  moyenne ou leurs prix.
- **Votre voiture, vos lieux, vos cartes.** Combien vous achetez à un arrêt, votre consommation, le plus long détour que
  vous acceptez; Maison, Travail et vos autres lieux, à portée de main; un abonnement Costco, et les cents par litre que
  votre carte CAA-Québec, RBC ou CIBC vous fait économiser à la pompe, comptés dans le classement.
- **L'application Android.** Tout ce qui précède, plus trois widgets pour l'écran d'accueil et des alertes de prix, et
  elle se met à jour toute seule.
- **En français et en anglais**, selon la langue de votre navigateur ou de votre téléphone.

<table>
  <tr>
    <td align="center"><img src="docs/images/fr/best-phone.webp" width="250" alt="Meilleur choix près de vous sur un téléphone, à Laval : l'Esso à 148,9 ¢/L fait économiser 1,25 $ par rapport à la station la plus proche"></td>
    <td align="center"><img src="docs/images/fr/details-phone.webp" width="250" alt="Le détail d'une station : ses prix, ses heures et l'historique de ses prix sur 30 jours"></td>
    <td align="center"><img src="docs/images/fr/compare-phone.webp" width="250" alt="Quatre stations de Montréal comparées sur une semaine"></td>
  </tr>
  <tr>
    <td align="center"><sub>Meilleur choix près de vous, sur un téléphone</sub></td>
    <td align="center"><sub>Les prix, les heures et l'historique d'une station</sub></td>
    <td align="center"><sub>Quatre stations comparées sur une semaine</sub></td>
  </tr>
</table>

## Combien peut-on économiser?

Des prix réels, relevés le vendredi 4 décembre 2026 à 23 h 45 (essence ordinaire, *Régulier*), pour la voiture type de
l'application : 40 litres achetés à un arrêt, 8,5 L/100 km. Les prix changent aux quelques minutes; les chiffres
ci-dessous et les captures d'écran Web viennent du même moment ([savings.json](docs/screenshots/savings.json)).

### Comment l'économie est calculée

Ce qui compte, c'est ce que coûte le plein au complet : les litres achetés, plus l'essence brûlée pour l'aller-retour,
le tout au prix de cette station. Essence compare ce coût à celui de la station la plus proche, celle où vous vous
arrêteriez de toute façon. Une station plus éloignée n'est choisie que si elle fait économiser au moins 0,25 $ et que
son aller-retour prend au plus 10 minutes de plus (le plus long détour que vous avez choisi; 10 minutes si vous ne l'avez
pas changé); une station plus longue à atteindre reste dans la liste, marquée *plus de 10 min*. Les stations dont la
bannière indique qu'elles seront fermées à votre arrivée sont écartées.

À Trois-Rivières, la station la plus proche, un Petro-Canada à 200 m, affichait 157,9 ¢/L : 63,23 $ pour 40 L avec le
court aller-retour. Un Esso à 1,8 km affichait 145,9 ¢/L. C'est 12 ¢ de moins, soit 4,80 $ sur 40 L, moins environ
0,37 $ pour la route en plus, 3,7 km aller-retour : 58,80 $ en tout, **4,43 $ d'économie**.

### Près de vous

| Au départ de | La station la plus proche | Le choix d'Essence | Économie |
|---|---|---|--:|
| Trois-Rivières | Petro-Canada, 157,9 ¢, 0,2 km | Esso, 145,9 ¢, 1,8 km | **4,43 $** |
| Laval | Petro-Canada, 153,9 ¢, 2,1 km | Esso, 148,9 ¢, 5,2 km | **1,25 $** |
| Montréal (centre-ville) | Esso, 163,9 ¢, 1,8 km | Petro-Canada, 160,9 ¢, 2,0 km | **1,15 $** |
| Longueuil | Petro-Canada, 145,9 ¢, 1,5 km | Petro-Canada, 142,9 ¢, 4,5 km | **0,49 $** |
| Gatineau | Esso, 135,3 ¢, 1,0 km | la plus proche est le meilleur choix | — |
| Sherbrooke | Petro-Canada, 154,9 ¢, 1,4 km | la plus proche est le meilleur choix | — |
| Québec | Esso, 148,9 ¢, 0,7 km | la plus proche est le meilleur choix | — |
| Saguenay | Ultramar, 142,7 ¢, 0,3 km | la plus proche est le meilleur choix | — |

<sub>Au départ du centre de chaque ville. Là où la station la plus proche est déjà le meilleur choix, Essence le dit
plutôt que de vous envoyer plus loin.</sub>

### Pourquoi pas simplement la moins chère?

Parce que le trajet coûte aussi. À Gatineau, la station la moins chère des environs, un Petro-Canada à 135,0 ¢, était
0,3 ¢ moins chère que la plus proche, un Esso à 135,3 ¢ à 1,0 km. Mais elle était à 3,9 km : une fois l'essence de
l'aller-retour comptée, le plein y aurait coûté 54,77 $ contre 54,25 $ à la plus proche, 0,52 $ *de plus*.
Essence l'affiche sous *La moins chère*, et dit que la plus proche est le meilleur choix.

<p align="center"><img src="docs/images/fr/cheapest-not-worth-it.webp" width="560"
     alt="Meilleur choix près de vous à Gatineau : la station la plus proche est le meilleur choix; la moins chère, à 3,9 km, coûte plus cher une fois le trajet compté"></p>

Depuis le centre-ville de Montréal, la station la moins chère affichait 21 ¢ de moins que la plus proche, mais elle
était à 11 km, à Longueuil, de l'autre côté du fleuve : elle aurait fait économiser 6,20 $, pour un aller-retour plus
long de plus de 10 minutes. Essence l'affiche, marquée *plus de 10 min*, et ne la choisit que si vous acceptez des
détours plus longs.

### En chemin

Sur un trajet, l'économie est calculée par rapport à la station la moins chère directement sur votre chemin, sans
détour.

- **Montréal → Sherbrooke** (148 km) : s'arrêter au Petro-Canada d'Ange-Gardien, au km 59 (144,9 ¢, 2 minutes de
  détour), plutôt qu'au Petro-Canada de Sherbrooke, sur le chemin au km 134 (154,9 ¢), **fait économiser 3,87 $**,
  détour compris. Faire le plein à Longueuil, dans les 10 premiers kilomètres, aurait coûté 0,78 $ de plus.
- **Montréal → Québec** (254 km) : le meilleur arrêt est tout de suite après le départ, au Petro-Canada de Longueuil,
  au km 7 (142,9 ¢, 8 minutes de détour), **0,71 $** de moins qu'au Shell de Sainte-Hélène-de-Bagot, sur le chemin au
  km 77 (144,9 ¢).

<p align="center"><img src="docs/images/fr/trip-desktop.webp" width="900"
     alt="Meilleur choix en chemin de Montréal à Sherbrooke : le trajet, les stations le long du chemin et l'arrêt qui fait économiser 3,87 $"></p>

### Même région, des prix très différents

Le même litre d'essence, la même nuit, dans la même région (sans Costco, réservé à ses membres) :

| Région | Stations | Le plus bas | Prix médian | Le plus haut | Le plus bas par rapport au prix médian, sur 40 L |
|---|--:|--:|--:|--:|--:|
| Montréal | 224 | 142,9 ¢ | 157,4 ¢ | 178,9 ¢ | 5,80 $ |
| Laval | 70 | 145,8 ¢ | 154,4 ¢ | 170,9 ¢ | 3,44 $ |
| Capitale-Nationale | 212 | 148,9 ¢ | 156,9 ¢ | 201,4 ¢ | 3,20 $ |
| Outaouais | 95 | 135,0 ¢ | 138,4 ¢ | 165,9 ¢ | 1,36 $ |
| Estrie | 177 | 143,9 ¢ | 154,9 ¢ | 166,9 ¢ | 4,40 $ |
| Mauricie | 119 | 145,9 ¢ | 151,9 ¢ | 192,4 ¢ | 2,40 $ |

Les stations moins chères ne sont toutefois pas toujours à côté : les 14 stations dans un rayon de 3 km du centre-ville
de Montréal affichaient toutes entre 160,9 et 165,9 ¢. Les moins chères étaient à quelques kilomètres, là où le trajet commence à
compter, et c'est ce que Meilleur choix près de vous soupèse.

<p align="center"><img src="docs/images/fr/map-montreal.webp" width="900"
     alt="La carte autour du centre-ville de Montréal, chaque station avec son prix"></p>
<p align="center"><sub>Le <i>C</i> à 156,9 ¢ est un Costco, réservé à ses membres : Meilleur choix près de vous l'écarte,
sauf si vos réglages indiquent que vous en êtes membre.</sub></p>

### Quand faire le plein

Autour de Montréal, les prix montent d'habitude vers minuit, et sont au plus bas en soirée. Cette nuit-là, juste avant
minuit, le prix médian y était de 155,9 ¢ et le plus bas de 142,9 ¢ (13 ¢ de moins, 5,20 $ sur 40 L), à un Petro-Canada
de Longueuil qui affichait ce prix depuis 16 h 45. Meilleur choix près de vous le montre pour l'endroit où vous êtes :

<p align="center"><img src="docs/images/fr/trends-card.webp" width="560"
     alt="Les prix dans le secteur à Montréal : le prix le plus bas et le prix médian maintenant, par rapport à hier et à la semaine dernière, les dernières 24 heures, et quand les prix montent d'habitude"></p>

### Ce que ça pourrait représenter (une estimation)

En faisant le plein une fois par semaine, 52 fois par année : à la médiane des huit économies ci-dessus (0,25 $, en
comptant les quatre villes où la station la plus proche était déjà le meilleur choix), environ **13 $ par année**; aux
4,43 $ de Trois-Rivières, environ **230 $ par année**. Le chiffre réel dépend de l'endroit où vous vous seriez arrêté
autrement, de votre voiture et du jour : c'est une illustration, pas une promesse. Sur un trajet, ou en faisant le plein
en soirée, l'écart peut être plus grand.

## Votre vie privée

- **Aucun compte.** Vos voitures, vos lieux, vos favoris et vos corrections d'heures restent sur votre appareil (et dans
  la sauvegarde de votre téléphone, si elle est activée).
- **Aucun pistage.** Les applications n'ont ni outil d'analyse ni publicité. Votre position va au serveur Essence que
  vous utilisez, pour classer les stations, et n'est pas conservée; son serveur Web ne garde dans ses journaux aucune
  requête qui contienne une position, une destination ou ce que vous avez tapé (un proxy HTTPS placé devant devrait être
  réglé pour ne pas les journaliser non plus).
- **Ailleurs**, les tuiles de la carte viennent d'OpenFreeMap, qui voit la zone que vous regardez; *Y aller* ouvre Google
  Maps; l'application Android vérifie ses mises à jour sur GitHub.
- Si la personne qui l'héberge l'active, le serveur compte chaque jour les utilisateurs des applications : une
  installation Android par un identifiant aléatoire, un navigateur par une empreinte qui change chaque jour; jamais un
  nom, une position ni une adresse. Voir [Usage](docs/usage.md) (en anglais).
- Un compte OpenStreetMap, si vous en liez un pour envoyer des corrections d'heures, reste le vôtre : sa clé demeure sur
  votre appareil.

## L'obtenir

Il n'y a pas d'Essence publique : vous hébergez un serveur, ou vous utilisez celui de quelqu'un d'autre. Quiconque a son
adresse utilise la carte dans n'importe quel navigateur, iPhone compris, ou l'application Android.

### Hébergez votre propre serveur

Essence fonctionne avec Docker. Avec [Docker Desktop](https://www.docker.com/products/docker-desktop/) (ou Docker sur un
serveur), à partir d'une copie de ce dépôt :

```bash
cp .env.example .env    # puis modifiez les mots de passe
docker compose --profile trip up -d --build
```

La carte est alors à <http://localhost:8081>. À leur premier démarrage, les itinéraires et la recherche d'adresses
construisent leurs données à partir d'OpenStreetMap : environ 3 Go de téléchargements, quelques minutes, et environ
6 Go de mémoire et 10 Go de disque pendant la construction; entre-temps, les distances sont estimées. Les prix
s'affichent en quelques minutes; l'historique, les hausses habituelles et *Souvent moins chère* se remplissent au fil des
premiers jours et des premières semaines. Depuis un téléphone, la carte et l'application ont besoin du serveur à une
adresse `https://`. Les pages (en anglais) [Run it](docs/run-it.md) et [Deploy](docs/deployment.md) donnent les
détails, et comment l'installer sur un NAS derrière HTTPS.

### L'application Android

Pour Android 8 ou plus récent. Téléchargez l'APK depuis la page [Releases](https://github.com/etiennex9/essence/releases)
du dépôt et installez-le (Android demande d'autoriser l'installation depuis votre navigateur). Au premier lancement,
l'application demande quel serveur Essence utiliser, à une adresse `https://` (elle propose celui pour lequel la version
a été construite); elle fonctionne ensuite comme l'application Web, et installe elle-même ses mises à jour.

Ses trois widgets montrent la meilleure station près d'un lieu, vos stations favorites et le meilleur arrêt sur un
trajet que vous faites souvent; les alertes de prix vous préviennent quand la station la moins chère près d'un lieu
atteint votre prix, ou quand les prix y montent à un moment inhabituel.

<p align="center"><img src="docs/images/fr/widgets.webp" width="420"
     alt="Les trois widgets de l'écran d'accueil : Meilleur choix près d'un lieu, Stations favorites et Meilleur choix en chemin"></p>
<p align="center"><img src="docs/images/fr/alerts-phone.webp" width="300" alt="Les alertes de prix dans les paramètres de l'application"></p>

## D'où viennent les données

- **Prix et stations** : la [Régie de l'énergie](https://regieessencequebec.ca/), toutes les 5 minutes.
- **Heures d'ouverture** : les localisateurs de stations des bannières, et
  [OpenStreetMap](https://www.openstreetmap.org/) (© ses contributeurs, sous licence
  [ODbL](https://www.openstreetmap.org/copyright)).
- **Carte** : [OpenFreeMap](https://openfreemap.org/) avec [OpenMapTiles](https://openmaptiles.org/), données ©
  [les contributeurs d'OpenStreetMap](https://www.openstreetmap.org/copyright), dessinée avec MapLibre.
- **Itinéraires et distances** : [OSRM](https://project-osrm.org/) sur les routes du Québec tirées d'OpenStreetMap
  (l'extrait de Geofabrik).
- **Recherche d'adresses** : [Photon](https://photon.komoot.io/), sur les lieux d'OpenStreetMap.

Essence n'est affiliée ni à la Régie ni à aucune bannière.

## Documentation

Pour héberger Essence, la compiler et y travailler. Ces pages sont en anglais; chacune était une section de l'ancien
README, et un commentaire ou un ancien lien qui renvoie à *README → Versions* (ou à une autre section) désigne la page
de ce nom ci-dessous.

- **[Run it](docs/run-it.md)** : tout lancer avec Docker Compose, la première construction des services de trajet, et
  quelques requêtes pour essayer.
- **[Develop](docs/development.md)** : compiler et tester, les migrations, la carte avec rechargement à chaud, une autre
  heure de la journée.
- **[Architecture](docs/architecture.md)** : les projets et les tests.
- **[How ingestion works](docs/ingestion.md)** : la lecture du fichier de la Régie toutes les 5 minutes, le rattrapage,
  l'archivage et la comparaison, et [ses règles de données](docs/ingestion.md#data-rules).
- **[Opening hours](docs/opening-hours.md)** : d'où viennent les heures, leur jumelage aux stations, celles qui sont
  affichées, et les corrections envoyées à OpenStreetMap.
- **[Position corrections](docs/position-corrections.md)** : les stations que la Régie place au mauvais endroit.
- **[Rewards programs](docs/rewards-programs.md)** : les rabais à la pompe que le meilleur choix compte, et les programmes de points.
- **[API](docs/api.md)** : chaque point d'accès, le classement des stations, les tendances, la mise en cache et
  [la compatibilité](docs/api.md#api-compatibility).
- **[Deploy](docs/deployment.md)** : les images, TrueNAS,
  [le déploiement automatique de chaque envoi](docs/deployment.md#rolling-out-each-push-automatically), et
  [les itinéraires et la recherche d'adresses](docs/deployment.md#routing-and-address-search).
- **[Alerts](docs/alerts.md)** : être averti quand une source échoue à répétition, ou que l'application ralentit.
- **[Monitoring](docs/monitoring.md)** : comment l'application tient la charge, dans Grafana.
- **[OpenStreetMap edits](docs/openstreetmap-edits.md)** : l'application OAuth qui permet d'envoyer des corrections
  d'heures.
- **[Usage](docs/usage.md)** : compter qui utilise les applications, sans outil d'analyse.
- **[Versions](docs/versions.md)** : les versions datées, le journal des modifications, les étiquettes de version et
  [les versions de l'application Android](docs/versions.md#android-app-releases).
- **[Dependencies](docs/dependencies.md)** : où chaque version est fixée, et les demandes de tirage mensuelles de Renovate
  qui les tiennent à jour.
- **[Configuration](docs/configuration.md)** : les paramètres et leurs valeurs par défaut.

L'application Web et l'application Android ont leurs propres pages ([src/Essence.Web](src/Essence.Web/README.md),
[src/Essence.Mobile](src/Essence.Mobile/README.md)), et les plans de conception sont dans [docs/plans](docs/plans). Le
tout : [docs](docs/README.md).
